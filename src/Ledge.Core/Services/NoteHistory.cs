namespace Ledge.Core.Services;

using System.Text.Json;
using Ledge.Core.Models;

public sealed record NoteVersion(DateTime SavedAt, string Text, NotePart[]? Content);

/// <summary>
/// Earlier versions of each note, one small file per note in the "history" folder beside store.json.
/// A version is kept when editing starts again after a pause, so typing does not create hundreds of versions.
/// Locked notes are never written here, because history is not encrypted.
/// </summary>
public sealed class NoteHistory
{
    public const int MaxVersions = 30;
    public static readonly TimeSpan Pause = TimeSpan.FromMinutes(10);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly string _folder;
    private readonly Dictionary<string, DateTime> _lastRecorded = new();
    private readonly Func<DateTime> _clock;

    public NoteHistory(string dataDirectory, Func<DateTime>? clock = null)
    {
        _folder = Path.Combine(dataDirectory, "history");
        _clock = clock ?? (() => DateTime.UtcNow);
    }

    /// <summary>Keeps <paramref name="before"/> as a version unless one was kept for this note within the last few minutes.</summary>
    public void Record(Note before, bool force = false)
    {
        if (before.Lock != null || (before.Text.Length == 0 && before.Content == null)) return;
        var now = _clock();
        if (!force && _lastRecorded.TryGetValue(before.Id, out var last) && now - last < Pause) return;
        _lastRecorded[before.Id] = now;
        try
        {
            var versions = Load(before.Id).ToList();
            if (versions.Count > 0 && versions[0].Text == before.Text && Same(versions[0].Content, before.Content)) return;
            versions.Insert(0, new NoteVersion(now, before.Text, before.Content));
            Directory.CreateDirectory(_folder);
            var path = PathFor(before.Id);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(versions.Take(MaxVersions), Json));
            File.Move(path + ".tmp", path, true);
        }
        // History is a convenience: a full disk or locked file must never interrupt editing.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
    }

    public IReadOnlyList<NoteVersion> Load(string noteId)
    {
        try
        {
            var path = PathFor(noteId);
            return File.Exists(path) ? JsonSerializer.Deserialize<List<NoteVersion>>(File.ReadAllText(path), Json) ?? [] : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    public void Delete(string noteId)
    {
        _lastRecorded.Remove(noteId);
        try { File.Delete(PathFor(noteId)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Removes history of notes that no longer exist (permanently deleted ones).</summary>
    public void Prune(IEnumerable<string> existingIds)
    {
        var keep = existingIds.ToHashSet(StringComparer.Ordinal);
        try
        {
            if (!Directory.Exists(_folder)) return;
            foreach (var file in Directory.EnumerateFiles(_folder, "*.json"))
                if (!keep.Contains(Path.GetFileNameWithoutExtension(file))) File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private string PathFor(string noteId)
    {
        // Ids are generated hex strings; anything else (a hand-edited store) must not escape the folder.
        if (noteId.Length == 0 || noteId.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) throw new IOException("Unsupported note id.");
        return Path.Combine(_folder, noteId + ".json");
    }

    private static bool Same(NotePart[]? a, NotePart[]? b) => (a ?? []).SequenceEqual(b ?? []);
}
