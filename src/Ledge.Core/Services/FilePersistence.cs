namespace Ledge.Core.Services;

using System.Text.Json;
using Ledge.Core.Models;

public sealed class FilePersistence
{
    private readonly string _storePath;
    private readonly string _settingsPath;
    private readonly string _backupPath;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly SemaphoreSlim _notesWriteLock = new(1, 1);
    private readonly SemaphoreSlim _settingsWriteLock = new(1, 1);

    public FilePersistence(Settings settings, string? dataDirectory = null)
    {
        var baseDir = dataDirectory ?? (settings.PortableMode ? DataLocation.PortableDirectory : DataLocation.DefaultDirectory);

        Directory.CreateDirectory(baseDir);

        _storePath = Path.Combine(baseDir, "store.json");
        _settingsPath = Path.Combine(baseDir, "settings.json");
        _backupPath = Path.Combine(baseDir, "store.json.bak");

        _jsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };
    }

    /// <summary>Set by LoadAsync when notes could not be read normally; the damaged file is kept beside store.json.</summary>
    public string? LoadWarning { get; private set; }

    public async Task<StoreData> LoadAsync()
    {
        LoadWarning = null;
        var notes = new List<Note>();
        var settings = Settings.Default;

        if (File.Exists(_storePath))
        {
            try
            {
                var json = await RetryAsync(() => File.ReadAllTextAsync(_storePath));
                var data = JsonSerializer.Deserialize<StoreData>(json, _jsonOptions);
                if (data?.Notes != null)
                {
                    notes.AddRange(data.Notes);
                }
            }
            // A locked file is not a damaged one: fail loudly instead of starting with older or no notes.
            catch (Exception e) when (e is not (IOException or UnauthorizedAccessException))
            {
                LoadWarning = "Ledge could not read your notes file and found no usable backup. A copy of the damaged file was kept in the Ledge data folder.";
                // Keep the unreadable file: the next save would otherwise rotate it into the backup and then overwrite it.
                try { File.Copy(_storePath, _storePath + $".unreadable-{DateTime.Now:yyyyMMdd-HHmmss}", false); } catch { }
                if (File.Exists(_backupPath))
                {
                    try
                    {
                        var json = await File.ReadAllTextAsync(_backupPath);
                        var data = JsonSerializer.Deserialize<StoreData>(json, _jsonOptions);
                        if (data?.Notes != null)
                        {
                            notes.AddRange(data.Notes);
                            LoadWarning = "Your notes file was damaged, so Ledge restored the most recent backup. A few of your latest changes may be missing.";
                        }
                    }
                    catch { }
                }
            }
        }

        if (File.Exists(_settingsPath))
        {
            try
            {
                var json = await File.ReadAllTextAsync(_settingsPath);
                var loaded = JsonSerializer.Deserialize<Settings>(json, _jsonOptions);
                if (loaded != null) settings = loaded;
            }
            catch { }
        }

        return new StoreData { Notes = NormalizeNotes(notes), Settings = settings };
    }

    private static List<Note> NormalizeNotes(IEnumerable<Note> notes)
        => NormalizeNoteIds(notes).Select(note =>
        {
            var normalized = NoteColorExtensions.IsPresetName(note.Color)
                ? note with { Color = NoteColorExtensions.Presets.First(p => p.Name.Equals(note.Color, StringComparison.OrdinalIgnoreCase)).Name }
                : NoteColorExtensions.IsHex(note.Color) ? note : note with { Color = nameof(NoteColor.Moss) };
            // A locked note on disk never carries readable text (guards against a hand-edited or older file).
            if (normalized.Lock != null) normalized = normalized with { Text = "", Content = null };
            return normalized.Position is { } position && (position.Width <= 0 || position.Height <= 0)
                ? normalized with { Position = new NotePosition(position.X, position.Y, NotePosition.Default.Width, NotePosition.Default.Height) }
                : normalized;
        }).ToList();

    private static List<Note> NormalizeNoteIds(IEnumerable<Note> notes)
    {
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        var normalized = new List<Note>();

        foreach (var note in notes)
        {
            var id = note.Id;
            if (string.IsNullOrWhiteSpace(id) || !usedIds.Add(id))
            {
                do id = Guid.NewGuid().ToString("N");
                while (!usedIds.Add(id));

                normalized.Add(note with { Id = id });
            }
            else
            {
                normalized.Add(note);
            }
        }

        return normalized;
    }

    public async Task SaveAsync(IEnumerable<Note> notes)
    {
        var data = new StoreData
        {
            Version = 2,
            Notes = notes.ToList()
        };

        var json = JsonSerializer.Serialize(data, _jsonOptions);
        var tempPath = _storePath + ".tmp";

        await _notesWriteLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await RetryAsync(async () =>
            {
                await File.WriteAllTextAsync(tempPath, json).ConfigureAwait(false);
                if (File.Exists(_storePath))
                {
                    File.Copy(_storePath, _backupPath, true);
                }
                File.Move(tempPath, _storePath, true);
                return true;
            }).ConfigureAwait(false);
        }
        finally
        {
            _notesWriteLock.Release();
        }
    }

    // Antivirus, search indexing and cloud sync briefly lock files; a short retry turns those into non-events.
    private static async Task<T> RetryAsync<T>(Func<Task<T>> action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return await action().ConfigureAwait(false); }
            catch (Exception e) when (attempt < 5 && e is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(100 * attempt).ConfigureAwait(false);
            }
        }
    }


    public async Task SaveSettingsAsync(Settings settings)
    {
        var json = JsonSerializer.Serialize(settings, _jsonOptions);
        var tempPath = _settingsPath + ".tmp";
        await _settingsWriteLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await RetryAsync(async () =>
            {
                await File.WriteAllTextAsync(tempPath, json).ConfigureAwait(false);
                File.Move(tempPath, _settingsPath, true);
                return true;
            }).ConfigureAwait(false);
        }
        finally
        {
            _settingsWriteLock.Release();
        }
    }

    public string GetStorePath() => _storePath;
    public string GetSettingsPath() => _settingsPath;
}

public sealed class StoreData
{
    public int Version { get; set; } = 2;
    public List<Note> Notes { get; set; } = [];
    public Settings Settings { get; set; } = Settings.Default;
}
