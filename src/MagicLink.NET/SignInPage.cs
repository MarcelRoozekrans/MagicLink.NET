using System.Net.Mail;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server;

namespace MagicLink;

/// <summary>
/// The sign-in page: a person types their email address, receives a link and a code, and confirms the sign-in by
/// pressing the button on the page the link opens, or by typing the code, in the browser that started it (ADR-011,
/// ADR-249). Only a POST from that browser starts a session; opening the link never does.
/// </summary>
internal static partial class SignInPage
{
    /// <summary>Where the email address is asked for; the authorization endpoint sends people here.</summary>
    public const string Path = MagicLinkSession.SignInPath;

    /// <summary>Where the code is typed.</summary>
    public const string CodePath = Path + "/code";

    /// <summary>Where the link in the email points.</summary>
    public const string LinkPath = Path + "/link";

    /// <summary>The query and form field with the path to return to.</summary>
    public const string ReturnUrlField = "ReturnUrl";

    /// <summary>The form field with the email address.</summary>
    public const string EmailField = "email";

    /// <summary>The form field with the code.</summary>
    public const string CodeField = "code";

    /// <summary>The query and form field with the link token.</summary>
    public const string TokenField = "token";

    // The longest address SMTP can deliver to.
    private const int MaxEmailLength = 254;

    /// <summary>Maps the sign-in page under <see cref="Path"/>.</summary>
    public static IEndpointRouteBuilder MapSignInPage(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, new RequestDelegate(EmailFormAsync));
        endpoints.MapPost(Path, new RequestDelegate(StartAsync));
        endpoints.MapGet(CodePath, new RequestDelegate(CodeFormAsync));
        endpoints.MapPost(CodePath, new RequestDelegate(ConfirmCodeAsync));
        endpoints.MapGet(LinkPath, new RequestDelegate(LinkAsync));
        endpoints.MapPost(LinkPath, new RequestDelegate(ConfirmLinkAsync));
        return endpoints;
    }

    /// <summary>Asks for the email address, for a sign-in that returns to a path on this site.</summary>
    internal static Task EmailFormAsync(HttpContext context)
    {
        var returnUrl = context.Request.Query[ReturnUrlField].ToString();
        if (!LocalUrl.IsLocal(returnUrl))
        {
            return SignInHtml.BadRequestAsync(context);
        }

        return SignInHtml.EmailFormAsync(context, Antiforgery(context).GetAndStoreTokens(context), returnUrl, email: null, error: null, StatusCodes.Status200OK);
    }

    /// <summary>
    /// Starts a sign-in request for the typed address, binds it to this browser, queues the email with the link and code
    /// when the source of who may sign in knows the address and neither it nor the client got or started too many lately,
    /// and moves on to the page that asks for the code. The answer takes at least
    /// <see cref="MagicLinkOptions.MinimumAnswerTime"/>, for every address (criterion 9).
    /// </summary>
    internal static async Task StartAsync(HttpContext context)
    {
        var form = await ReadFormAsync(context).ConfigureAwait(false);
        var returnUrl = form?[ReturnUrlField].ToString() ?? string.Empty;
        if (form is null || !LocalUrl.IsLocal(returnUrl))
        {
            await SignInHtml.BadRequestAsync(context).ConfigureAwait(false);
            return;
        }

        var typed = form[EmailField].ToString().Trim();
        if (!IsEmailAddress(typed))
        {
            await SignInHtml.EmailFormAsync(context, Antiforgery(context).GetAndStoreTokens(context), returnUrl, typed, "Type a valid email address.", StatusCodes.Status400BadRequest).ConfigureAwait(false);
            return;
        }

        // From here on the work depends on the address, so the answer waits until the minimum answer time has passed,
        // also when the work fails: it takes as long as the slower of the two, not their sum. Nothing has been sent when
        // this returns, so the wait does not change the answer.
        var services = context.RequestServices;
        var options = services.GetRequiredService<IOptions<MagicLinkOptions>>().Value;
        var time = services.GetRequiredService<TimeProvider>();
        var startedAt = time.GetTimestamp();
        var answeredAt = time.GetUtcNow() + options.MinimumAnswerTime;
        var floor = options.MinimumAnswerTime > TimeSpan.Zero
            ? Task.Delay(options.MinimumAnswerTime, time, context.RequestAborted)
            : Task.CompletedTask;
        string? requestId = null;
        try
        {
            requestId = await StartRequestAsync(context, typed, returnUrl, options, answeredAt).ConfigureAwait(false);
        }
        finally
        {
            // The work alone, not the wait: work that fits within the minimum answer time is hidden by it, however late
            // the wait itself ends.
            var worked = time.GetElapsedTime(startedAt);

            // An aborted request ends the wait early; that ending is no failure of its own.
            await floor.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (options.MinimumAnswerTime > TimeSpan.Zero && worked > options.MinimumAnswerTime)
            {
                var logger = Logger(context);
                SlowerThanMinimum(logger, requestId ?? "none", worked, options.MinimumAnswerTime);
            }
        }
    }

    /// <summary>
    /// The part of <see cref="StartAsync"/> that depends on the address: starts the request, with or without an email,
    /// sets the binding cookie and the redirect to the code page. Returns the id of the request. The answer goes out at
    /// <paramref name="answeredAt"/> at the earliest, so the code and the cookie last from then.
    /// </summary>
    private static async Task<string> StartRequestAsync(HttpContext context, string typed, string returnUrl, MagicLinkOptions options, DateTimeOffset answeredAt)
    {
        var services = context.RequestServices;
        var email = MagicLinkSession.Normalize(typed);

        // The client's limit comes first: a client over it is not looked up, so the limit also caps how many addresses one
        // machine can time against the source. Every sign-in still counts, known or not (criterion 8).
        var clientMayStart = ClientMayStart(context, options);
        var access = clientMayStart
            ? await services.GetRequiredService<ISignInSource>().LookUpAsync(email, context.RequestAborted).ConfigureAwait(false)
            : SignInAccess.Refused;

        // Read after the lookup, which may take a while, so the code's lifetime starts when the request does. The person
        // gets the answer only once the minimum answer time has passed, so the lifetime is lengthened by what is left of
        // that wait: the code and the binding cookie last CodeLifetime from the moment the answer goes out.
        var now = Now(context);
        var lifetime = options.CodeLifetime + (answeredAt > now ? answeredAt - now : TimeSpan.Zero);
        var limit = services.GetRequiredService<SignInMailLimit>();
        DateTimeOffset reserved = default;
        var withoutEmail = !clientMayStart ? NoEmail.TooManyFromClient
            : !access.MaySignIn ? NoEmail.Refused
            : !limit.TryReserve(email, options.MaxEmailsPerAddress, options.EmailLimitWindow, out reserved) ? NoEmail.TooManyForAddress
            : (NoEmail?)null;

        // An address that may not sign in, that got enough emails for now, or that a client asked for after starting too
        // many sign-ins, gets a request too, one that nobody can confirm, and no email: the answer and the code page are
        // the same as when an email goes out (spec "confirm sign-in with a link or a code", criteria 4, 7 and 8). The
        // time to answer is evened out by the minimum answer time in StartAsync, as far as the work fits within it
        // (criterion 9).
        var (requestId, cookie, expiresAt) = withoutEmail is { } reason
            ? await StartWithoutEmailAsync(context, email, returnUrl, now, lifetime, options, reason).ConfigureAwait(false)
            : await StartWithEmailAsync(context, email, returnUrl, now, lifetime, options, limit, reserved).ConfigureAwait(false);

        context.Response.Cookies.Append(SignInRequest.BindingCookie, cookie, BindingCookieOptions(expiresAt));

        // 303: the browser follows with a GET, so reloading the next page does not start another request.
        context.Response.StatusCode = StatusCodes.Status303SeeOther;
        context.Response.Headers.Location = context.Request.PathBase + CodePath;
        return requestId;
    }

    /// <summary>
    /// Starts a sign-in request and queues its email; returns its id and the value of the binding cookie. The email reserved with
    /// <paramref name="limit"/> at <paramref name="reserved"/> is released when it does not go into the queue. The request
    /// works for <paramref name="lifetime"/> from <paramref name="now"/>, or longer when creating it overran the minimum
    /// answer time; returns until when.
    /// </summary>
    private static async Task<(string RequestId, string Cookie, DateTimeOffset ExpiresAt)> StartWithEmailAsync(
        HttpContext context, string email, string returnUrl, DateTimeOffset now, TimeSpan lifetime, MagicLinkOptions options, SignInMailLimit limit, DateTimeOffset reserved)
    {
        var queued = false;
        try
        {
            var (request, cookie, linkToken, code) = await SignInRequest.CreateAsync(
                Tokens(context), email, returnUrl, now, lifetime, context.RequestAborted).ConfigureAwait(false);
            var expiresAt = await KeepWholeLifetimeAsync(context, request, now + lifetime, options.CodeLifetime).ConfigureAwait(false);
            var logger = Logger(context);
            Started(logger, request.Id);

            // Sent in the background (ADR-015): the answer does not wait for the mail server.
            queued = context.RequestServices.GetRequiredService<SignInMailQueue>().Enqueue(
                new SignInMessage(email, LinkTo(context, linkToken), code, expiresAt, request.Id));
            return (request.Id, cookie, expiresAt);
        }
        finally
        {
            // Only an email that went into the queue counts against the address.
            if (!queued)
            {
                limit.Release(email, reserved);
            }
        }
    }

    /// <summary>
    /// Counts this sign-in against the client's IP address (criterion 8); false when the client started too many
    /// lately. Every sign-in counts, for a known or an unknown address, and none is given back. A request without a
    /// remote address, as on a test server in memory, is not counted.
    /// </summary>
    private static bool ClientMayStart(HttpContext context, MagicLinkOptions options)
    {
        var address = context.Connection.RemoteIpAddress;
        return address is null
            || context.RequestServices.GetRequiredService<SignInClientLimit>().TryReserve(
                SignInClientLimit.Key(address), options.MaxSignInsPerClient, options.ClientLimitWindow, out _);
    }

    /// <summary>
    /// Starts a sign-in request that gets no email, for the given <paramref name="reason"/>. Returns its id and the value
    /// of the binding cookie, and until when it lasts: <paramref name="lifetime"/> from <paramref name="now"/>, or longer
    /// when creating it overran the minimum answer time, as one with an email does.
    /// </summary>
    private static async Task<(string RequestId, string Cookie, DateTimeOffset ExpiresAt)> StartWithoutEmailAsync(
        HttpContext context, string email, string returnUrl, DateTimeOffset now, TimeSpan lifetime, MagicLinkOptions options, NoEmail reason)
    {
        var (request, cookie) = await SignInRequest.CreateWithoutEmailAsync(
            Tokens(context), email, returnUrl, now, lifetime, context.RequestAborted).ConfigureAwait(false);
        var expiresAt = await KeepWholeLifetimeAsync(context, request, now + lifetime, options.CodeLifetime).ConfigureAwait(false);
        var logger = Logger(context);
        switch (reason)
        {
            case NoEmail.TooManyFromClient:
                TooManyFromClient(logger, request.Id, options.MaxSignInsPerClient, options.ClientLimitWindow);
                break;
            case NoEmail.TooManyForAddress:
                TooManyEmails(logger, request.Id, options.MaxEmailsPerAddress, options.EmailLimitWindow);
                break;
            default:
                Refused(logger, request.Id);
                break;
        }

        return (request.Id, cookie, expiresAt);
    }

    /// <summary>
    /// The request was given <paramref name="codeLifetime"/> from when the answer was planned to go out. When the work
    /// up to now overran the minimum answer time, the answer goes out later, so the request is lengthened to
    /// <paramref name="codeLifetime"/> from now, the last moment before it goes out: link, code and binding cookie last
    /// <paramref name="codeLifetime"/> from the answer (criterion 9). Returns until when the request lasts.
    /// </summary>
    private static async Task<DateTimeOffset> KeepWholeLifetimeAsync(HttpContext context, SignInRequest request, DateTimeOffset expiresAt, TimeSpan codeLifetime)
    {
        var lengthened = Now(context) + codeLifetime;
        if (lengthened <= expiresAt)
        {
            return expiresAt;
        }

        // Nobody holds the link or the cookie yet, so nothing else changes the request in between; should it happen all
        // the same, the request keeps its lifetime.
        return await request.TryExtendAsync(Tokens(context), lengthened, context.RequestAborted).ConfigureAwait(false) ? lengthened : expiresAt;
    }

    /// <summary>Asks for the code of the sign-in request this browser started.</summary>
    internal static async Task CodeFormAsync(HttpContext context)
    {
        var request = await SignInRequest.FindByCookieAsync(Tokens(context), BindingCookie(context), context.RequestAborted).ConfigureAwait(false);
        if (request is null || !request.IsUsable(Now(context), MaxAttempts(context)))
        {
            await SignInHtml.NoLongerValidAsync(context).ConfigureAwait(false);
            return;
        }

        await SignInHtml.CodeFormAsync(context, Antiforgery(context).GetAndStoreTokens(context), request.Email, error: null, StatusCodes.Status200OK).ConfigureAwait(false);
    }

    /// <summary>Signs the person in when the typed code belongs to the sign-in request this browser started.</summary>
    internal static async Task ConfirmCodeAsync(HttpContext context)
    {
        var form = await ReadFormAsync(context).ConfigureAwait(false);
        if (form is null)
        {
            await SignInHtml.BadRequestAsync(context).ConfigureAwait(false);
            return;
        }

        var tokens = Tokens(context);
        var cookie = BindingCookie(context);
        var request = await SignInRequest.FindByCookieAsync(tokens, cookie, context.RequestAborted).ConfigureAwait(false);
        if (request is null)
        {
            await SignInHtml.NoLongerValidAsync(context).ConfigureAwait(false);
            return;
        }

        var maxAttempts = MaxAttempts(context);
        var outcome = await request.TryCodeAsync(tokens, cookie!, form[CodeField].ToString(), Now(context), maxAttempts, context.RequestAborted).ConfigureAwait(false);
        switch (outcome)
        {
            case CodeOutcome.SignedIn:
                await CompleteAsync(context, request).ConfigureAwait(false);
                return;

            case CodeOutcome.Wrong:
                var wrongLogger = Logger(context);
                WrongCode(wrongLogger, request.Id);
                await SignInHtml.CodeFormAsync(context, Antiforgery(context).GetAndStoreTokens(context), request.Email, WrongCodeMessage(request.AttemptsLeft(maxAttempts)), StatusCodes.Status400BadRequest).ConfigureAwait(false);
                return;

            case CodeOutcome.TryAgain:
                await SignInHtml.CodeFormAsync(context, Antiforgery(context).GetAndStoreTokens(context), request.Email, "That did not work. Type the code once more.", StatusCodes.Status409Conflict).ConfigureAwait(false);
                return;

            default:
                var invalidLogger = Logger(context);
                NoLongerValid(invalidLogger, request.Id);
                await SignInHtml.NoLongerValidAsync(context).ConfigureAwait(false);
                return;
        }
    }

    /// <summary>
    /// The page the email links to. Opening it never signs anyone in. In the browser that started the sign-in it shows
    /// the button that does; anywhere else it tells the person to type the code there (ADR-249).
    /// </summary>
    internal static async Task LinkAsync(HttpContext context)
    {
        var linkToken = context.Request.Query[TokenField].ToString();
        var request = await SignInRequest.FindByLinkAsync(Tokens(context), linkToken, context.RequestAborted).ConfigureAwait(false);
        if (request is null || !request.IsUsable(Now(context), MaxAttempts(context)))
        {
            await SignInHtml.NoLongerValidAsync(context).ConfigureAwait(false);
            return;
        }

        if (!request.BelongsTo(BindingCookie(context)))
        {
            var logger = Logger(context);
            OtherBrowser(logger, request.Id);
            await SignInHtml.OtherBrowserAsync(context, StatusCodes.Status200OK).ConfigureAwait(false);
            return;
        }

        await SignInHtml.ConfirmFormAsync(context, Antiforgery(context).GetAndStoreTokens(context), request.Email, linkToken).ConfigureAwait(false);
    }

    /// <summary>Signs the person in when the button is pressed in the browser that started the sign-in.</summary>
    internal static async Task ConfirmLinkAsync(HttpContext context)
    {
        var form = await ReadFormAsync(context).ConfigureAwait(false);
        if (form is null)
        {
            await SignInHtml.BadRequestAsync(context).ConfigureAwait(false);
            return;
        }

        var tokens = Tokens(context);
        var request = await SignInRequest.FindByLinkAsync(tokens, form[TokenField].ToString(), context.RequestAborted).ConfigureAwait(false);
        if (request is null || !request.IsUsable(Now(context), MaxAttempts(context)))
        {
            await SignInHtml.NoLongerValidAsync(context).ConfigureAwait(false);
            return;
        }

        if (!request.BelongsTo(BindingCookie(context)))
        {
            var logger = Logger(context);
            OtherBrowser(logger, request.Id);
            await SignInHtml.OtherBrowserAsync(context, StatusCodes.Status403Forbidden).ConfigureAwait(false);
            return;
        }

        if (!await request.TryRedeemAsync(tokens, Now(context), context.RequestAborted).ConfigureAwait(false))
        {
            await SignInHtml.NoLongerValidAsync(context).ConfigureAwait(false);
            return;
        }

        await CompleteAsync(context, request).ConfigureAwait(false);
    }

    /// <summary>Starts the session for the confirmed request and returns to where the sign-in started.</summary>
    private static async Task CompleteAsync(HttpContext context, SignInRequest request)
    {
        // Checked when the request started; checked again, since the store is outside this page's control.
        if (!LocalUrl.IsLocal(request.ReturnUrl))
        {
            await SignInHtml.BadRequestAsync(context).ConfigureAwait(false);
            return;
        }

        context.Response.Cookies.Delete(SignInRequest.BindingCookie, BindingCookieOptions(expires: null));
        await MagicLinkSession.SignInAsync(context, request.Email).ConfigureAwait(false);
        var logger = Logger(context);
        SignedIn(logger, request.Id);
        await Results.LocalRedirect(request.ReturnUrl).ExecuteAsync(context).ConfigureAwait(false);
    }

    /// <summary>The posted form, or null when it is not a form or fails the antiforgery check.</summary>
    internal static async Task<IFormCollection?> ReadFormAsync(HttpContext context)
    {
        if (!context.Request.HasFormContentType)
        {
            return null;
        }

        if (!await Antiforgery(context).IsRequestValidAsync(context).ConfigureAwait(false))
        {
            var logger = Logger(context);
            AntiforgeryFailed(logger);
            return null;
        }

        return await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    /// The page the email links to, under the issuer: the address applications know MagicLink.NET by. The request's
    /// own Host header is not used, so a forged one cannot send the link token to another site.
    /// </summary>
    private static Uri LinkTo(HttpContext context, string linkToken)
    {
        // AddMagicLinkServer refuses to start without an issuer, so it is set here.
        var issuer = context.RequestServices.GetRequiredService<IOptionsMonitor<OpenIddictServerOptions>>().CurrentValue.Issuer!;
        return new Uri(issuer.AbsoluteUri.TrimEnd('/') + LinkPath + "?" + TokenField + "=" + Uri.EscapeDataString(linkToken));
    }

    /// <summary>Whether <paramref name="typed"/> is a single email address, as SMTP can deliver to, with nothing around it.</summary>
    internal static bool IsEmailAddress(string typed) =>
        typed.Length is > 0 and <= MaxEmailLength
        && MailAddress.TryCreate(typed, out var address)
        && string.Equals(address.Address, typed, StringComparison.Ordinal);

    private static string WrongCodeMessage(int attemptsLeft) =>
        attemptsLeft == 1 ? "That code is not right. You can try once more." : $"That code is not right. You can try {attemptsLeft} more times.";

    private static CookieOptions BindingCookieOptions(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,
        Secure = true,

        // Lax: sent when the link in the email opens the page, a top-level navigation from another site, so the page
        // can tell whether this is the browser that started the sign-in; never sent with a form posted from another site.
        SameSite = SameSiteMode.Lax,
        Path = "/",
        Expires = expires,
        IsEssential = true,
    };

    private static string? BindingCookie(HttpContext context) => context.Request.Cookies[SignInRequest.BindingCookie];

    private static IOpenIddictTokenManager Tokens(HttpContext context) => context.RequestServices.GetRequiredService<IOpenIddictTokenManager>();

    internal static IAntiforgery Antiforgery(HttpContext context) => context.RequestServices.GetRequiredService<IAntiforgery>();

    private static int MaxAttempts(HttpContext context) => context.RequestServices.GetRequiredService<IOptions<MagicLinkOptions>>().Value.MaxCodeAttempts;

    private static DateTimeOffset Now(HttpContext context) => context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();

    private static ILogger Logger(HttpContext context) => context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("MagicLink.SignIn");

    [LoggerMessage(Level = LogLevel.Information, Message = "Sign-in request {RequestId} started.")]
    private static partial void Started(ILogger logger, string requestId);

    // The address stays out of the log, as in every log entry of this page.
    [LoggerMessage(Level = LogLevel.Information, Message = "Sign-in request {RequestId} was refused: by the source of who may sign in, the address may not sign in. No email is sent; the person sees the same answer as for a known address.")]
    private static partial void Refused(ILogger logger, string requestId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sign-in request {RequestId} gets no email: the address already got {MaxEmails} sign-in emails within {Window}. The person sees the same answer as when an email goes out.")]
    private static partial void TooManyEmails(ILogger logger, string requestId, int maxEmails, TimeSpan window);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sign-in request {RequestId} gets no email: its client IP address already started {MaxSignIns} sign-ins within {Window}. The person sees the same answer as when an email goes out.")]
    private static partial void TooManyFromClient(ILogger logger, string requestId, int maxSignIns, TimeSpan window);

    // Logged for any address, so it says nothing of whether the address is known; the address itself stays out.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Starting sign-in request {RequestId} took {Elapsed}, longer than the minimum answer time of {MinimumAnswerTime}, so its time to answer may tell whether the address may sign in. Make the source of who may sign in answer faster, or raise MinimumAnswerTime.")]
    private static partial void SlowerThanMinimum(ILogger logger, string requestId, TimeSpan elapsed, TimeSpan minimumAnswerTime);

    [LoggerMessage(Level = LogLevel.Information, Message = "Sign-in request {RequestId} was confirmed; the person is signed in.")]
    private static partial void SignedIn(ILogger logger, string requestId);

    [LoggerMessage(Level = LogLevel.Information, Message = "A wrong code was typed for sign-in request {RequestId}.")]
    private static partial void WrongCode(ILogger logger, string requestId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Sign-in request {RequestId} no longer works: it was used, expired, or ran out of attempts.")]
    private static partial void NoLongerValid(ILogger logger, string requestId);

    [LoggerMessage(Level = LogLevel.Information, Message = "The link of sign-in request {RequestId} was opened in another browser; it does not sign in there.")]
    private static partial void OtherBrowser(ILogger logger, string requestId);

    [LoggerMessage(Level = LogLevel.Information, Message = "A sign-in form failed the antiforgery check.")]
    private static partial void AntiforgeryFailed(ILogger logger);

    /// <summary>Why a sign-in request gets no email.</summary>
    private enum NoEmail
    {
        /// <summary>The source of who may sign in does not allow the address.</summary>
        Refused,

        /// <summary>The address got enough emails for now (criterion 7).</summary>
        TooManyForAddress,

        /// <summary>The client's IP address started enough sign-ins for now (criterion 8).</summary>
        TooManyFromClient,
    }
}
