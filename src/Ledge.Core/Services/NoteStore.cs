namespace Ledge.Core.Services;

using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using Ledge.Core.Models;

public sealed class NoteStore : INotifyPropertyChanged, IDisposable
{
    private readonly ObservableCollection<Note> _notes = [];
    private readonly FilePersistence _persistence;
    private readonly NoteHistory? _history;
    // Keys of locked notes whose password was entered this session; guarded by _saveLock (save snapshots read it).
    private readonly Dictionary<string, byte[]> _keys = new(StringComparer.Ordinal);
    private readonly Timer _saveTimer;
    private Note? _pendingDelete;
    private long _deleteStarted;
    public static readonly TimeSpan UndoWindow = TimeSpan.FromSeconds(10);

    public TimeSpan UndoRemaining
    {
        get
        {
            if (_pendingDelete == null) return TimeSpan.Zero;
            var remaining = UndoWindow - System.Diagnostics.Stopwatch.GetElapsedTime(_deleteStarted);
            if (remaining > TimeSpan.Zero) return remaining;
            _pendingDelete = null;
            return TimeSpan.Zero;
        }
    }
    private readonly object _saveLock = new();
    private readonly object _writeLock = new();
    private Note[] _saveSnapshot = [];
    private bool _disposed;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<Note>? NoteDeleted;
    public event Action<Note>? NoteRestored;
    /// <summary>Raised on a background thread when an automatic save fails after retries.</summary>
    public event Action<Exception>? SaveFailed;

    public IReadOnlyList<Note> Notes => _notes;
    public IReadOnlyList<Note> VisibleNotes => _notes.Where(n => !n.Archived).OrderByDescending(n => n.ModifiedAt).ToList();
    public IReadOnlyList<Note> PinnedNotes => _notes.Where(n => n.Pinned && !n.Archived).OrderByDescending(n => n.ModifiedAt).ToList();
    public IReadOnlyList<Note> UnpinnedNotes => _notes.Where(n => !n.Pinned && !n.Archived).OrderByDescending(n => n.ModifiedAt).ToList();
    public IReadOnlyList<Note> ArchivedNotes => _notes.Where(n => n.Archived).OrderByDescending(n => n.ModifiedAt).ToList();

    public NoteHistory? History => _history;

    public NoteStore(FilePersistence persistence, NoteHistory? history = null)
    {
        _persistence = persistence;
        _history = history;
        _saveTimer = new Timer(OnSaveTimerElapsed, null, Timeout.Infinite, Timeout.Infinite);
        _notes.CollectionChanged += OnCollectionChanged;
    }

    private void OnSaveTimerElapsed(object? state)
    {
        // Disk writes hold only _writeLock, so typing (ScheduleSave on the UI thread) never waits on a slow disk.
        lock (_writeLock)
        {
            Note[] snapshot;
            lock (_saveLock)
            {
                if (_disposed) return;
                snapshot = _saveSnapshot;
            }
            try { _persistence.SaveAsync(snapshot).GetAwaiter().GetResult(); }
            catch (Exception exception)
            {
                System.Diagnostics.Trace.TraceError("Note save failed: {0}", exception);
                SaveFailed?.Invoke(exception);
            }
        }
    }

    public async Task LoadAsync()
    {
        var data = await _persistence.LoadAsync();
        _notes.Clear();
        foreach (var note in data.Notes)
        {
            _notes.Add(note);
        }
        OnPropertyChanged(nameof(Notes));
        OnPropertyChanged(nameof(VisibleNotes));
        OnPropertyChanged(nameof(PinnedNotes));
        OnPropertyChanged(nameof(UnpinnedNotes));
        OnPropertyChanged(nameof(ArchivedNotes));
    }

    public Note Add(string text = "", NoteColor color = NoteColor.Moss)
    {
        var note = Note.Create(text, color.ToString());
        _notes.Insert(0, note);
        ScheduleSave();
        return note;
    }

    public Note Add(string text, string color)
    {
        var note = Note.Create(text, color);
        _notes.Insert(0, note);
        ScheduleSave();
        return note;
    }

    public void Update(Note note)
    {
        var index = IndexOf(note.Id);
        if (index >= 0)
        {
            var old = _notes[index];
            // Locking and unlocking go through LockNote/Unlock/Relock only; a stale copy must not undo them.
            if (old.Lock != null && (old.IsSealed || !note.Unsealed)) note = note with { Text = old.Text, Content = old.Content };
            note = note with { Lock = old.Lock, Unsealed = old.Unsealed };
            if (old.Lock == null && note.Lock == null && (old.Text != note.Text || !(old.Content ?? []).SequenceEqual(note.Content ?? [])))
                _history?.Record(old);
            _notes[index] = note with { ModifiedAt = DateTime.UtcNow };
            ScheduleSave();
        }
    }

    /// <summary>Replaces the note's text with an earlier version; the current text is kept in history first.</summary>
    public void RestoreVersion(Note note, NoteVersion version)
    {
        var current = _notes.FirstOrDefault(n => n.Id == note.Id);
        if (current == null || current.Lock != null) return;
        _history?.Record(current, force: true);
        Update(current with { Text = version.Text, Content = version.Content });
    }

    public void SetTags(Note note, IEnumerable<string> tags)
    {
        var current = _notes.FirstOrDefault(n => n.Id == note.Id);
        if (current == null) return;
        var clean = NoteTags.Normalize(tags);
        Update(current with { Tags = clean.Length == 0 ? null : clean });
    }

    /// <summary>Sets or clears (null) a reminder. Not an edit: the note keeps its place in "Last edited".</summary>
    public void SetReminder(Note note, DateTime? utc) => Replace(note.Id, n => n with { ReminderAt = utc });

    /// <summary>Notes whose reminder time has passed, ready to pop up.</summary>
    public IReadOnlyList<Note> DueReminders(DateTime utcNow)
        => _notes.Where(n => n.ReminderAt is { } at && at <= utcNow && !n.Archived).ToList();

    // ---- Password-locked notes -------------------------------------------------------------

    /// <summary>Locks a note with a password. It stays readable until <see cref="Relock"/> (its window closes).</summary>
    public void LockNote(Note note, string password)
    {
        var current = _notes.FirstOrDefault(n => n.Id == note.Id);
        if (current == null || current.Lock != null) return;
        var salt = NoteCrypto.NewSalt();
        var key = NoteCrypto.DeriveKey(password, salt);
        // History is not encrypted, so earlier plain versions must go.
        _history?.Delete(current.Id);
        lock (_saveLock) _keys[current.Id] = key;
        Replace(current.Id, n => n with { Lock = NoteCrypto.Seal(key, salt, n.Text, n.Content), Unsealed = true });
    }

    /// <summary>Opens a locked note for reading and editing. Returns false for a wrong password.</summary>
    public bool Unlock(Note note, string password)
    {
        var current = _notes.FirstOrDefault(n => n.Id == note.Id);
        if (current?.Lock == null) return current != null;
        if (!current.IsSealed) return true;
        var key = NoteCrypto.DeriveKey(password, current.Lock.Salt);
        if (NoteCrypto.Open(key, current.Lock) is not { } opened) return false;
        lock (_saveLock) _keys[current.Id] = key;
        Replace(current.Id, n => n with { Text = opened.Text, Content = opened.Content, Unsealed = true }, save: false);
        return true;
    }

    /// <summary>Encrypts an open locked note again and forgets its password.</summary>
    public void Relock(string noteId)
    {
        var index = IndexOf(noteId);
        byte[]? key;
        lock (_saveLock) { _keys.Remove(noteId, out key); }
        if (index < 0 || key == null) return;
        var note = _notes[index];
        if (note.Lock != null)
        {
            _notes[index] = Sealed(note, key);
            ScheduleSave();
        }
        System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
    }

    /// <summary>Removes the password from an open (unlocked) note; it becomes a normal note again.</summary>
    public void RemoveLock(Note note)
    {
        var current = _notes.FirstOrDefault(n => n.Id == note.Id);
        if (current?.Lock == null || current.IsSealed) return;
        lock (_saveLock) _keys.Remove(current.Id);
        Replace(current.Id, n => n with { Lock = null, Unsealed = false });
    }

    private static Note Sealed(Note note, byte[] key)
        => note with { Text = "", Content = null, Unsealed = false, Lock = NoteCrypto.Seal(key, note.Lock!.Salt, note.Text, note.Content) };

    // What reaches the disk: an open locked note is encrypted again; a closed one never carries text.
    private Note ForDisk(Note note)
    {
        if (note.Lock == null) return note with { };
        return _keys.TryGetValue(note.Id, out var key) ? Sealed(note, key) : note with { Text = "", Content = null };
    }

    private void Replace(string id, Func<Note, Note> change, bool save = true)
    {
        var index = IndexOf(id);
        if (index < 0) return;
        var updated = change(_notes[index]);
        if (updated == _notes[index]) return;
        _notes[index] = updated;
        if (save) ScheduleSave();
    }

    public void Delete(Note note)
    {
        var index = IndexOf(note.Id);
        if (index < 0) { _pendingDelete = null; return; }
        _pendingDelete = _notes[index];
        // A deleted locked note waits for undo encrypted, never as readable text.
        byte[]? key;
        lock (_saveLock) _keys.Remove(_pendingDelete.Id, out key);
        if (key != null && _pendingDelete.Lock != null) _pendingDelete = Sealed(_pendingDelete, key);
        _deleteStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        _notes.RemoveAt(index);
        NoteDeleted?.Invoke(note);
        ScheduleSave();

    }

    public bool UndoDelete()
    {
        if (UndoRemaining == TimeSpan.Zero) return false;

        var restored = _pendingDelete!;
        _pendingDelete = null;
        _notes.Insert(0, restored);
        NoteRestored?.Invoke(restored);
        ScheduleSave();
        return true;
    }

    public void Archive(Note note) => Update(note with { Archived = true });
    public void Unarchive(Note note) => Update(note with { Archived = false });
    public void Pin(Note note) => Update(note with { Pinned = true });
    public void Unpin(Note note) => Update(note with { Pinned = false });
    public void SetColor(Note note, string color)
        => Update(note with { Color = NoteColorExtensions.IsPresetName(color) || NoteColorExtensions.IsHex(color) ? color : nameof(NoteColor.Moss) });
    public void SetText(Note note, string text) => Update(note with { Text = text, Content = null });
    public void SetContent(Note note, string text, NotePart[] content) => Update(note with { Text = text, Content = content });
    // Moving or resizing a window is not an edit: keep ModifiedAt so notes do not jump to the top of "Last edited".
    public void SetPosition(Note note, NotePosition position)
    {
        var index = IndexOf(note.Id);
        if (index < 0 || _notes[index].Position == position) return;
        _notes[index] = _notes[index] with { Position = position };
        ScheduleSave();
    }

    private int IndexOf(string id)
    {
        for (var i = 0; i < _notes.Count; i++)
            if (_notes[i].Id == id) return i;
        return -1;
    }

    public void Move(int oldIndex, int newIndex)
    {
        if (oldIndex < 0 || oldIndex >= _notes.Count || newIndex < 0 || newIndex >= _notes.Count) return;
        var note = _notes[oldIndex];
        _notes.RemoveAt(oldIndex);
        _notes.Insert(newIndex, note);
        ScheduleSave();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(Notes));
        OnPropertyChanged(nameof(VisibleNotes));
        OnPropertyChanged(nameof(PinnedNotes));
        OnPropertyChanged(nameof(UnpinnedNotes));
        OnPropertyChanged(nameof(ArchivedNotes));
        ScheduleSave();
    }

    private void ScheduleSave()
    {
        lock (_saveLock)
        {
            if (_disposed) return;
            _saveSnapshot = _notes.Select(ForDisk).ToArray();
            _saveTimer.Change(TimeSpan.FromMilliseconds(500), Timeout.InfiniteTimeSpan);
        }
    }

    public void Save() => ForceSave();

    public void ForceSave()
    {
        lock (_writeLock)
        {
            Note[] snapshot;
            lock (_saveLock)
            {
                if (!_disposed) _saveTimer.Change(Timeout.Infinite, Timeout.Infinite);
                _saveSnapshot = snapshot = _notes.Select(ForDisk).ToArray();
            }
            _persistence.SaveAsync(snapshot).GetAwaiter().GetResult();
        }
    }

    public void Dispose()
    {
        lock (_saveLock)
        {
            _disposed = true;
            _saveTimer.Dispose();
            _pendingDelete = null;
            _keys.Clear();
            _notes.CollectionChanged -= OnCollectionChanged;
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
