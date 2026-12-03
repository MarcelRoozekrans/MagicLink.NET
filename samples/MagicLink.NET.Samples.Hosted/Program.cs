using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Encodings.Web;
using MagicLink;
using MagicLink.Samples.Hosted;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;

// Sample: an ASP.NET Core app that hosts MagicLink.NET in its own process, next to its own pages. The app signs people
// in to its /profile page with OpenID Connect, against the MagicLink.NET it hosts, exactly as it would against any other
// identity provider. samples/README.md says how to run it with the PostgreSQL database and the mail catcher of
// samples/docker-compose.yml.
var builder = WebApplication.CreateBuilder(args);

// Every setting comes from appsettings.json, and an environment variable overrides it: MagicLink__Issuer,
// MagicLink__Store__ConnectionString, MagicLink__SignInFile__Path, MagicLink__Smtp__Host and so on. The names are the
// same as the container image's.
var settings = builder.Configuration.GetSection("MagicLink");
var issuer = new Uri(Required(settings, "Issuer"));
var storeConnectionString = Required(settings, "Store:ConnectionString");

// A relative path is taken from the project folder, where `dotnet run --project` starts the app.
var signInFile = Path.Combine(builder.Environment.ContentRootPath, Required(settings, "SignInFile:Path"));

// The keys that sign the tokens and encrypt the authorization codes. This sample makes two self-signed certificates in
// memory at every start, so it needs no secret in the repository and no files. The price, fine for a sample: after a
// restart, every token from the earlier run stops working, such as access, id and refresh tokens, and an authorization
// code or device code still in flight, so a sign-in or device approval that spans the restart fails. The session
// cookies, this app's own and MagicLink.NET's, are protected by ASP.NET Core Data Protection instead, not by these keys:
// while its key ring persists, by default in the user profile, a cookie from before the restart keeps working, so a
// browser that signed in then, and is still open, still opens /profile. A real deployment loads two long-lived certificates it keeps as secrets,
// such as PKCS#12 files from a mounted secret, with X509CertificateLoader, and rolls them over by adding the next one
// before removing the old one.
var signingCertificate = CreateDevelopmentCertificate("CN=MagicLink.NET sample signing", X509KeyUsageFlags.DigitalSignature);
var encryptionCertificate = CreateDevelopmentCertificate("CN=MagicLink.NET sample encryption", X509KeyUsageFlags.KeyEncipherment);

// AddMagicLink adds the OpenID Connect server on OpenIddict: the authorization code flow with PKCE, the device flow for
// command-line tools, refresh tokens, the sign-in page and the person's session cookie. The callback is OpenIddict's own
// server builder.
builder.Services.AddMagicLink(server =>
    {
        // The address people and applications reach MagicLink.NET on. The link in the sign-in email is built on it, never
        // on the request's Host header. A real deployment uses its public https address, such as https://signin.example.com/.
        server.SetIssuer(issuer)
            .AddSigningCertificate(signingCertificate)
            .AddEncryptionCertificate(encryptionCertificate);

        // OpenIddict refuses plain http. The sample runs on http://localhost so it needs no TLS certificate; a real
        // deployment serves https, with Kestrel or a proxy in front, and leaves this out.
        if (string.Equals(issuer.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal))
        {
            server.UseAspNetCore().DisableTransportSecurityRequirement();
        }
    })
    // The store: OpenIddict's clients, authorizations and tokens, and the sign-in requests, in PostgreSQL, without Entity
    // Framework Core. It applies its migrations at start.
    .AddCore(core => core.UsePostgreSql(store => store.ConnectionString = storeConnectionString));

// Who may sign in, and with which groups: a JSON file kept in git, here samples/people.json. MagicLink.NET reads it
// again when it changes. AddMagicLinkSignInDatabase or your own ISignInSource are the other choices.
builder.Services.AddMagicLinkSignInFile(options => options.Path = signInFile);

// The sign-in email goes out over SMTP. The sample sends it to the mail catcher on localhost:1025, without TLS or a
// login; a real deployment names its mail server here, with Security StartTls or ImplicitTls and a user name and password
// from a secret.
builder.Services.Configure<MagicLinkSmtpOptions>(settings.GetSection("Smtp"));

// Registers the applications that may sign people in: this app's own pages, and a command-line tool that uses the
// device flow. Added after the store, so the store's migrations have run when it starts. The web client's redirect URI
// is this instance's address, so run one address per database: see SampleClientRegistration.
builder.Services.AddHostedService(services => new SampleClientRegistration(
    services, storeConnectionString, new Uri(issuer, "signin-oidc"), services.GetRequiredService<ILogger<SampleClientRegistration>>()));

// From here on it is the app's own sign-in, the same as against any other OpenID Connect provider. Its session is a
// cookie of its own; MagicLink.NET's session cookie and OpenIddict's scheme are never the app's default.
builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
    })
    .AddCookie()
    .AddOpenIdConnect(options =>
    {
        options.Authority = issuer.AbsoluteUri;
        options.RequireHttpsMetadata = string.Equals(issuer.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal);
        options.ClientId = SampleClientRegistration.WebClientId;

        // A public client: the code flow with PKCE, which the handler uses by default, and no client secret.
        options.ResponseType = "code";

        // MagicLink.NET knows openid, email and offline_access. The handler asks for profile by default, which
        // MagicLink.NET would refuse.
        options.Scope.Clear();
        options.Scope.Add("openid");
        options.Scope.Add("email");

        // Keep the claim names of the id token, such as email and groups, instead of the long WS-Federation names.
        options.MapInboundClaims = false;
        options.TokenValidationParameters.NameClaimType = "email";
    });
builder.Services.AddAuthorization();

var app = builder.Build();

// Maps /connect/authorize, /connect/token, /connect/userinfo, /connect/device, /connect/verify and the /signin page.
// OpenIddict answers /.well-known/openid-configuration and the key set itself.
app.MapMagicLink();

app.MapGet("/", () => Results.Content(
    """
    <!doctype html>
    <html lang="en"><head><meta charset="utf-8"><title>MagicLink.NET hosted sample</title></head>
    <body><h1>MagicLink.NET hosted sample</h1><p><a href="/profile">Open your profile</a>, which needs a sign-in.</p></body></html>
    """,
    "text/html"));

// The protected page: without a session the app's OpenID Connect handler sends the browser to MagicLink.NET, which asks
// for the email address, sends the link and the code, and returns with an authorization code.
app.MapGet("/profile", (ClaimsPrincipal user) =>
    {
        var email = HtmlEncoder.Default.Encode(user.FindFirst("email")?.Value ?? "(no email claim)");
        var groups = string.Concat(user.FindAll("groups").Select(static claim => "<li>" + HtmlEncoder.Default.Encode(claim.Value) + "</li>"));
        return Results.Content(
            $"""
            <!doctype html>
            <html lang="en"><head><meta charset="utf-8"><title>Your profile</title></head>
            <body><h1>Signed in</h1><p>Email: <strong id="email">{email}</strong></p>
            <p>Groups:</p><ul id="groups">{(groups.Length > 0 ? groups : "<li>(none)</li>")}</ul></body></html>
            """,
            "text/html");
    })
    .RequireAuthorization();

await app.RunAsync().ConfigureAwait(false);

static string Required(IConfiguration settings, string key)
{
    var value = settings[key];
    return string.IsNullOrWhiteSpace(value)
        ? throw new InvalidOperationException($"Set MagicLink:{key} in appsettings.json, or MagicLink__{key.Replace(":", "__", StringComparison.Ordinal)} in the environment.")
        : value;
}

// A self-signed RSA certificate that lives only in this process. Development only: see the comment where it is used.
static X509Certificate2 CreateDevelopmentCertificate(string subject, X509KeyUsageFlags usage)
{
    using var key = RSA.Create(2048);
    var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, critical: true));
    return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(30));
}
