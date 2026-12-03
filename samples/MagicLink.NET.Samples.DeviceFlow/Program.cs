using System.Net;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using MagicLink.Samples.DeviceFlow;

// Sample: a command-line tool that signs a person in with the device authorization grant (RFC 8628) against a
// MagicLink.NET server. The tool shows an address and a user code; the person opens the address in any browser, signs
// in there with the link or the code from the sign-in email, and types the user code. Meanwhile the tool asks the token
// endpoint whether the person approved, and then prints who signed in. It uses only HttpClient and source-generated
// System.Text.Json, so it also runs as a Native AOT binary: dotnet publish -c Release -r linux-x64.
const string Usage = """
    Signs you in to a MagicLink.NET server with the device flow and prints the claims of the id token.

    Usage: magiclink-device-flow --issuer <address> --client-id <id> [--ca-file <file>] [--scope <scopes>]

      --issuer     The server's issuer, such as https://localhost:8443/. Or set MAGICLINK_ISSUER.
      --client-id  A client registered with the device flow, such as magiclink-cli. Or set MAGICLINK_CLIENT_ID.
      --ca-file    A PEM file with a certificate authority to trust for the server's TLS certificate, besides the
                   system's, such as samples/certs/ca.crt from dev-certs.sh. Or set MAGICLINK_CA_FILE.
      --scope      The scopes to ask for; "openid email" by default.
    """;

var issuerText = Environment.GetEnvironmentVariable("MAGICLINK_ISSUER");
var clientId = Environment.GetEnvironmentVariable("MAGICLINK_CLIENT_ID");
var caFile = Environment.GetEnvironmentVariable("MAGICLINK_CA_FILE");
var scope = "openid email";

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--issuer" when i + 1 < args.Length:
            issuerText = args[++i];
            break;
        case "--client-id" when i + 1 < args.Length:
            clientId = args[++i];
            break;
        case "--ca-file" when i + 1 < args.Length:
            caFile = args[++i];
            break;
        case "--scope" when i + 1 < args.Length:
            scope = args[++i];
            break;
        case "-h" or "--help":
            Console.WriteLine(Usage);
            return 0;
        default:
            await Console.Error.WriteLineAsync($"Unknown or incomplete argument '{args[i]}'.{Environment.NewLine}{Environment.NewLine}{Usage}").ConfigureAwait(false);
            return 2;
    }
}

if (string.IsNullOrWhiteSpace(issuerText) || string.IsNullOrWhiteSpace(clientId))
{
    await Console.Error.WriteLineAsync("Give the issuer and the client id." + Environment.NewLine + Environment.NewLine + Usage).ConfigureAwait(false);
    return 2;
}

// The issuer is the base of every address the tool calls. Tokens travel over it, so plain http is only for a server on
// this machine, such as the hosted sample on http://localhost:5080/.
if (!Uri.TryCreate(issuerText.EndsWith('/') ? issuerText : issuerText + "/", UriKind.Absolute, out var issuer) || !IsSafeAddress(issuer))
{
    await Console.Error.WriteLineAsync($"The issuer must be an https address, or http on localhost: '{issuerText}'.").ConfigureAwait(false);
    return 2;
}

using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancel.Cancel();
};

try
{
    using var http = new HttpClient(CreateHandler(caFile)) { Timeout = TimeSpan.FromSeconds(30) };
    var claims = await SignInAsync(http, issuer, clientId, scope, cancel.Token).ConfigureAwait(false);
    PrintClaims(claims);
    return 0;
}
catch (DeviceFlowException exception)
{
    await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
    return 1;
}
catch (HttpRequestException exception) when (exception.InnerException is AuthenticationException)
{
    await Console.Error.WriteLineAsync(
        $"The TLS certificate of {issuer} is not trusted: {exception.InnerException.Message}{Environment.NewLine}" +
        "For a local server with a certificate from samples/dev-certs.sh, pass --ca-file samples/certs/ca.crt.").ConfigureAwait(false);
    return 1;
}
catch (HttpRequestException exception)
{
    await Console.Error.WriteLineAsync(exception.StatusCode is { } status
        ? $"{issuer} answered HTTP {(int)status} {status} where an OpenID Connect server has its discovery document. Is the issuer right?"
        : $"Cannot reach {issuer}: {exception.Message}").ConfigureAwait(false);
    return 1;
}
catch (OperationCanceledException) when (cancel.IsCancellationRequested)
{
    await Console.Error.WriteLineAsync("Stopped.").ConfigureAwait(false);
    return 130;
}
catch (TaskCanceledException)
{
    await Console.Error.WriteLineAsync($"{issuer} did not answer within 30 seconds.").ConfigureAwait(false);
    return 1;
}
catch (Exception exception) when (exception is JsonException or FormatException)
{
    await Console.Error.WriteLineAsync($"{issuer} answered with something that is not what an OpenID Connect server sends: {exception.Message}").ConfigureAwait(false);
    return 1;
}

// The whole device flow: discovery, the device authorization request, then polling the token endpoint.
static async Task<JsonElement> SignInAsync(HttpClient http, Uri issuer, string clientId, string scope, CancellationToken cancellationToken)
{
    // 1. Discovery tells where the device authorization and token endpoints are. On MagicLink.NET they are
    //    /connect/device and /connect/token, but a client should not guess.
    var discovery = await http.GetFromJsonAsync(new Uri(issuer, ".well-known/openid-configuration"), MessagesJson.Default.Discovery, cancellationToken).ConfigureAwait(false)
        ?? throw new DeviceFlowException("The discovery document is empty.");
    if (!string.Equals(discovery.Issuer?.TrimEnd('/'), issuer.AbsoluteUri.TrimEnd('/'), StringComparison.Ordinal))
    {
        throw new DeviceFlowException($"The server says its issuer is '{discovery.Issuer}', not '{issuer}'. Use the issuer the server is configured with.");
    }

    var device = await RequestDeviceCodeAsync(http, Endpoint(discovery.DeviceAuthorizationEndpoint, "device_authorization_endpoint"), clientId, scope, cancellationToken).ConfigureAwait(false);

    Console.WriteLine($"""

        To sign in, open this address in a browser:

            {device.VerificationUri}

        and enter the code:

            {device.UserCode}

        """);
    if (device.VerificationUriComplete is not null)
    {
        Console.WriteLine($"Or open {device.VerificationUriComplete}, which fills in the code for you.");
    }

    Console.WriteLine($"Waiting for you to approve; the code works for {Math.Ceiling(device.ExpiresIn / 60.0):0} minutes. Press Ctrl+C to stop.");

    var idToken = await PollForIdTokenAsync(http, Endpoint(discovery.TokenEndpoint, "token_endpoint"), clientId, device, cancellationToken).ConfigureAwait(false);
    Console.WriteLine("Approved.");
    return ReadIdToken(idToken, discovery.Issuer!, clientId);
}

// 2. Asks for a device code, which the tool keeps to itself, and a user code, which the person types in the browser.
static async Task<Messages.DeviceAuthorization> RequestDeviceCodeAsync(HttpClient http, Uri endpoint, string clientId, string scope, CancellationToken cancellationToken)
{
    using var answer = await PostFormAsync(http, endpoint, [new("client_id", clientId), new("scope", scope)], cancellationToken).ConfigureAwait(false);
    if (!answer.IsSuccessStatusCode)
    {
        var error = await ReadErrorAsync(answer, cancellationToken).ConfigureAwait(false);
        throw new DeviceFlowException($"The server refused the device authorization request: {Describe(error, answer.StatusCode)}." +
            (error?.Error is "invalid_client" or "unauthorized_client" ? $" Is '{clientId}' registered as a device-flow client?" : string.Empty));
    }

    var device = await answer.Content.ReadFromJsonAsync(MessagesJson.Default.DeviceAuthorization, cancellationToken).ConfigureAwait(false);
    return device is { DeviceCode: not null, UserCode: not null, VerificationUri: not null }
        ? device
        : throw new DeviceFlowException("The device authorization answer lacks the device code, the user code or the verification address.");
}

// 3. Polls the token endpoint until the person approves or refuses, or the code expires; no faster than the interval
//    the server asks for, or 5 seconds when it names none. Returns the id token.
static async Task<string> PollForIdTokenAsync(HttpClient http, Uri endpoint, string clientId, Messages.DeviceAuthorization device, CancellationToken cancellationToken)
{
    var interval = TimeSpan.FromSeconds(device.Interval ?? 5);
    var deadline = DateTimeOffset.UtcNow.AddSeconds(device.ExpiresIn);
    while (DateTimeOffset.UtcNow < deadline)
    {
        await Task.Delay(interval, cancellationToken).ConfigureAwait(false);

        using var answer = await PostFormAsync(http, endpoint,
            [
                new("grant_type", "urn:ietf:params:oauth:grant-type:device_code"),
                new("client_id", clientId),
                new("device_code", device.DeviceCode!),
            ],
            cancellationToken).ConfigureAwait(false);

        if (answer.IsSuccessStatusCode)
        {
            var tokens = await answer.Content.ReadFromJsonAsync(MessagesJson.Default.TokenResponse, cancellationToken).ConfigureAwait(false);
            return tokens?.IdToken ?? throw new DeviceFlowException("The server returned tokens without an id token. Ask for the openid scope.");
        }

        var error = await ReadErrorAsync(answer, cancellationToken).ConfigureAwait(false);
        switch (error?.Error)
        {
            case "authorization_pending":
                // The person has not typed the code yet: keep waiting.
                break;
            case "slow_down":
                // Polled too fast: RFC 8628 says to add 5 seconds to the interval, for this and every later request.
                interval += TimeSpan.FromSeconds(5);
                Console.WriteLine($"The server asked to slow down; polling every {interval.TotalSeconds:0} seconds now.");
                break;
            case "access_denied":
                throw new DeviceFlowException("The sign-in was refused: the address may not sign in, or the person declined.");
            case "expired_token":
                throw new DeviceFlowException("The code expired before it was approved. Run the tool again for a new one.");
            default:
                throw new DeviceFlowException($"The token endpoint refused the request: {Describe(error, answer.StatusCode)}.");
        }
    }

    throw new DeviceFlowException("The code expired before it was approved. Run the tool again for a new one.");
}

// An endpoint from discovery: the device code and the tokens travel to it, so it is held to the same rule as the issuer.
// RFC 8628 requires TLS for both endpoints.
static Uri Endpoint(string? value, string name)
{
    if (!Uri.TryCreate(value, UriKind.Absolute, out var endpoint))
    {
        throw new DeviceFlowException($"The discovery document has no {name}; the server does not offer the device flow.");
    }

    return IsSafeAddress(endpoint)
        ? endpoint
        : throw new DeviceFlowException($"The discovery document names {endpoint} as its {name}, which is neither https nor http on localhost. The tool does not send codes or tokens there.");
}

// https, or plain http only on this machine, such as the hosted sample on http://localhost:5080/.
static bool IsSafeAddress(Uri address) =>
    string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal)
    || (string.Equals(address.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) && address.IsLoopback);

static async Task<HttpResponseMessage> PostFormAsync(HttpClient http, Uri endpoint, KeyValuePair<string, string>[] fields, CancellationToken cancellationToken)
{
    using var content = new FormUrlEncodedContent(fields);
    return await http.PostAsync(endpoint, content, cancellationToken).ConfigureAwait(false);
}

static async Task<Messages.ErrorResponse?> ReadErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
{
    try
    {
        return await response.Content.ReadFromJsonAsync(MessagesJson.Default.ErrorResponse, cancellationToken).ConfigureAwait(false);
    }
    catch (JsonException)
    {
        return null;
    }
}

static string Describe(Messages.ErrorResponse? error, HttpStatusCode status) =>
    error?.Error is null
        ? $"HTTP {(int)status} {status}"
        : error.Error + (string.IsNullOrEmpty(error.ErrorDescription) ? string.Empty : " (" + error.ErrorDescription + ")");

// The claims of the id token. The tool got the token straight from the token endpoint over TLS, so it trusts the server
// for the signature, as OpenID Connect Core 1.0, section 3.1.3.7, allows; it still checks the issuer, the audience and the
// expiry. An app that receives an id token any other way, or passes it on, checks the signature against the server's key
// set, with a JWT library.
static JsonElement ReadIdToken(string idToken, string issuer, string clientId)
{
    var parts = idToken.Split('.');
    if (parts.Length != 3)
    {
        throw new DeviceFlowException("The id token is not a signed JWT.");
    }

    var payload = parts[1].Replace('-', '+').Replace('_', '/');
    payload = payload.PadRight(payload.Length + ((4 - (payload.Length % 4)) % 4), '=');
    using var document = JsonDocument.Parse(Convert.FromBase64String(payload));
    var claims = document.RootElement.Clone();

    if (!claims.TryGetProperty("iss", out var iss) || !string.Equals(iss.GetString(), issuer, StringComparison.Ordinal))
    {
        throw new DeviceFlowException("The id token comes from another issuer.");
    }

    var audience = claims.TryGetProperty("aud", out var aud) ? aud : default;
    var forThisClient = audience.ValueKind switch
    {
        JsonValueKind.String => string.Equals(audience.GetString(), clientId, StringComparison.Ordinal),
        JsonValueKind.Array => audience.EnumerateArray().Any(item => string.Equals(item.GetString(), clientId, StringComparison.Ordinal)),
        _ => false,
    };
    if (!forThisClient)
    {
        throw new DeviceFlowException("The id token is for another client.");
    }

    if (!claims.TryGetProperty("exp", out var exp) || DateTimeOffset.FromUnixTimeSeconds(exp.GetInt64()) < DateTimeOffset.UtcNow)
    {
        throw new DeviceFlowException("The id token has expired.");
    }

    return claims;
}

static void PrintClaims(JsonElement claims)
{
    var email = claims.TryGetProperty("email", out var value) ? value.GetString() : "(none: ask for the email scope)";
    var groups = claims.TryGetProperty("groups", out var list) && list.ValueKind == JsonValueKind.Array
        ? string.Join(", ", list.EnumerateArray().Select(static group => group.GetString()))
        : "(none)";

    var text = new StringBuilder()
        .AppendLine()
        .AppendLine($"Signed in as {email}")
        .AppendLine($"Groups: {groups}")
        .AppendLine()
        .AppendLine("All claims of the id token:");
    foreach (var claim in claims.EnumerateObject())
    {
        text.AppendLine($"  {claim.Name}: {claim.Value.GetRawText()}");
    }

    Console.Write(text.ToString());
}

// Trusts the system's certificate authorities and, when given, one more from a PEM file: the local authority that
// samples/dev-certs.sh makes for the container's TLS certificate. The host name must still match.
static SocketsHttpHandler CreateHandler(string? caFile)
{
    var handler = new SocketsHttpHandler();
    if (string.IsNullOrWhiteSpace(caFile))
    {
        return handler;
    }

    if (!File.Exists(caFile))
    {
        throw new DeviceFlowException($"The CA file '{caFile}' does not exist. Run samples/dev-certs.sh first.");
    }

    var authority = X509CertificateLoader.LoadCertificateFromFile(caFile);
    handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, errors) =>
    {
        if (errors is SslPolicyErrors.None)
        {
            return true;
        }

        if (certificate is not X509Certificate2 server || errors.HasFlag(SslPolicyErrors.RemoteCertificateNameMismatch))
        {
            return false;
        }

        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(authority);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;

        // Only a certificate meant for a TLS server: Build then refuses one whose extended key usage leaves out server
        // authentication, such as a client certificate from the same authority.
        chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1", "Server Authentication"));
        return chain.Build(server);
    };
    return handler;
}
