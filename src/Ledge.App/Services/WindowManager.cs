namespace Ledge.App.Services;

using System;
using System.Windows;
using Ledge.Core.Services;
using Ledge.Core.Models;
using Ledge.App.Windows;
using Ledge.App.Controls;
using System.Windows.Input;

public sealed class WindowManager
{
    private NoteStore? _noteStore;
    private SettingsStore? _settingsStore;
    private DockWindow? _dockWindow;
    private LibraryWindow? _libraryWindow;
    private readonly Dictionary<string, NoteWindow> _noteWindows = new();
    private ToastManager? _toastManager;
    private bool _dockHidden;

    public bool IsDockHidden => _dockHidden;

    public void Initialize(NoteStore noteStore, SettingsStore settingsStore)
    {
        _noteStore = noteStore;
        _settingsStore = settingsStore;
        _toastManager = new ToastManager();
    }

    public void ShowDock()
    {
        if (_dockHidden) return;
        if (_dockWindow == null)
        {
            _dockWindow = new DockWindow(_noteStore!, _settingsStore!);
            _dockWindow.Closed += (_, _) => _dockWindow = null;
        }
        _dockWindow.Show();
        _dockWindow.UpdatePosition();
        KeepDockAboveApplications();
    }

    internal void KeepDockAboveApplications()
    {
        if (!_dockHidden && _dockWindow?.IsVisible == true) _dockWindow.EnsureTopmost();
    }

    public void HideDock()
    {
        _dockWindow?.Hide();
    }

    public void ToggleNotesVisibility()
    {
        if (_dockHidden)
        {
            _dockHidden = false;
            ShowDock();
            return;
        }

        _dockHidden = true;
        _dockWindow?.Collapse();
        _dockWindow?.Hide();
    }

    public void CreateNewNote()
    {
        var note = _noteStore!.Add();
        ShowNoteWindow(note);
    }

    public void ShowNoteWindow(Note note)
    {
        var current = _noteStore!.Notes.FirstOrDefault(n => n.Id == note.Id);
        if (current == null) return;
        note = current;
        // A window still playing its close animation cannot be reused; open a fresh one instead.
        if (_noteWindows.TryGetValue(note.Id, out var existing) && !existing.IsClosing)
        {
            if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
            existing.EnsureOnScreen();
            existing.Activate();
            existing.FocusEditor();
            return;
        }

        if (note.IsSealed)
        {
            var store = _noteStore!;
            var locked = note;
            if (Dialogs.Password(null, "Locked note", "This note is locked. Type its password to open it.", confirm: false,
                    check: password => store.Unlock(locked, password)) == null) return;
            note = store.Notes.First(n => n.Id == locked.Id);
        }

        var window = new NoteWindow(note, _noteStore!, _settingsStore!);
        window.DeleteRequested += () => DeleteNote(window.Note ?? note);
        window.Closed += (_, _) =>
        {
            if (_noteWindows.TryGetValue(note.Id, out var open) && ReferenceEquals(open, window)) _noteWindows.Remove(note.Id);
            // Closing a locked note encrypts it again and forgets its password.
            if (!_noteWindows.ContainsKey(note.Id)) _noteStore?.Relock(note.Id);
        };
        _noteWindows[note.Id] = window;
        window.Show();
        window.FocusEditor();
    }

    private Note? Current(Note note) => _noteStore!.Notes.FirstOrDefault(n => n.Id == note.Id);
    private bool IsOpen(string noteId) => _noteWindows.TryGetValue(noteId, out var window) && !window.IsClosing;

    public void EditReminder(Note note, Window? owner)
    {
        if (Current(note) is not { } current || !Dialogs.RequirePro(owner, ProFeature.Reminders)) return;
        if (Dialogs.Reminder(owner, current.ReminderAt) is not { } when) return;
        _noteStore!.SetReminder(current, when == DateTime.MinValue ? null : when.ToUniversalTime());
    }

    public void EditTags(Note note, Window? owner)
    {
        if (Current(note) is not { } current || !Dialogs.RequirePro(owner, ProFeature.Tags)) return;
        if (Dialogs.Tags(owner, current.Tags) is { } tags) _noteStore!.SetTags(current, tags);
    }

    public void ShowHistory(Note note, Window? owner)
    {
        if (Current(note) is not { } current || !Dialogs.RequirePro(owner, ProFeature.Backups)) return;
        if (current.Lock != null)
        {
            Dialogs.Info(owner, "Version history", "Locked notes do not keep earlier versions, because those copies would not be encrypted.");
            return;
        }
        if (Dialogs.VersionHistory(owner, _noteStore!.History?.Load(current.Id) ?? []) is { } version)
            _noteStore.RestoreVersion(current, version);
    }

    public void SetCustomColor(Note note, Window? owner)
    {
        if (Current(note) is not { } current || !Dialogs.RequirePro(owner, ProFeature.Looks)) return;
        if (Dialogs.CustomColor(owner, current.Color) is { } hex) _noteStore!.SetColor(current, hex);
    }

    public void LockNote(Note note, Window? owner)
    {
        if (Current(note) is not { } current || !Dialogs.RequirePro(owner, ProFeature.Lock)) return;
        var password = Dialogs.Password(owner, "Lock this note",
            "Choose a password for this note. Its text is encrypted on your PC.\n\nImportant: if you forget the password, the note cannot be opened again — not even by Ledge support. Pictures and attached files in the note are not encrypted.",
            confirm: true);
        if (password == null) return;
        Mouse.OverrideCursor = Cursors.Wait;
        try { _noteStore!.LockNote(current, password); } finally { Mouse.OverrideCursor = null; }
        // Open notes stay readable until their window closes; others are encrypted straight away.
        if (!IsOpen(current.Id)) _noteStore!.Relock(current.Id);
    }

    public void RemoveLock(Note note, Window? owner)
    {
        if (Current(note) is not { } current || current.Lock == null) return;
        if (current.IsSealed && Dialogs.Password(owner, "Remove password", "Type this note's password to remove it.", confirm: false,
                check: password => _noteStore!.Unlock(current, password)) == null) return;
        _noteStore!.RemoveLock(Current(current)!);
        // A note that was only unlocked for this is now plain, so nothing is left to relock.
    }

    /// <summary>Pops up a note whose reminder time has come.</summary>
    public void ShowReminder(Note note)
    {
        _noteStore!.SetReminder(note, null);
        System.Media.SystemSounds.Asterisk.Play();
        if (_dockHidden) ToggleNotesVisibility();
        ShowNoteWindow(note);
    }

    public void DeleteNote(Note note)
    {
        CloseNoteWindow(note.Id);
        _noteStore!.Delete(note);
        
        // Show undo toast
        _toastManager?.ShowDeleteToast(_noteStore, () =>
        {
            _noteStore.UndoDelete();
        });
    }

    public void CloseNoteWindow(string noteId)
    {
        if (_noteWindows.TryGetValue(noteId, out var window))
        {
            window.Close();
        }
    }

    public void ShowLibrary()
    {
        if (_libraryWindow == null)
        {
            _libraryWindow = new LibraryWindow(_noteStore!, _settingsStore!);
            _libraryWindow.Closed += (_, _) => _libraryWindow = null;
        }
        _libraryWindow.Show();
        if (_libraryWindow.WindowState == WindowState.Minimized) _libraryWindow.WindowState = WindowState.Normal;
        _libraryWindow.ShowNotes();
        _libraryWindow.Activate();
    }

    public void ShowArchive()
    {
        ShowLibrary();
        _libraryWindow?.ShowArchive();
    }

    public void ShowSettings()
    {
        ShowLibrary();
        _libraryWindow!.ShowSettings();
    }

    public void FocusDock()
    {
        if (_dockHidden) return;
        _dockWindow?.FocusDock();
    }

    public void UpdateDockPosition()
    {
        _dockWindow?.UpdatePosition();
    }

    public void OnDisplayChanged()
    {
        UpdateDockPosition();
        foreach (var window in _noteWindows.Values)
        {
            window.EnsureOnScreen();
        }
    }
}
