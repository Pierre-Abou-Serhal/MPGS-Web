namespace MPGSAPI.Contracts;

using System.Text.Json.Serialization;

public record CreateSessionResponse(
    [property: JsonPropertyName("merchant")] string Merchant,
    [property: JsonPropertyName("result")] string Result,
    [property: JsonPropertyName("session")] CreateSessionSession Session
);

public record CreateSessionSession(
    [property: JsonPropertyName("aes256Key")] string? Aes256Key,
    [property: JsonPropertyName("authenticationLimit")] int AuthenticationLimit,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("updateStatus")] string UpdateStatus,
    [property: JsonPropertyName("version")] string Version
);