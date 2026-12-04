namespace Ledge.Core.Services;

using System.Net.Http;
using System.Text.Json;

/// <summary>Outcome of a licence call. <see cref="Definitive"/> is false when the server could not be reached.</summary>
public sealed record LicenseResult(bool Ok, string? InstanceId, string Message, bool Definitive);

/// <summary>
/// Unlocks Ledge Pro with a Dodo Payments licence key. Only the key and a device name are sent; notes never leave the PC.
/// These licence endpoints are public, so no secret API key is built into the app.
/// See https://docs.dodopayments.com/features/license-keys
/// </summary>
public sealed class ProLicense
{
    // Fill this in from your Dodo Payments dashboard (Products, the Ledge Pro product's ID, "pdt_...") before a release;
    // publish.ps1 refuses to build while it is empty, because any Dodo key would then unlock Pro.
    public const string ProductId = "pdt_0NtMucZRVCERlIx45443H";
    public const string CheckoutUrl = "https://checkout.dodopayments.com/buy/" + ProductId;

    private const string Api = "https://live.dodopayments.com/licenses/";
    private readonly HttpClient _http;
    private readonly string _productId;

    public ProLicense(HttpClient http, string productId = ProductId)
    {
        _http = http;
        _productId = productId;
    }

    public static string NormalizeKey(string key) => key.Trim();

    public async Task<LicenseResult> ActivateAsync(string key, string deviceName, CancellationToken cancellation = default)
    {
        key = NormalizeKey(key);
        if (key.Length is < 8 or > 200) return new(false, null, "That does not look like a licence key. Copy it from your purchase email.", true);
        var (status, json) = await PostAsync("activate", new() { ["license_key"] = key, ["name"] = deviceName }, cancellation);
        if (status == null) return Offline();
        using (json)
        {
            if (status is not (200 or 201)) return new(false, null, Refusal(status.Value), true);
            var root = json?.RootElement ?? default;
            var instance = Text(root, "id");
            if (instance == null) return new(false, null, "The licence server sent an unexpected reply. Please try again.", false);
            var product = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("product", out var p) ? Text(p, "product_id") : null;
            if (_productId.Length > 0 && product != _productId)
            {
                // A key for someone else's product must not unlock Ledge; free the activation slot again.
                await DeactivateAsync(key, instance, cancellation);
                return new(false, null, "This licence key is not for Ledge Pro.", true);
            }
            return new(true, instance, "Ledge Pro is now active on this PC. Thank you!", true);
        }
    }

    /// <summary>Checks an activated key is still good (not refunded, disabled or deactivated).</summary>
    public async Task<LicenseResult> ValidateAsync(string key, string instanceId, CancellationToken cancellation = default)
    {
        var (status, json) = await PostAsync("validate", new() { ["license_key"] = key, ["license_key_instance_id"] = instanceId }, cancellation);
        if (status == null) return Offline();
        using (json)
        {
            var ok = status == 200 && json != null && Flag(json.RootElement, "valid");
            return new(ok, instanceId, ok ? "Ledge Pro is active." : "This licence key is no longer active on this PC (for example after a refund).", true);
        }
    }

    /// <summary>Frees this PC's activation so the key can be used on another PC.</summary>
    public async Task<LicenseResult> DeactivateAsync(string key, string instanceId, CancellationToken cancellation = default)
    {
        var (status, json) = await PostAsync("deactivate", new() { ["license_key"] = key, ["license_key_instance_id"] = instanceId }, cancellation);
        if (status == null) return Offline();
        json?.Dispose();
        var ok = status == 200;
        return new(ok, null, ok ? "Ledge Pro was removed from this PC. You can now use your key on another PC." : Refusal(status.Value), true);
    }

    /// <summary>The HTTP status and JSON body, or a null status when the server could not be reached or had a fault.</summary>
    private async Task<(int? Status, JsonDocument? Json)> PostAsync(string action, Dictionary<string, string> body, CancellationToken cancellation)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Api + action)
            {
                Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json")
            };
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await _http.SendAsync(request, cancellation);
            // Dodo answers a bad key with a 4xx status; a 5xx means "try later".
            var status = (int)response.StatusCode;
            if (status >= 500) return (null, null);
            var text = await response.Content.ReadAsStringAsync(cancellation);
            JsonDocument? json = null;
            try { if (!string.IsNullOrWhiteSpace(text)) json = JsonDocument.Parse(text); } catch (JsonException) { }
            return (status, json);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return (null, null); }
    }

    private static LicenseResult Offline()
        => new(false, null, "Ledge could not reach the licence server. Check your internet connection and try again.", false);

    private static bool Flag(JsonElement root, string name)
        => root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static string? Text(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string Refusal(int status) => status switch
    {
        404 => "That licence key was not found. Copy it exactly from your purchase email.",
        422 => "This key is already active on its maximum number of PCs. Remove it from another PC first (Settings → Pro → Remove Pro from this PC).",
        403 => "This licence key is no longer active (for example after a refund).",
        _ => "The licence key could not be checked.",
    };
}
