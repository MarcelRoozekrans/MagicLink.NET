using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace MagicLink;

internal static partial class MagicLinkEndpoints
{
    /// <summary>The status of an approved request whose tokens were issued; a request is redeemed once.</summary>
    private const string RedeemedStatus = "redeemed";

    /// <summary>The property that holds when the client last polled, to hold it to the interval.</summary>
    private const string LastPollProperty = "last_poll";

    /// <summary>
    /// Answers a token request of the CIBA grant from the status of the stored request: tokens for an approved one, once,
    /// and the OAuth error that says where the others stand.
    /// </summary>
    private static async Task CibaTokenAsync(HttpContext context, OpenIddictRequest request, int attempt = 0)
    {
        var services = context.RequestServices;
        var tokens = services.GetRequiredService<IOpenIddictTokenManager>();
        var authReqId = request.GetParameter("auth_req_id")?.ToString();
        var token = string.IsNullOrEmpty(authReqId) ? null : await tokens.FindByReferenceIdAsync(CibaEndpoint.Hash(authReqId), context.RequestAborted).ConfigureAwait(false);
        if (token is null || !await tokens.HasTypeAsync(token, CibaEndpoint.TokenType, context.RequestAborted).ConfigureAwait(false))
        {
            await RefuseAsync(context, Errors.InvalidGrant, "The auth_req_id is not valid.").ConfigureAwait(false);
            return;
        }

        var applications = services.GetRequiredService<IOpenIddictApplicationManager>();
        var application = request.ClientId is null ? null : await applications.FindByClientIdAsync(request.ClientId, context.RequestAborted).ConfigureAwait(false);
        var owner = await tokens.GetApplicationIdAsync(token, context.RequestAborted).ConfigureAwait(false);
        if (application is null
            || !string.Equals(owner, await applications.GetIdAsync(application, context.RequestAborted).ConfigureAwait(false), StringComparison.Ordinal))
        {
            await RefuseAsync(context, Errors.InvalidGrant, "The auth_req_id is not valid.").ConfigureAwait(false);
            return;
        }

        var status = await tokens.GetStatusAsync(token, context.RequestAborted).ConfigureAwait(false);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var expiration = await tokens.GetExpirationDateAsync(token, context.RequestAborted).ConfigureAwait(false);
        if (string.Equals(status, ApprovalPage.DeniedStatus, StringComparison.Ordinal))
        {
            await RefuseAsync(context, Errors.AccessDenied, "The person denied the request.").ConfigureAwait(false);
            return;
        }

        if (!(string.Equals(status, CibaEndpoint.PendingStatus, StringComparison.Ordinal) || string.Equals(status, ApprovalPage.ApprovedStatus, StringComparison.Ordinal)))
        {
            await RefuseAsync(context, Errors.InvalidGrant, "The auth_req_id is not valid.").ConfigureAwait(false);
            return;
        }

        if (expiration is not { } expires || expires <= now)
        {
            await RefuseAsync(context, Errors.ExpiredToken, "The request expired.").ConfigureAwait(false);
            return;
        }

        var descriptor = new OpenIddictTokenDescriptor();
        await tokens.PopulateAsync(descriptor, token, context.RequestAborted).ConfigureAwait(false);
        if (string.Equals(status, CibaEndpoint.PendingStatus, StringComparison.Ordinal))
        {
            if (!await PollPendingAsync(context, tokens, token, descriptor, now, final: attempt >= 3).ConfigureAwait(false))
            {
                // The person decided between the read and the write: answer from the entry as it is now.
                await CibaTokenAsync(context, request, attempt + 1).ConfigureAwait(false);
            }

            return;
        }

        await IssueAsync(context, tokens, token, descriptor, expires, application).ConfigureAwait(false);
    }

    /// <summary>Issues the tokens of an approved request, once, unless the person may no longer sign in.</summary>
    private static async Task IssueAsync(HttpContext context, IOpenIddictTokenManager tokens, object token, OpenIddictTokenDescriptor descriptor, DateTimeOffset expires, object application)
    {
        var services = context.RequestServices;
        var email = await tokens.GetSubjectAsync(token, context.RequestAborted).ConfigureAwait(false)
            ?? throw new InvalidOperationException("A stored CIBA request has no subject.");
        var access = await services.GetRequiredService<ISignInSource>().LookUpAsync(email, context.RequestAborted).ConfigureAwait(false);
        if (!access.MaySignIn)
        {
            var logger = Logger(context);
            CibaRefused(logger);
            await RefuseAsync(context, Errors.AccessDenied, "This email address may no longer sign in.").ConfigureAwait(false);
            return;
        }

        var scopes = descriptor.Properties.TryGetValue(CibaEndpoint.ScopesProperty, out var stored) && stored.ValueKind == JsonValueKind.String
            ? (stored.GetString() ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            : [];

        // The client's permissions count now, not only when the request was made: a scope it lost is dropped, the rest is issued.
        var allowedScopes = new List<string>(scopes.Length);
        foreach (var scope in scopes)
        {
            if (await CibaEndpoint.ScopeAllowedAsync(context, application, services.GetRequiredService<IOpenIddictApplicationManager>(), scope).ConfigureAwait(false))
            {
                allowedScopes.Add(scope);
            }
        }

        scopes = [.. allowedScopes];

        // The lookups above take time: a request that expired meanwhile gets no tokens.
        if (services.GetRequiredService<TimeProvider>().GetUtcNow() >= expires)
        {
            await RefuseAsync(context, Errors.ExpiredToken, "The request expired.").ConfigureAwait(false);
            return;
        }

        // The person authenticated when they approved, not when the client collected the tokens. A request approved
        // before the decision time was stored has none, and is refused before it is redeemed: the client asks again.
        if (ApprovalPage.DecidedAt(descriptor) is not { } approvedAt)
        {
            await RefuseAsync(context, Errors.InvalidGrant, "The request holds no approval time; make a new request.").ConfigureAwait(false);
            return;
        }

        // Tokens are issued once: the status changes before they are made, and a concurrent redeem loses.
        descriptor.Status = RedeemedStatus;
        try
        {
            await tokens.UpdateAsync(token, descriptor, context.RequestAborted).ConfigureAwait(false);
        }
        catch (OpenIddictExceptions.ConcurrencyException)
        {
            await RefuseAsync(context, Errors.InvalidGrant, "The auth_req_id is not valid.").ConfigureAwait(false);
            return;
        }

        var identity = MagicLinkIdentity.Create(email, approvedAt, scopes, access.Groups);
        SetGrantAudiences(context, identity);
        await context.SignInAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, new ClaimsPrincipal(identity)).ConfigureAwait(false);
    }

    /// <summary>Answers <c>authorization_pending</c>, or <c>slow_down</c> when the client polls sooner than the interval.</summary>
    private static async Task<bool> PollPendingAsync(HttpContext context, IOpenIddictTokenManager tokens, object token, OpenIddictTokenDescriptor descriptor, DateTimeOffset now, bool final)
    {
        var tooSoon = descriptor.Properties.TryGetValue(LastPollProperty, out var last)
            && last.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(last.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var previous)
            && now - previous < TimeSpan.FromSeconds(CibaEndpoint.IntervalSeconds);
        if (tooSoon)
        {
            // Only a poll that keeps to the interval writes, so a fast client cannot crowd out the person's decision.
            await RefuseAsync(context, Errors.SlowDown, "Poll no sooner than the interval.").ConfigureAwait(false);
            return true;
        }

        descriptor.Properties[LastPollProperty] = CibaEndpoint.JsonString(now.ToString("O", CultureInfo.InvariantCulture));
        try
        {
            await tokens.UpdateAsync(token, descriptor, context.RequestAborted).ConfigureAwait(false);
        }
        catch (OpenIddictExceptions.ConcurrencyException)
        {
            // The manager drops a token from its cache before it writes, so this reads the entry as it is now.
            var id = await tokens.GetIdAsync(token, context.RequestAborted).ConfigureAwait(false);
            var current = id is null ? null : await tokens.FindByIdAsync(id, context.RequestAborted).ConfigureAwait(false);
            var decided = current is not null
                && !string.Equals(await tokens.GetStatusAsync(current, context.RequestAborted).ConfigureAwait(false), CibaEndpoint.PendingStatus, StringComparison.Ordinal);
            if (!final || decided)
            {
                // The person decided, or another poll wrote: answer from the entry as it is now. A decided entry is
                // never pending again, so this ends.
                return false;
            }

            // Out of attempts and still pending: another poll wrote at the same time, so this one came too soon.
            await RefuseAsync(context, Errors.SlowDown, "Poll no sooner than the interval.").ConfigureAwait(false);
            return true;
        }

        await RefuseAsync(context, Errors.AuthorizationPending, "The person has not decided yet.").ConfigureAwait(false);
        return true;
    }

    private static Task RefuseAsync(HttpContext context, string error, string description) =>
        context.ForbidAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, Error(error, description));

    [LoggerMessage(Level = LogLevel.Information, Message = "An approved CIBA request was redeemed for a person who may no longer sign in, by the source of who may sign in; no tokens are issued.")]
    private static partial void CibaRefused(ILogger logger);
}
