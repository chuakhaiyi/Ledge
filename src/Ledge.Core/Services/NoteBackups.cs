namespace Ledge.Core.Services;

using System.Text.Json;

/// <summary>Daily copies of store.json in the "backups" folder (a Pro feature). The newest 30 are kept.</summary>
public static class NoteBackups
{
    public const int Keep = 30;
    private const string Prefix = "store-";

    public static string FolderFor(string storePath) => Path.Combine(Path.GetDirectoryName(storePath)!, "backups");

    /// <summary>Copies store.json once per day. Returns the backup path, or null when today's copy already exists.</summary>
    public static string? CreateDaily(string storePath, DateTime today)
    {
        if (!File.Exists(storePath)) return null;
        var folder = FolderFor(storePath);
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, $"{Prefix}{today:yyyy-MM-dd}.json");
        if (File.Exists(target)) return null;
        File.Copy(storePath, target + ".tmp", true);
        File.Move(target + ".tmp", target, false);
        Prune(folder);
        return target;
    }

    /// <summary>Daily backups, newest first.</summary>
    public static IReadOnlyList<string> List(string storePath)
    {
        var folder = FolderFor(storePath);
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, Prefix + "????-??-??.json").OrderByDescending(Path.GetFileName, StringComparer.Ordinal).ToList()
            : [];
    }

    /// <summary>True when the file is a readable Ledge notes file, so restoring it cannot leave the user with nothing.</summary>
    public static bool IsValid(string path)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty("notes", out var notes) && notes.ValueKind == JsonValueKind.Array;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return false; }
    }

    private static void Prune(string folder)
    {
        foreach (var old in Directory.EnumerateFiles(folder, Prefix + "????-??-??.json")
                     .OrderByDescending(Path.GetFileName, StringComparer.Ordinal).Skip(Keep))
            File.Delete(old);
    }
}
