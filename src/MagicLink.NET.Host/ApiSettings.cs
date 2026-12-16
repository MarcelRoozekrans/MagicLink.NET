namespace MagicLink.Host;

/// <summary>An API that trusts MagicLink.NET's access tokens and checks the audience in <c>aud</c>.</summary>
internal sealed class ApiSettings
{
    /// <summary>The audience of the API, as the API checks it in <c>aud</c>.</summary>
    public string? Audience { get; set; }

    /// <summary>
    /// The scopes of the API. Without any, the API gets one scope named after its audience. A client lists the scopes it
    /// may ask for in its own settings.
    /// </summary>
    public List<string> Scopes { get; set; } = [];
}
