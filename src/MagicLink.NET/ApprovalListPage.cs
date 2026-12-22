using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;

namespace MagicLink;

/// <summary>
/// The page where a signed-in person sees their open approval requests and decides them. It shows and decides only the
/// requests whose subject is the address of the session; a decision is recorded as on <see cref="ApprovalPage"/>.
/// Decided and expired requests are not shown.
/// </summary>
internal static class ApprovalListPage
{
    /// <summary>Where a person opens the page.</summary>
    public const string Path = "/approvals";

    /// <summary>The form field with the id of the request to decide.</summary>
    public const string RequestField = "request";

    /// <summary>Maps the page under <see cref="Path"/>.</summary>
    public static IEndpointRouteBuilder MapApprovalListPage(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, new RequestDelegate(ListAsync));
        endpoints.MapPost(Path, new RequestDelegate(DecideAsync));
        return endpoints;
    }

    /// <summary>Lists the person's open requests, soonest to expire first. Without a session it asks to sign in first.</summary>
    private static async Task ListAsync(HttpContext context)
    {
        if (await MagicLinkSession.FindAsync(context).ConfigureAwait(false) is not var (email, _))
        {
            await SignInFirstAsync(context).ConfigureAwait(false);
            return;
        }

        var tokens = Tokens(context);
        var open = new List<ApprovalPage.Found>();
        await foreach (var token in tokens.FindBySubjectAsync(email, context.RequestAborted).ConfigureAwait(false))
        {
            // The subject has other entries too, such as access tokens.
            if (!await tokens.HasTypeAsync(token, CibaEndpoint.TokenType, context.RequestAborted).ConfigureAwait(false))
            {
                continue;
            }

            var id = await tokens.GetIdAsync(token, context.RequestAborted).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The token store returned no id for a CIBA request.");
            var request = await ApprovalPage.DescribeAsync(context, tokens, token, id).ConfigureAwait(false);
            if (request.Open)
            {
                open.Add(request);
            }
        }

        open.Sort(static (left, right) => left.ExpiresAt.CompareTo(right.ExpiresAt));
        var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        await SignInHtml.ApprovalListAsync(context, SignInPage.Antiforgery(context).GetAndStoreTokens(context), email, open, now).ConfigureAwait(false);
    }

    /// <summary>
    /// Records the decision on one of the person's open requests, and shows the list again. A request of another person,
    /// or one that is decided or expired, is left as it is.
    /// </summary>
    private static async Task DecideAsync(HttpContext context)
    {
        if (await ApprovalPage.ReadDecisionAsync(context).ConfigureAwait(false) is not var (form, approved))
        {
            return;
        }

        if (await MagicLinkSession.FindAsync(context).ConfigureAwait(false) is not var (email, _))
        {
            // The session ended while the page was open: sign in again; the person then presses the button once more.
            await SignInFirstAsync(context).ConfigureAwait(false);
            return;
        }

        var tokens = Tokens(context);
        var id = form[RequestField].ToString();
        if (await ApprovalPage.RecordAsync(context, tokens, () => FindOwnAsync(context, tokens, id, email), approved).ConfigureAwait(false))
        {
            // 303: the browser follows with a GET, so reloading the list does not post the decision again.
            context.Response.StatusCode = StatusCodes.Status303SeeOther;
            context.Response.Headers.Location = context.Request.PathBase + Path;
        }
    }

    /// <summary>The request with <paramref name="id"/>, when its subject is <paramref name="email"/>; null otherwise.</summary>
    private static async Task<ApprovalPage.Found?> FindOwnAsync(HttpContext context, IOpenIddictTokenManager tokens, string id, string email)
    {
        var token = id.Length == 0 ? null : await tokens.FindByIdAsync(id, context.RequestAborted).ConfigureAwait(false);
        if (token is null
            || !await tokens.HasTypeAsync(token, CibaEndpoint.TokenType, context.RequestAborted).ConfigureAwait(false)
            || !string.Equals(await tokens.GetSubjectAsync(token, context.RequestAborted).ConfigureAwait(false), email, StringComparison.Ordinal))
        {
            return null;
        }

        return await ApprovalPage.DescribeAsync(context, tokens, token, id).ConfigureAwait(false);
    }

    private static Task SignInFirstAsync(HttpContext context) =>
        context.ChallengeAsync(MagicLinkSession.Scheme, new AuthenticationProperties { RedirectUri = context.Request.PathBase + Path });

    private static IOpenIddictTokenManager Tokens(HttpContext context) => context.RequestServices.GetRequiredService<IOpenIddictTokenManager>();
}
