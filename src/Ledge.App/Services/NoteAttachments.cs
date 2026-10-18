namespace Ledge.App.Services;

using System.IO;

public sealed class NoteAttachments(string dataDirectory)
{
    private readonly string _directory = Path.Combine(dataDirectory, "attachments");

    public string Resolve(string name)
    {
        if (name.Length < 33 || !Guid.TryParseExact(name[..32], "N", out _) || name[32] != '_' ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Path.GetFileName(name) != name)
            throw new InvalidDataException("Invalid attachment reference.");
        return Path.Combine(_directory, name);
    }

    public async Task<string> SaveAsync(string source)
    {
        Directory.CreateDirectory(_directory);
        var name = Guid.NewGuid().ToString("N") + "_" + Path.GetFileName(source);
        var destination = Resolve(name);
        try
        {
            await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
            await using var output = new FileStream(destination + ".tmp", FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            await input.CopyToAsync(output);
        }
        catch { File.Delete(destination + ".tmp"); throw; }
        try { File.Move(destination + ".tmp", destination); }
        catch { File.Delete(destination + ".tmp"); throw; }
        return name;
    }
}
