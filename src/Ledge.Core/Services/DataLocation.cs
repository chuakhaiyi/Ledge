namespace Ledge.Core.Services;

using System.Text.Json;

/// <summary>Where notes live: the user's AppData folder, or next to Ledge.exe in portable mode.</summary>
public static class DataLocation
{
    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Ledge");

    public static string PortableDirectory => AppContext.BaseDirectory;

    /// <summary>A settings.json beside the exe that says PortableMode is what makes a copied folder portable.</summary>
    public static bool IsPortable(string portableDirectory)
    {
        try
        {
            var path = Path.Combine(portableDirectory, "settings.json");
            if (!File.Exists(path)) return false;
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty("portableMode", out var value) && value.ValueKind == JsonValueKind.True;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return false; }
    }

    public static bool CanWrite(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, ".ledge-write-test-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Copies notes, their backup, images and attachments. Nothing is overwritten: notes already in the
    /// target are renamed with a timestamp first, and the source is left untouched.
    /// </summary>
    public static void CopyData(string source, string target)
    {
        if (string.Equals(Path.GetFullPath(source).TrimEnd('\\'), Path.GetFullPath(target).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
        Directory.CreateDirectory(target);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        foreach (var name in new[] { "store.json", "store.json.bak" })
        {
            var from = Path.Combine(source, name);
            var to = Path.Combine(target, name);
            if (File.Exists(to)) File.Move(to, $"{to}.before-switch-{stamp}", false);
            if (!File.Exists(from)) continue;
            File.Copy(from, to + ".tmp", true);
            File.Move(to + ".tmp", to, false);
        }
        foreach (var folder in new[] { "images", "attachments", "history", "backups" })
        {
            var from = Path.Combine(source, folder);
            if (!Directory.Exists(from)) continue;
            var to = Path.Combine(target, folder);
            Directory.CreateDirectory(to);
            // File names are unique ids, so an existing file is already the same content.
            foreach (var file in Directory.EnumerateFiles(from))
            {
                var destination = Path.Combine(to, Path.GetFileName(file));
                if (!File.Exists(destination)) File.Copy(file, destination);
            }
        }
    }
}
