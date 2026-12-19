using System.Collections.Immutable;
using System.Security.Claims;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace MagicLink;

/// <summary>
/// The OpenID Connect endpoints MagicLink.NET answers itself. OpenIddict validates each request before it gets here;
/// discovery, the key set and user info are answered by OpenIddict alone.
/// </summary>
internal static partial class MagicLinkEndpoints
{
    public const string AuthorizationPath = "connect/authorize";
    public const string TokenPath = "connect/token";
    public const string UserInfoPath = "connect/userinfo";
    public const string DeviceAuthorizationPath = "connect/device";
    public const string VerificationPath = "connect/verify";

    /// <summary>Maps the authorization and token endpoints, the sign-in page, and the page where a person approves a device.</summary>
    public static IEndpointRouteBuilder MapMagicLinkEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapMethods("/" + AuthorizationPath, [HttpMethods.Get, HttpMethods.Post], new RequestDelegate(AuthorizeAsync));
        endpoints.MapPost("/" + TokenPath, new RequestDelegate(TokenAsync));
        endpoints.MapSignInPage();
        endpoints.MapDevicePage();
        return endpoints;
    }

    /// <summary>
    /// Issues an authorization code to a person with a session. Without a session, or when the application asks the
    /// person to sign in again, it sends the browser to the sign-in page and back here afterwards.
    /// </summary>
    internal static async Task AuthorizeAsync(HttpContext context)
    {
        var request = context.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("OpenIddict did not attach the authorization request.");

        var session = await MagicLinkSession.FindAsync(context).ConfigureAwait(false);
        if (session is not var (email, signedInAt) || MustSignInAgain(request, signedInAt, context.RequestServices.GetRequiredService<TimeProvider>()))
        {
            if (request.HasPromptValue(PromptValues.None))
            {
                await context.ForbidAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, Error(Errors.LoginRequired, "The person is not signed in.")).ConfigureAwait(false);
                return;
            }

            await context.ChallengeAsync(MagicLinkSession.Scheme, new AuthenticationProperties { RedirectUri = ReturnUrl(context) }).ConfigureAwait(false);
            return;
        }

        // Asked on every authorization, not once at sign-in, so a person taken out of the source, or moved to other
        // groups, gets no tokens with what no longer holds.
        var access = await context.RequestServices.GetRequiredService<ISignInSource>().LookUpAsync(email, context.RequestAborted).ConfigureAwait(false);
        if (!access.MaySignIn)
        {
            var logger = Logger(context);
            Refused(logger);
            await context.SignOutAsync(MagicLinkSession.Scheme).ConfigureAwait(false);
            await context.ForbidAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, Error(Errors.AccessDenied, "This email address may not sign in.")).ConfigureAwait(false);
            return;
        }

        var identity = MagicLinkIdentity.Create(email, signedInAt, request.GetScopes(), access.Groups);
        SetGrantAudiences(context, identity);
        await context.SignInAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, new ClaimsPrincipal(identity)).ConfigureAwait(false);
    }

    /// <summary>
    /// Exchanges an authorization code, a refresh token or an approved device code for tokens carrying the identity it
    /// was issued for.
    /// </summary>
    internal static async Task TokenAsync(HttpContext context)
    {
        var request = context.GetOpenIddictServerRequest()
            ?? throw new InvalidOperationException("OpenIddict did not attach the token request.");

        // OpenIddict rejects every grant type the server does not allow, so only these three get here.
        if (!request.IsAuthorizationCodeGrantType() && !request.IsRefreshTokenGrantType() && !request.IsDeviceCodeGrantType())
        {
            throw new InvalidOperationException($"The grant type '{request.GrantType}' is not handled.");
        }

        var result = await context.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            await context.ForbidAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, Error(Errors.InvalidGrant, "The authorization code, refresh token or device code is no longer valid.")).ConfigureAwait(false);
            return;
        }

        var principal = result.Principal;
        if (request.IsRefreshTokenGrantType())
        {
            if (!await PrepareRefreshAsync(context, request, principal).ConfigureAwait(false))
            {
                return;
            }
        }
        else if (request.IsDeviceCodeGrantType())
        {
            if (!await PrepareDeviceCodeAsync(context, principal).ConfigureAwait(false))
            {
                return;
            }
        }
        else
        {
            MagicLinkIdentity.KeepGroupsAList(principal);
        }

        await context.SignInAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, principal).ConfigureAwait(false);
    }

    /// <summary>Prepares the principal of a refresh token for new tokens; false when the request was refused.</summary>
    private static async Task<bool> PrepareRefreshAsync(HttpContext context, OpenIddictRequest request, ClaimsPrincipal principal)
    {
        // A refresh can extend a session for weeks, so the source is asked again, as on every authorization: a person
        // taken out of it gets no new tokens, and a person moved to other groups gets tokens with the new ones.
        var access = await LookUpAgainAsync(context, principal).ConfigureAwait(false);
        if (!access.MaySignIn)
        {
            var logger = Logger(context);
            RefreshRefused(logger);
            await context.ForbidAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, Error(Errors.InvalidGrant, "This email address may no longer sign in.")).ConfigureAwait(false);
            return false;
        }

        // Without a scope parameter a refresh keeps every scope of the refresh token; OpenIddict has already refused
        // a scope parameter that asks for more than that. A moved scope leaves the refresh token's own scopes too,
        // but the scopes this request does not ask for stay in it, so a narrowed refresh does not narrow the grant.
        var grant = GrantAudiences(principal);
        var held = KeepGrantScopes(context, principal.GetScopes(), grant, out var dropped);
        var requested = request.GetScopes();
        var kept = requested.IsEmpty ? held : requested.Where(held.Contains).ToImmutableArray();
        if (kept.IsEmpty)
        {
            await context.ForbidAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, Error(Errors.InvalidGrant, "Every scope asked for now belongs to another API than the one it was authorized for.")).ConfigureAwait(false);
            return false;
        }

        // The grant's audiences ride along unchanged in a claim that goes into no token, because a narrowed refresh
        // narrows the resources of the rolled refresh token.
        if (!grant.IsDefault)
        {
            StoreGrantAudiences(principal, grant);
        }

        if (dropped)
        {
            principal.SetScopes(held);
        }

        MagicLinkIdentity.PrepareForNewTokens(principal, access.Groups, kept);
        principal.SetResources(AudiencesOf(context, kept));
        return true;
    }

    /// <summary>Prepares the principal of an approved device code for new tokens; false when the request was refused.</summary>
    private static async Task<bool> PrepareDeviceCodeAsync(HttpContext context, ClaimsPrincipal principal)
    {
        // The source was asked when the person approved the device, but a device may collect its tokens minutes
        // later, so it is asked again, as for a refresh.
        var access = await LookUpAgainAsync(context, principal).ConfigureAwait(false);
        if (!access.MaySignIn)
        {
            var logger = Logger(context);
            DeviceCodeRefused(logger);
            await context.ForbidAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, Error(Errors.AccessDenied, "This email address may no longer sign in.")).ConfigureAwait(false);
            return false;
        }

        // The approval's resources are the grant; the claim keeps them through every later refresh.
        var grant = GrantAudiences(principal, principal.GetResources());
        var kept = KeepGrantScopes(context, principal.GetScopes(), grant, out var dropped);
        if (kept.IsEmpty)
        {
            await context.ForbidAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, Error(Errors.InvalidGrant, "Every scope of the approved device now belongs to another API than the one it was approved for.")).ConfigureAwait(false);
            return false;
        }

        StoreGrantAudiences(principal, grant);
        if (dropped)
        {
            principal.SetScopes(kept);
        }

        MagicLinkIdentity.PrepareForNewTokens(principal, access.Groups, kept);
        principal.SetResources(AudiencesOf(context, kept));
        return true;
    }

    /// <summary>The private claim that carries the audiences a grant was authorized for through every refresh.</summary>
    private const string GrantAudiencesClaim = "magiclink_grant_audiences";

    /// <summary>Sets the resources of a new grant and the claim that keeps them as the grant's audiences through every refresh.</summary>
    internal static void SetGrantAudiences(HttpContext context, ClaimsIdentity identity)
    {
        var audiences = AudiencesOf(context, identity.GetScopes());
        identity.SetResources(audiences);
        StoreGrantAudiences(identity, [.. audiences]);
    }

    /// <summary>
    /// The private claim that says the grant's audiences were recorded. A grant authorized for no audience has no
    /// audience claim at all, so this marker is what tells it from a token that predates the record.
    /// </summary>
    private const string GrantRecordedClaim = "magiclink_grant_recorded";

    private static void StoreGrantAudiences(ClaimsIdentity identity, ImmutableArray<string> audiences)
    {
        identity.SetClaims(GrantAudiencesClaim, audiences);
        identity.SetClaim(GrantRecordedClaim, "true");
    }

    private static void StoreGrantAudiences(ClaimsPrincipal principal, ImmutableArray<string> audiences)
    {
        principal.SetClaims(GrantAudiencesClaim, audiences);
        principal.SetClaim(GrantRecordedClaim, "true");
    }

    /// <summary>
    /// The audiences the grant was authorized for, from the claim set at sign-in or device approval; else
    /// <paramref name="fallback"/>. A refresh token from before the claim existed has no reliable record, because its
    /// resources may have been narrowed, so there the default array means the grant is not restricted, as it was then.
    /// </summary>
    private static ImmutableArray<string> GrantAudiences(ClaimsPrincipal principal, ImmutableArray<string> fallback = default)
    {
        var carried = principal.GetClaims(GrantAudiencesClaim);
        if (!carried.IsEmpty)
        {
            return carried;
        }

        // Recorded as empty: the person authorized no API, and a scope an API owns later is not part of that.
        return principal.HasClaim(GrantRecordedClaim) ? [] : fallback;
    }

    /// <summary>
    /// The <paramref name="scopes"/> left once an API scope whose current audience is not among the grant's audiences is
    /// taken out; <paramref name="dropped"/> says whether one was.
    /// </summary>
    private static ImmutableArray<string> KeepGrantScopes(HttpContext context, ImmutableArray<string> scopes, ImmutableArray<string> grant, out bool dropped)
    {
        var registry = grant.IsDefault ? null : context.RequestServices.GetService<ApiRegistry>();
        var kept = ImmutableArray.CreateBuilder<string>();
        foreach (var scope in scopes)
        {
            var owner = registry?.AudienceOf(scope);
            if (owner is null || grant.Contains(owner, StringComparer.Ordinal))
            {
                kept.Add(scope);
            }
        }

        dropped = kept.Count != scopes.Length;
        return kept.ToImmutable();
    }

    /// <summary>The audiences of the registered APIs that own <paramref name="scopes"/>, for the access token's <c>aud</c>.</summary>
    internal static string[] AudiencesOf(HttpContext context, IEnumerable<string> scopes) =>
        context.RequestServices.GetService<ApiRegistry>()?.AudiencesOf(scopes) ?? [];

    /// <summary>Asks the source of who may sign in about the subject of a refresh token or device code.</summary>
    internal static ValueTask<SignInAccess> LookUpAgainAsync(HttpContext context, ClaimsPrincipal principal)
    {
        var email = principal.GetClaim(Claims.Subject)
            ?? throw new InvalidOperationException("A refresh token or device code without a subject was accepted.");
        return context.RequestServices.GetRequiredService<ISignInSource>().LookUpAsync(email, context.RequestAborted);
    }

    /// <summary>
    /// True when the application asked the person to sign in again (<c>prompt=login</c>) or set a <c>max_age</c> the
    /// session is older than.
    /// </summary>
    private static bool MustSignInAgain(OpenIddictRequest request, DateTimeOffset signedInAt, TimeProvider time)
    {
        if (request.HasPromptValue(PromptValues.Login))
        {
            return true;
        }

        // In seconds, as max_age is: a long can exceed what TimeSpan.FromSeconds takes.
        return request.MaxAge is { } maxAge && (time.GetUtcNow() - signedInAt).TotalSeconds > maxAge;
    }

    /// <summary>
    /// This authorization request, to come back to after signing in. Without <c>prompt=login</c>, so the new session
    /// is accepted on return instead of sending the person to sign in once more.
    /// </summary>
    private static string ReturnUrl(HttpContext context)
    {
        var query = new QueryBuilder();
        IEnumerable<KeyValuePair<string, StringValues>> parameters = context.Request.HasFormContentType ? context.Request.Form : context.Request.Query;
        foreach (var (name, values) in parameters)
        {
            if (string.Equals(name, Parameters.Prompt, StringComparison.Ordinal))
            {
                var prompt = WithoutLogin(values.ToString());
                if (prompt.Length > 0)
                {
                    query.Add(name, prompt);
                }

                continue;
            }

            if (string.Equals(name, Parameters.MaxAge, StringComparison.Ordinal))
            {
                // The new session is younger than any max_age, so on return it no longer applies.
                continue;
            }

            query.Add(name, values.ToArray()!);
        }

        return context.Request.PathBase + context.Request.Path + query.ToQueryString();
    }

    /// <summary>The prompt values of <paramref name="prompt"/>, space-separated, without <c>login</c>.</summary>
    private static string WithoutLogin(string prompt)
    {
        var kept = new List<string>();
        foreach (var value in prompt.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!string.Equals(value, PromptValues.Login, StringComparison.Ordinal))
            {
                kept.Add(value);
            }
        }

        return string.Join(' ', kept);
    }

    private static ILogger Logger(HttpContext context) => context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("MagicLink.SignIn");

    [LoggerMessage(Level = LogLevel.Information, Message = "A person with a session may no longer sign in, by the source of who may sign in; the session is ended and no tokens are issued.")]
    private static partial void Refused(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "A refresh token was presented for a person who may no longer sign in, by the source of who may sign in; no tokens are issued.")]
    private static partial void RefreshRefused(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "An approved device code was presented for a person who may no longer sign in, by the source of who may sign in; no tokens are issued.")]
    private static partial void DeviceCodeRefused(ILogger logger);

    internal static AuthenticationProperties Error(string error, string description) => new(new Dictionary<string, string?>(StringComparer.Ordinal)
    {
        [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
        [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description,
    });
}
