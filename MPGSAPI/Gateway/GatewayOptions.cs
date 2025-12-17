namespace MPGSAPI.Gateway;

public sealed class GatewayOptions
{
    public string Host { get; set; } = default!;
    public string MerchantId { get; set; } = default!;
    public string Version { get; set; } = "100";
    public string Username { get; set; } = default!;
    public string Password { get; set; } = default!;
}