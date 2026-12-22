using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;

namespace MagicLink;

/// <summary>
/// The page the approval email links to: it shows the client and what it asks for, and a person decides with
/// <b>Approve</b> or <b>Deny</b>. Having the link is what lets a person decide, so the page needs no session. Opening the
/// link decides nothing (ADR-011): only a POST from one of the buttons does, and a request is decided once.
/// </summary>
internal static partial class ApprovalPage
{
    /// <summary>Where the link in the approval email points.</summary>
    public const string Path = "/approve";

    /// <summary>The query and form field with the link value.</summary>
    public const string TokenField = "token";

    /// <summary>The form field of the buttons.</summary>
    public const string DecisionField = "decision";

    /// <summary>The value of the Approve button.</summary>
    public const string ApproveValue = "approve";

    /// <summary>The value of the Deny button.</summary>
    public const string DenyValue = "deny";

    /// <summary>The status of a request a person approved.</summary>
    public const string ApprovedStatus = "approved";

    /// <summary>The status of a request a person denied.</summary>
    public const string DeniedStatus = "denied";

    /// <summary>The property that holds the hash of the link's value.</summary>
    public const string LinkHashProperty = "link_hash";

    /// <summary>The property that holds the name the client is shown under.</summary>
    public const string ClientNameProperty = "client_name";

    /// <summary>The property that holds when the person decided, the <c>auth_time</c> of the tokens.</summary>
    public const string DecidedAtProperty = "decided_at";

    /// <summary>When the person decided the request of <paramref name="descriptor"/>; null when it holds no decision time.</summary>
    public static DateTimeOffset? DecidedAt(OpenIddictTokenDescriptor descriptor) =>
        descriptor.Properties.TryGetValue(DecidedAtProperty, out var value)
            && value.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var decidedAt)
            ? decidedAt
            : null;

    /// <summary>Maps the page under <see cref="Path"/>.</summary>
    public static IEndpointRouteBuilder MapApprovalPage(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, new RequestDelegate(ShowAsync));
        endpoints.MapPost(Path, new RequestDelegate(DecideAsync));
        return endpoints;
    }

    /// <summary>A new link value: at least 128 bits of randomness, joined to the id of the request's token entry.</summary>
    public static string NewLinkValue(string tokenId, out string hash)
    {
        var secret = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        hash = Hash(secret);
        return tokenId + "." + secret;
    }

    private static string Hash(string secret) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    /// <summary>Shows the request with its buttons; decides nothing, however often it is opened.</summary>
    private static async Task ShowAsync(HttpContext context)
    {
        var tokens = Tokens(context);
        var found = await FindAsync(context, tokens, context.Request.Query[TokenField].ToString()).ConfigureAwait(false);
        if (found is not { } request || !request.Open)
        {
            await SignInHtml.ApprovalClosedAsync(context).ConfigureAwait(false);
            return;
        }

        await SignInHtml.ApprovalFormAsync(context, SignInPage.Antiforgery(context).GetAndStoreTokens(context), request.ClientName, request.BindingMessage, context.Request.Query[TokenField].ToString()).ConfigureAwait(false);
    }

    /// <summary>Records the decision of the button that was pressed, when the request is still open.</summary>
    private static async Task DecideAsync(HttpContext context)
    {
        if (await ReadDecisionAsync(context).ConfigureAwait(false) is not var (form, approved))
        {
            return;
        }

        var tokens = Tokens(context);
        if (await RecordAsync(context, tokens, () => FindAsync(context, tokens, form[TokenField].ToString()), approved).ConfigureAwait(false))
        {
            await SignInHtml.ApprovalDecidedAsync(context, approved).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The posted form of a decision and whether it approves; null, with the request answered, when the form fails the
    /// antiforgery check or names no decision.
    /// </summary>
    internal static async Task<(IFormCollection Form, bool Approved)?> ReadDecisionAsync(HttpContext context)
    {
        var form = await SignInPage.ReadFormAsync(context).ConfigureAwait(false);
        var decision = form?[DecisionField].ToString();
        if (form is null || decision is not (ApproveValue or DenyValue))
        {
            await SignInHtml.BadRequestAsync(context).ConfigureAwait(false);
            return null;
        }

        return (form, string.Equals(decision, ApproveValue, StringComparison.Ordinal));
    }

    /// <summary>
    /// Records a decision on the request <paramref name="find"/> returns: the one way every page decides. False, with the
    /// request answered, when there is no such open request or it stays too busy to write.
    /// </summary>
    internal static async Task<bool> RecordAsync(HttpContext context, IOpenIddictTokenManager tokens, Func<Task<Found?>> find, bool approved)
    {
        Found request;

        // A poll of the client writes to a pending entry too, so a lost race is retried while the request stays open.
        for (var attempt = 0; ; attempt++)
        {
            var found = await find().ConfigureAwait(false);
            if (found is not { } candidate || !candidate.Open)
            {
                await SignInHtml.ApprovalClosedAsync(context).ConfigureAwait(false);
                return false;
            }

            var descriptor = await DecisionAsync(context, tokens, candidate.Token, approved).ConfigureAwait(false);
            try
            {
                await tokens.UpdateAsync(candidate.Token, descriptor, context.RequestAborted).ConfigureAwait(false);
                request = candidate;
                break;
            }
            catch (OpenIddictExceptions.ConcurrencyException) when (attempt < 4)
            {
                // Changed in the meantime: look again, and close only when the request is no longer open.
            }
            catch (OpenIddictExceptions.ConcurrencyException)
            {
                // Out of attempts: only a request that is no longer open is closed; an open one can be tried again.
                var latest = await find().ConfigureAwait(false);
                if (latest is not { Open: true })
                {
                    await SignInHtml.ApprovalClosedAsync(context).ConfigureAwait(false);
                    return false;
                }

                await BusyAsync(context).ConfigureAwait(false);
                return false;
            }
        }

        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("MagicLink.SignIn");
        Decided(logger, request.Id, approved ? ApprovedStatus : DeniedStatus);
        return true;
    }

    /// <summary>The entry of <paramref name="token"/> as the decision leaves it: its status, and when it was decided.</summary>
    private static async Task<OpenIddictTokenDescriptor> DecisionAsync(HttpContext context, IOpenIddictTokenManager tokens, object token, bool approved)
    {
        var descriptor = new OpenIddictTokenDescriptor();
        await tokens.PopulateAsync(descriptor, token, context.RequestAborted).ConfigureAwait(false);
        descriptor.Status = approved ? ApprovedStatus : DeniedStatus;
        var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        descriptor.Properties[DecidedAtProperty] = CibaEndpoint.JsonString(now.ToString("O", CultureInfo.InvariantCulture));
        return descriptor;
    }

    private static async Task BusyAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.RetryAfter = "1";
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync("The request is busy. Go back and press the button again.", context.RequestAborted).ConfigureAwait(false);
    }

    private static async Task<Found?> FindAsync(HttpContext context, IOpenIddictTokenManager tokens, string? value)
    {
        var dot = value?.IndexOf('.', StringComparison.Ordinal) ?? -1;
        if (value is null || dot <= 0 || dot == value.Length - 1)
        {
            return null;
        }

        var id = value[..dot];
        var token = await tokens.FindByIdAsync(id, context.RequestAborted).ConfigureAwait(false);
        if (token is null || !await tokens.HasTypeAsync(token, CibaEndpoint.TokenType, context.RequestAborted).ConfigureAwait(false))
        {
            return null;
        }

        var properties = await tokens.GetPropertiesAsync(token, context.RequestAborted).ConfigureAwait(false);
        if (!TryGet(properties, LinkHashProperty, out var stored)
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(stored), Encoding.UTF8.GetBytes(Hash(value[(dot + 1)..]))))
        {
            return null;
        }

        return await DescribeAsync(context, tokens, token, id).ConfigureAwait(false);
    }

    /// <summary>What a page shows of the request in <paramref name="token"/>, and whether it can still be decided.</summary>
    internal static async Task<Found> DescribeAsync(HttpContext context, IOpenIddictTokenManager tokens, object token, string id)
    {
        var properties = await tokens.GetPropertiesAsync(token, context.RequestAborted).ConfigureAwait(false);
        var status = await tokens.GetStatusAsync(token, context.RequestAborted).ConfigureAwait(false);
        var expiration = await tokens.GetExpirationDateAsync(token, context.RequestAborted).ConfigureAwait(false);
        var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        var expires = expiration ?? DateTimeOffset.MinValue;
        var open = string.Equals(status, CibaEndpoint.PendingStatus, StringComparison.Ordinal) && expires > now;
        TryGet(properties, ClientNameProperty, out var clientName);
        TryGet(properties, CibaEndpoint.BindingMessageProperty, out var bindingMessage);
        return new Found(token, id, open, clientName ?? string.Empty, bindingMessage ?? string.Empty, expires);
    }

    private static bool TryGet(ImmutableDictionary<string, JsonElement> properties, string name, out string value)
    {
        if (properties.TryGetValue(name, out var element) && element.ValueKind == JsonValueKind.String && element.GetString() is { } text)
        {
            value = text;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static IOpenIddictTokenManager Tokens(HttpContext context) => context.RequestServices.GetRequiredService<IOpenIddictTokenManager>();

    // Neither the link nor its value is logged: only the request's id.
    [LoggerMessage(Level = LogLevel.Information, Message = "Approval request {RequestId} was decided: {Decision}.")]
    private static partial void Decided(ILogger logger, string requestId, string decision);

    internal readonly record struct Found(object Token, string Id, bool Open, string ClientName, string BindingMessage, DateTimeOffset ExpiresAt);
}
