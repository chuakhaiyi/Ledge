namespace Ledge.Core.Models;

using System.Text.Json.Serialization;

public record NotePosition(double X, double Y, double Width, double Height)
{
    public static NotePosition Default => new(0, 0, 280, 320);
    public static NotePosition Empty => new(0, 0, 0, 0);
}

public sealed record NotePart(string Text = "", string? ImageFile = null, double Width = 240,
    string? Link = null, string? AttachmentFile = null);

/// <summary>Encrypted text and pictures of a password-locked note (AES-GCM; key from PBKDF2 of the note's password).</summary>
public sealed record NoteLock(string Salt, string Nonce, string Cipher);

public record Note
{
    public required string Id { get; init; }
    public string Text { get; set; } = string.Empty;
    public NotePart[]? Content { get; init; }
    // Named presets are persisted as strings for compatibility with legacy stores.
    [JsonConverter(typeof(NoteColorValueConverter))]
    public string Color { get; set; } = nameof(NoteColor.Moss);
    public bool Pinned { get; set; }
    public bool Archived { get; set; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    public DateTime ModifiedAt { get; set; } = DateTime.UtcNow;
    public NotePosition? Position { get; set; }
    public string[]? Tags { get; init; }
    /// <summary>UTC time at which the note pops up; cleared once shown.</summary>
    public DateTime? ReminderAt { get; init; }
    /// <summary>Set when the note is password-locked. While locked and closed, Text is empty and Content is null.</summary>
    public NoteLock? Lock { get; init; }
    /// <summary>In memory only: the locked note's password was entered, so Text and Content hold the readable note.</summary>
    [JsonIgnore] public bool Unsealed { get; init; }
    [JsonIgnore] public bool IsSealed => Lock != null && !Unsealed;

    public Note WithText(string text) => this with { Text = text, Content = null, ModifiedAt = DateTime.UtcNow };
    public Note WithColor(string color) => this with { Color = color, ModifiedAt = DateTime.UtcNow };
    public Note WithPinned(bool pinned) => this with { Pinned = pinned, ModifiedAt = DateTime.UtcNow };
    public Note WithArchived(bool archived) => this with { Archived = archived, ModifiedAt = DateTime.UtcNow };
    public Note WithPosition(NotePosition position) => this with { Position = position, ModifiedAt = DateTime.UtcNow };

    public static Note Create(string text = "", string color = nameof(NoteColor.Moss)) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Text = text,
        Color = NoteColorExtensions.IsPresetName(color) ? NoteColorExtensions.Presets.First(p => p.Name.Equals(color, StringComparison.OrdinalIgnoreCase)).Name : nameof(NoteColor.Moss),
        CreatedAt = DateTime.UtcNow,
        ModifiedAt = DateTime.UtcNow
    };
}
