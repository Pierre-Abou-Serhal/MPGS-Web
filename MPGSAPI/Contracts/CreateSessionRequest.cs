namespace MPGSAPI.Contracts;
using System.Text.Json.Serialization;

public record CreateSessionRequest(
    [property: JsonPropertyName("session")] CreateSessionRequestBody Session
);

public record CreateSessionRequestBody(
    [property: JsonPropertyName("authenticationLimit")] int AuthenticationLimit
);