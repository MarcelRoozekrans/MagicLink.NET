using MagicLink;
using OpenIddict.Server;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers the APIs that trust MagicLink.NET's access tokens.</summary>
public static class MagicLinkApiRegistration
{
    /// <summary>
    /// Registers an API with its audience and scopes, so MagicLink.NET knows which scopes stand for which API. Each scope is
    /// registered with OpenIddict and listed in <c>scopes_supported</c> of the discovery document.
    /// </summary>
    /// <param name="services">The app's services.</param>
    /// <param name="audience">The audience of the API, as the API checks it in <c>aud</c>.</param>
    /// <param name="scopes">
    /// The scopes of the API. Without any, the API gets one scope named after its audience. A scope must be a valid OAuth
    /// scope token (RFC 6749, section 3.3), no other API's, and not <c>openid</c>, <c>email</c> or <c>offline_access</c>.
    /// </param>
    /// <returns>The services, for chaining.</returns>
    /// <exception cref="ArgumentException">
    /// The audience is missing or equals another API's audience, but for a trailing slash, or a scope is refused.
    /// </exception>
    public static IServiceCollection AddMagicLinkApi(this IServiceCollection services, string audience, params string[] scopes)
    {
        ArgumentNullException.ThrowIfNull(services);

        var names = ApiRegistry.Of(services).Add(audience, scopes);
        services.Configure<OpenIddictServerOptions>(options =>
        {
            foreach (var name in names)
            {
                options.Scopes.Add(name);
            }
        });
        return services;
    }
}
