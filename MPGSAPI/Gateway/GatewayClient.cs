namespace MPGSAPI.Gateway;

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using MPGSAPI.Contracts;

public interface IGatewayClient
{
    Task<CreateSessionResponse> CreateSessionAsync(CreateSessionRequest request, CancellationToken ct = default);

    // 🔹 NEW: generic forwarder for the /session/{session} endpoint
    Task<JsonDocument> PutToSessionAsync(
        string sessionId,
        JsonDocument payload,
        string? versionOverride = null,
        string? merchantOverride = null,
        CancellationToken ct = default);
    
    Task<JsonDocument> PutOrderTransactionAsync(
        string orderId,
        string transactionId,
        JsonDocument payload,
        string? versionOverride = null,
        string? merchantOverride = null,
        CancellationToken ct = default);
    
    Task<string> GetSessionIpAsync(
        string sessionId,
        string? versionOverride = null,
        string? merchantOverride = null,
        CancellationToken ct = default);
}

public sealed class GatewayClient(IOptions<GatewayOptions> options, HttpClient http) : IGatewayClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly GatewayOptions _cfg = options.Value;
    private readonly HttpClient _http = http;

    private void ApplyBasicAuth()
    {
        var rawCreds = $"{_cfg.Username}:{_cfg.Password}";
        var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(rawCreds));
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", b64);
    }

    public async Task<CreateSessionResponse> CreateSessionAsync(CreateSessionRequest request, CancellationToken ct = default)
    {
        var url = $"https://{_cfg.Host}/api/rest/version/{_cfg.Version}/merchant/{_cfg.MerchantId}/session";
        ApplyBasicAuth();

        using var content = new StringContent(JsonSerializer.Serialize(request, JsonOptions), Encoding.UTF8, "application/json");
        using var resp = await _http.PostAsync(url, content, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Upstream error {(int)resp.StatusCode}: {body}");

        var parsed = JsonSerializer.Deserialize<CreateSessionResponse>(body, JsonOptions)
                    ?? throw new InvalidOperationException("Failed to parse CreateSession response.");
        return parsed;
    }

    // 🔹 NEW
    public async Task<JsonDocument> PutToSessionAsync(
        string sessionId,
        JsonDocument payload,
        string? versionOverride = null,
        string? merchantOverride = null,
        CancellationToken ct = default)
    {
        var version = string.IsNullOrWhiteSpace(versionOverride) ? _cfg.Version : versionOverride!;
        var merchant = string.IsNullOrWhiteSpace(merchantOverride) ? _cfg.MerchantId : merchantOverride!;

        var url = $"https://{_cfg.Host}/api/rest/version/{version}/merchant/{merchant}/session/{sessionId}";
        ApplyBasicAuth();

        using var content = new StringContent(payload.RootElement.GetRawText(), Encoding.UTF8, "application/json");
        using var resp = await _http.PutAsync(url, content, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Upstream error {(int)resp.StatusCode}: {body}");

        // Return raw JSON so we don't have to model every field
        return JsonDocument.Parse(body);
    }
    
    public async Task<JsonDocument> PutOrderTransactionAsync(
        string orderId,
        string transactionId,
        JsonDocument payload,
        string? versionOverride = null,
        string? merchantOverride = null,
        CancellationToken ct = default)
    {
        var version = string.IsNullOrWhiteSpace(versionOverride) ? _cfg.Version : versionOverride!;
        var merchant = string.IsNullOrWhiteSpace(merchantOverride) ? _cfg.MerchantId : merchantOverride!;

        var url = $"https://{_cfg.Host}/api/rest/version/{version}/merchant/{merchant}/order/{orderId}/transaction/{transactionId}";
        ApplyBasicAuth();

        using var req = new HttpRequestMessage(HttpMethod.Put, url)
        {
            Content = new StringContent(payload.RootElement.GetRawText(), Encoding.UTF8, "application/json")
        };

        using var resp = await _http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Upstream error {(int)resp.StatusCode}: {body}");

        return JsonDocument.Parse(body);
    }
    
    public async Task<string> GetSessionIpAsync(
        string sessionId,
        string? versionOverride = null,
        string? merchantOverride = null,
        CancellationToken ct = default)
    {
        var version  = string.IsNullOrWhiteSpace(versionOverride) ? _cfg.Version    : versionOverride!;
        var merchant = string.IsNullOrWhiteSpace(merchantOverride) ? _cfg.MerchantId : merchantOverride!;
        var url = $"https://{_cfg.Host}/form/version/{version}/merchant/{merchant}/session/{sessionId}/ip/";

        // Optional: keep Basic Auth for consistency with your other upstream calls.
        ApplyBasicAuth();

        using var resp = await _http.GetAsync(url, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Upstream error {(int)resp.StatusCode}: {body}");

        // Upstream returns plain text, e.g. "185.127.183.57"
        return body.Trim();
    }

}