namespace MagicLink.Samples.DeviceFlow;

/// <summary>The messages the tool reads from the server.</summary>
internal static class Messages
{
    /// <summary>The part of the server's discovery document the tool needs (OpenID Connect Discovery 1.0).</summary>
    public sealed record Discovery(string? Issuer, string? DeviceAuthorizationEndpoint, string? TokenEndpoint);

    /// <summary>The answer of the device authorization endpoint (RFC 8628, section 3.2).</summary>
    public sealed record DeviceAuthorization(
        string? DeviceCode, string? UserCode, string? VerificationUri, string? VerificationUriComplete, int ExpiresIn, int? Interval);

    /// <summary>The tokens the token endpoint returns once the person approved the device (RFC 6749, section 5.1).</summary>
    public sealed record TokenResponse(string? AccessToken, string? IdToken, string? TokenType, int ExpiresIn);

    /// <summary>An OAuth 2.0 error answer (RFC 6749, section 5.2), such as authorization_pending.</summary>
    public sealed record ErrorResponse(string? Error, string? ErrorDescription);
}
