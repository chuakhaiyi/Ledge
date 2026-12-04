namespace Ledge.Core.Services;

public static class NoteTags
{
    public const int MaxTags = 20;
    public const int MaxLength = 30;

    /// <summary>Splits "work, #ideas  home" style input into clean tags.</summary>
    public static IEnumerable<string> Parse(string input)
        => input.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(part => part.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    public static string[] Normalize(IEnumerable<string> tags)
        => tags.Select(t => t.Trim().TrimStart('#').Trim())
            .Where(t => t.Length > 0)
            .Select(t => t.Length > MaxLength ? t[..MaxLength] : t)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxTags)
            .ToArray();

    public static string Format(string[]? tags) => tags is { Length: > 0 } ? string.Join(" ", tags.Select(t => "#" + t)) : "";
}
