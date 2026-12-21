using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace MagicLink;

/// <summary>
/// The CIBA backchannel authentication endpoint, poll mode only. OpenIddict has no such endpoint, so this one
/// authenticates the client itself and stores each open request as an OpenIddict token entry.
/// </summary>
internal static partial class CibaEndpoint
{
    public const string Path = "connect/ciba";

    /// <summary>The token type of an open CIBA request.</summary>
    public const string TokenType = "urn:magiclink:ciba-request";

    /// <summary>The status of a request nobody has decided yet.</summary>
    public const string PendingStatus = "pending";

    /// <summary>The property that holds the request's <c>binding_message</c>.</summary>
    public const string BindingMessageProperty = "binding_message";

    /// <summary>The property that holds the request's scopes, separated by spaces.</summary>
    public const string ScopesProperty = "scopes";

    public const string UnknownUserId = "unknown_user_id";

    public const int IntervalSeconds = 5;

    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromSeconds(600);

    private const int RequestIdBytes = 32;

    private static readonly JsonElement DeliveryModes = ParseDeliveryModes();

    private static JsonElement ParseDeliveryModes()
    {
        using var document = JsonDocument.Parse("[\"poll\"]");
        return document.RootElement.Clone();
    }

    /// <summary>Adds the endpoint and the delivery mode to the discovery document.</summary>
    public static void AddDiscovery(OpenIddictServerBuilder options) =>
        options.AddEventHandler<OpenIddictServerEvents.HandleConfigurationRequestContext>(handler => handler
            .UseInlineHandler(static context =>
            {
                var issuer = (context.Issuer ?? context.Options.Issuer!).AbsoluteUri.TrimEnd('/');
                context.Metadata["backchannel_authentication_endpoint"] = issuer + "/" + Path;
                context.Metadata["backchannel_token_delivery_modes_supported"] = new OpenIddictParameter(DeliveryModes);
                return default;
            })
            .SetOrder(int.MaxValue - 100_000)
            .SetType(OpenIddictServerHandlerType.Custom));

    /// <summary>The hash a request is stored under: the <c>auth_req_id</c> itself is never stored.</summary>
    internal static string Hash(string authReqId) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(authReqId)));

    /// <summary>Answers a backchannel authentication request.</summary>
    public static async Task HandleAsync(HttpContext context)
    {
        var services = context.RequestServices;
        var unsuitable = Unsuitable(context);
        if (unsuitable is not null)
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, Errors.InvalidRequest, unsuitable).ConfigureAwait(false);
            return;
        }

        var form = await ReadFormAsync(context).ConfigureAwait(false);
        var malformed = form is null ? "The request's form could not be read." : Malformed(context, form);
        if (malformed is not null || form is null)
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, Errors.InvalidRequest, malformed ?? string.Empty).ConfigureAwait(false);
            return;
        }

        var applications = services.GetRequiredService<IOpenIddictApplicationManager>();

        var application = await AuthenticateAsync(context, form, applications).ConfigureAwait(false);
        if (application is null)
        {
            context.Response.Headers.WWWAuthenticate = "Basic";
            await WriteErrorAsync(context, StatusCodes.Status401Unauthorized, Errors.InvalidClient, "The client could not be authenticated.").ConfigureAwait(false);
            return;
        }

        if (!await applications.HasPermissionAsync(application, MagicLinkCiba.Permission, context.RequestAborted).ConfigureAwait(false))
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, Errors.UnauthorizedClient, "The client may not use CIBA.").ConfigureAwait(false);
            return;
        }

        var scopes = form[Parameters.Scope].ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToArray();
        var (problem, lifetime) = Check(form, scopes);
        if (problem is not null)
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, Errors.InvalidRequest, problem).ConfigureAwait(false);
            return;
        }

        if (!await ScopesAllowedAsync(context, application, applications, scopes).ConfigureAwait(false))
        {
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, Errors.InvalidScope, "The client may not ask for one of the scopes.").ConfigureAwait(false);
            return;
        }

        var email = MagicLinkSession.Normalize(form["login_hint"].ToString());
        var access = await services.GetRequiredService<ISignInSource>().LookUpAsync(email, context.RequestAborted).ConfigureAwait(false);
        if (!access.MaySignIn)
        {
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("MagicLink.SignIn");
            Refused(logger);
            await WriteErrorAsync(context, StatusCodes.Status400BadRequest, UnknownUserId, "The person is not known.").ConfigureAwait(false);
            return;
        }

        var authReqId = await StoreAsync(context, application, applications, email, form["binding_message"].ToString(), scopes, lifetime).ConfigureAwait(false);
        await WriteAcceptedAsync(context, authReqId, lifetime).ConfigureAwait(false);
    }

    /// <summary>What is wrong with the transport of the request, or null: it needs HTTPS and a form body.</summary>
    private static string? Unsuitable(HttpContext context)
    {
        var transport = context.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<OpenIddict.Server.AspNetCore.OpenIddictServerAspNetCoreOptions>>().CurrentValue;
        if (!transport.DisableTransportSecurityRequirement && !context.Request.IsHttps)
        {
            return "This endpoint requires HTTPS.";
        }

        return Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var mediaType)
            && string.Equals(mediaType.MediaType.Value, "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)
            ? null
            : "The request must be an application/x-www-form-urlencoded post.";
    }

    /// <summary>
    /// The request's form, or null when it breaks a limit of <c>FormOptions</c>, such as too many keys or a value that is
    /// too long, or the server's request body size limit. This endpoint is outside OpenIddict's pipeline, so it turns that
    /// into an OAuth error itself.
    /// </summary>
    private static async Task<IFormCollection?> ReadFormAsync(HttpContext context)
    {
        try
        {
            return await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidDataException or BadHttpRequestException)
        {
            return null;
        }
    }

    /// <summary>What is wrong with how the request is sent, or null: repeated parameters and two authentication methods.</summary>
    private static string? Malformed(HttpContext context, IFormCollection form)
    {
        foreach (var name in new[] { Parameters.ClientId, Parameters.ClientSecret, Parameters.Scope, "login_hint", "binding_message", "requested_expiry" })
        {
            if (form.TryGetValue(name, out var values) && values.Count > 1)
            {
                return name + " must not be repeated.";
            }
        }

        return context.Request.Headers.Authorization.ToString().StartsWith("Basic ", StringComparison.OrdinalIgnoreCase) && form.ContainsKey(Parameters.ClientSecret)
            ? "The client must use one authentication method."
            : null;
    }

    /// <summary>Whether every scope exists and the client may have it; <c>offline_access</c> needs the refresh token grant.</summary>
    private static async Task<bool> ScopesAllowedAsync(HttpContext context, object application, IOpenIddictApplicationManager applications, string[] scopes)
    {
        var services = context.RequestServices;
        var scopeManager = services.GetRequiredService<IOpenIddictScopeManager>();
        var registered = services.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<OpenIddictServerOptions>>().CurrentValue.Scopes;
        foreach (var scope in scopes)
        {
            var allowed = scope switch
            {
                Scopes.OpenId => true,
                Scopes.OfflineAccess => await applications.HasPermissionAsync(application, Permissions.GrantTypes.RefreshToken, context.RequestAborted).ConfigureAwait(false),
                _ => (registered.Contains(scope) || await scopeManager.FindByNameAsync(scope, context.RequestAborted).ConfigureAwait(false) is not null)
                    && await applications.HasPermissionAsync(application, Permissions.Prefixes.Scope + scope, context.RequestAborted).ConfigureAwait(false),
            };
            if (!allowed)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Stores the open request as a token entry under the hash of a new <c>auth_req_id</c>, and returns the id.</summary>
    private static async Task<string> StoreAsync(HttpContext context, object application, IOpenIddictApplicationManager applications, string email, string bindingMessage, string[] scopes, TimeSpan lifetime)
    {
        var authReqId = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(RequestIdBytes));
        var now = context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
        var descriptor = new OpenIddictTokenDescriptor
        {
            ApplicationId = await applications.GetIdAsync(application, context.RequestAborted).ConfigureAwait(false),
            Subject = email,
            Type = TokenType,
            Status = PendingStatus,
            ReferenceId = Hash(authReqId),
            CreationDate = now,
            ExpirationDate = now + lifetime,
        };
        descriptor.Properties[BindingMessageProperty] = JsonString(bindingMessage);
        descriptor.Properties[ScopesProperty] = JsonString(string.Join(' ', scopes));
        await context.RequestServices.GetRequiredService<IOpenIddictTokenManager>().CreateAsync(descriptor, context.RequestAborted).ConfigureAwait(false);
        return authReqId;
    }

    /// <summary>The client of the request, or null when it did not authenticate as a confidential client.</summary>
    private static async Task<object?> AuthenticateAsync(HttpContext context, IFormCollection form, IOpenIddictApplicationManager applications)
    {
        var (clientId, secret) = ClientCredentials(context, form);
        var application = clientId is null ? null : await applications.FindByClientIdAsync(clientId, context.RequestAborted).ConfigureAwait(false);
        if (application is null
            || string.IsNullOrEmpty(secret)
            || !string.Equals(await applications.GetClientTypeAsync(application, context.RequestAborted).ConfigureAwait(false), ClientTypes.Confidential, StringComparison.Ordinal)
            || !await applications.ValidateClientSecretAsync(application, secret, context.RequestAborted).ConfigureAwait(false))
        {
            return null;
        }

        return application;
    }

    private static async Task WriteAcceptedAsync(HttpContext context, string authReqId, TimeSpan lifetime)
    {
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = "application/json";
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Pragma = "no-cache";
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("auth_req_id", authReqId);
            writer.WriteNumber("expires_in", (long)lifetime.TotalSeconds);
            writer.WriteNumber("interval", IntervalSeconds);
            writer.WriteEndObject();
        }

        await context.Response.Body.WriteAsync(buffer.WrittenMemory, context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>What is wrong with the request's own parameters, or null, and the lifetime it asks for.</summary>
    private static (string? Problem, TimeSpan Lifetime) Check(IFormCollection form, string[] scopes)
    {
        var problem = Invalid(form, scopes);
        if (problem is not null || !form.TryGetValue("requested_expiry", out var requested))
        {
            return (problem, DefaultLifetime);
        }

        // A positive integer of any size: one too big for a long is still longer than the default, so it is capped too.
        var value = requested.ToString();
        if (value.Length == 0 || !value.All(char.IsAsciiDigit) || value.TrimStart('0').Length == 0)
        {
            return ("requested_expiry must be a positive number of seconds.", DefaultLifetime);
        }

        var cap = (long)DefaultLifetime.TotalSeconds;
        var seconds = long.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? Math.Min(parsed, cap) : cap;
        return (null, TimeSpan.FromSeconds(seconds));
    }

    /// <summary>What is wrong with the request's own parameters, or null.</summary>
    private static string? Invalid(IFormCollection form, string[] scopes)
    {
        if (string.IsNullOrWhiteSpace(form["login_hint"].ToString()))
        {
            return "login_hint is required.";
        }

        if (string.IsNullOrWhiteSpace(form["binding_message"].ToString()))
        {
            return "binding_message is required.";
        }

        if (!scopes.Contains(Scopes.OpenId, StringComparer.Ordinal))
        {
            return "The scope must include openid.";
        }

        foreach (var unsupported in new[] { "request", "request_uri", "login_hint_token", "id_token_hint", "client_notification_token" })
        {
            if (form.ContainsKey(unsupported))
            {
                return unsupported + " is not supported: only poll mode with login_hint is.";
            }
        }

        return null;
    }

    /// <summary>The client's credentials, from <c>client_secret_basic</c> or <c>client_secret_post</c>.</summary>
    private static (string? ClientId, string? Secret) ClientCredentials(HttpContext context, IFormCollection form)
    {
        var header = context.Request.Headers.Authorization.ToString();
        if (header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header["Basic ".Length..].Trim()));
                var colon = decoded.IndexOf(':', StringComparison.Ordinal);
                if (colon > 0)
                {
                    return (Uri.UnescapeDataString(decoded[..colon].Replace('+', ' ')), Uri.UnescapeDataString(decoded[(colon + 1)..].Replace('+', ' ')));
                }
            }
            catch (FormatException)
            {
            }

            return (null, null);
        }

        var id = form[Parameters.ClientId].ToString();
        return (id.Length == 0 ? null : id, form[Parameters.ClientSecret].ToString());
    }

    private static JsonElement JsonString(string value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStringValue(value);
        }

        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        return document.RootElement.Clone();
    }

    private static async Task WriteErrorAsync(HttpContext context, int status, string error, string description)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json";
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Pragma = "no-cache";
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("error", error);
            writer.WriteString("error_description", description);
            writer.WriteEndObject();
        }

        await context.Response.Body.WriteAsync(buffer.WrittenMemory, context.RequestAborted).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "A CIBA request named a person who may not sign in, by the source of who may sign in; nothing is stored.")]
    private static partial void Refused(ILogger logger);
}
