namespace Ledge.Core.Services;

using System.Net.Http;
using System.Text.Json;

/// <summary>Outcome of a licence call. <see cref="Definitive"/> is false when the server could not be reached.</summary>
public sealed record LicenseResult(bool Ok, string? InstanceId, string Message, bool Definitive);

/// <summary>
/// Unlocks Ledge Pro with a Lemon Squeezy licence key. Only the key and a device name are sent; notes never leave the PC.
/// See https://docs.lemonsqueezy.com/api/license-api
/// </summary>
public sealed class ProLicense
{
    // Fill these in from your Lemon Squeezy dashboard before a release; publish.ps1 refuses to build while ProductId is 0.
    public const long ProductId = 0;
    public const string CheckoutUrl = "https://ledge.lemonsqueezy.com/buy";

    private const string Api = "https://api.lemonsqueezy.com/v1/licenses/";
    private readonly HttpClient _http;
    private readonly long _productId;

    public ProLicense(HttpClient http, long productId = ProductId)
    {
        _http = http;
        _productId = productId;
    }

    public static string NormalizeKey(string key) => key.Trim();

    public async Task<LicenseResult> ActivateAsync(string key, string deviceName, CancellationToken cancellation = default)
    {
        key = NormalizeKey(key);
        if (key.Length is < 8 or > 200) return new(false, null, "That does not look like a licence key. Copy it from your purchase email.", true);
        var reply = await PostAsync("activate", new() { ["license_key"] = key, ["instance_name"] = deviceName }, cancellation);
        if (reply is not { } json) return Offline();
        using (json)
        {
            var root = json.RootElement;
            if (!Flag(root, "activated")) return new(false, null, Friendly(Text(root, "error")), true);
            var instance = root.TryGetProperty("instance", out var i) ? Text(i, "id") : null;
            if (!ProductMatches(root))
            {
                // A key for someone else's product must not unlock Ledge; free the activation slot again.
                if (instance != null) await DeactivateAsync(key, instance, cancellation);
                return new(false, null, "This licence key is not for Ledge Pro.", true);
            }
            return instance == null ? new(false, null, "The licence server sent an unexpected reply. Please try again.", false)
                : new(true, instance, "Ledge Pro is now active on this PC. Thank you!", true);
        }
    }

    /// <summary>Checks an activated key is still good (not refunded or deactivated).</summary>
    public async Task<LicenseResult> ValidateAsync(string key, string instanceId, CancellationToken cancellation = default)
    {
        var reply = await PostAsync("validate", new() { ["license_key"] = key, ["instance_id"] = instanceId }, cancellation);
        if (reply is not { } json) return Offline();
        using (json)
        {
            var root = json.RootElement;
            var status = root.TryGetProperty("license_key", out var license) ? Text(license, "status") : null;
            var ok = Flag(root, "valid") && status is not ("disabled" or "expired") && ProductMatches(root);
            return new(ok, instanceId, ok ? "Ledge Pro is active." : Friendly(Text(root, "error") ?? status), true);
        }
    }

    /// <summary>Frees this PC's activation so the key can be used on another PC.</summary>
    public async Task<LicenseResult> DeactivateAsync(string key, string instanceId, CancellationToken cancellation = default)
    {
        var reply = await PostAsync("deactivate", new() { ["license_key"] = key, ["instance_id"] = instanceId }, cancellation);
        if (reply is not { } json) return Offline();
        using (json)
        {
            var ok = Flag(json.RootElement, "deactivated");
            return new(ok, null, ok ? "Ledge Pro was removed from this PC. You can now use your key on another PC." : Friendly(Text(json.RootElement, "error")), true);
        }
    }

    private async Task<JsonDocument?> PostAsync(string action, Dictionary<string, string> form, CancellationToken cancellation)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Api + action) { Content = new FormUrlEncodedContent(form) };
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await _http.SendAsync(request, cancellation);
            // Lemon Squeezy answers a bad key with 400/404 and a JSON body; a 5xx or non-JSON body means "try later".
            if ((int)response.StatusCode >= 500) return null;
            var body = await response.Content.ReadAsStringAsync(cancellation);
            return JsonDocument.Parse(body);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException) { return null; }
    }

    private bool ProductMatches(JsonElement root)
        => _productId == 0 || (root.TryGetProperty("meta", out var meta) && meta.TryGetProperty("product_id", out var id)
            && id.ValueKind == JsonValueKind.Number && id.GetInt64() == _productId);

    private static LicenseResult Offline()
        => new(false, null, "Ledge could not reach the licence server. Check your internet connection and try again.", false);

    private static bool Flag(JsonElement root, string name)
        => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static string? Text(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Friendly(string? error)
    {
        var text = error?.ToLowerInvariant() ?? "";
        if (text.Contains("activation limit")) return "This key is already active on its maximum number of PCs. Remove it from another PC first (Settings → Pro → Remove Pro from this PC).";
        if (text.Contains("not found") || text.Contains("invalid")) return "That licence key was not found. Copy it exactly from your purchase email.";
        if (text.Contains("disabled") || text.Contains("expired")) return "This licence key is no longer active (for example after a refund).";
        return string.IsNullOrWhiteSpace(error) ? "The licence key could not be checked." : error!;
    }
}
