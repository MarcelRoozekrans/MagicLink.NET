using static OpenIddict.Abstractions.OpenIddictConstants;

namespace MagicLink;

/// <summary>
/// What a host needs to allow a client the OpenID Connect CIBA flow (client-initiated backchannel authentication, poll
/// mode): add <see cref="Permission"/> to the permissions of the client's application descriptor.
/// </summary>
public static class MagicLinkCiba
{
    /// <summary>The CIBA grant type, <c>urn:openid:params:grant-type:ciba</c>.</summary>
    public const string GrantType = "urn:openid:params:grant-type:ciba";

    /// <summary>The permission a client needs to ask for CIBA requests: the grant type with OpenIddict's prefix.</summary>
    public const string Permission = Permissions.Prefixes.GrantType + GrantType;
}
