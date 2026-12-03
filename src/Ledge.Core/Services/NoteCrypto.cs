namespace Ledge.Core.Services;

using System.Security.Cryptography;
using System.Text.Json;
using Ledge.Core.Models;

/// <summary>Encrypts a locked note's text and picture references. A forgotten password cannot be recovered.</summary>
public static class NoteCrypto
{
    // OWASP 2023 guidance for PBKDF2-HMAC-SHA256.
    private const int Iterations = 600_000;
    private const int TagSize = 16;

    private sealed record Payload(string Text, NotePart[]? Content);

    public static string NewSalt() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));

    public static byte[] DeriveKey(string password, string salt)
        => Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(salt), Iterations, HashAlgorithmName.SHA256, 32);

    public static NoteLock Seal(byte[] key, string salt, string text, NotePart[]? content)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(new Payload(text, content));
        var nonce = RandomNumberGenerator.GetBytes(12);
        var output = new byte[plain.Length + TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plain, output.AsSpan(0, plain.Length), output.AsSpan(plain.Length));
        CryptographicOperations.ZeroMemory(plain);
        return new NoteLock(salt, Convert.ToBase64String(nonce), Convert.ToBase64String(output));
    }

    /// <summary>Returns null when the password (key) is wrong or the data was changed.</summary>
    public static (string Text, NotePart[]? Content)? Open(byte[] key, NoteLock locked)
    {
        try
        {
            var data = Convert.FromBase64String(locked.Cipher);
            if (data.Length < TagSize) return null;
            var plain = new byte[data.Length - TagSize];
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(Convert.FromBase64String(locked.Nonce), data.AsSpan(0, plain.Length), data.AsSpan(plain.Length), plain);
            var payload = JsonSerializer.Deserialize<Payload>(plain);
            CryptographicOperations.ZeroMemory(plain);
            return payload == null ? null : (payload.Text ?? "", payload.Content);
        }
        catch (Exception e) when (e is CryptographicException or FormatException or JsonException) { return null; }
    }
}
