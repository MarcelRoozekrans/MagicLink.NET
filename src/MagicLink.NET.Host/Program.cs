using MagicLink;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using MagicLink.Host;
using Npgsql;

// The container image's app (issue #12): MagicLink.NET on its PostgreSQL store, with every setting from configuration,
// such as environment variables like MagicLink__Issuer. It hosts the packages through services.AddMagicLink, as any
// app does, so it behaves the same; the clients, which an app registers in code, come from the settings here.
var builder = WebApplication.CreateSlimBuilder(args);

// Lets Kestrel serve HTTPS with a certificate from configuration, such as ASPNETCORE_Kestrel__Certificates__Default__Path,
// which the slim builder leaves out.
builder.WebHost.UseKestrelHttpsConfiguration();

var section = builder.Configuration.GetSection(HostConfiguration.Section);
var setup = HostSetup.Read(section.Get<HostConfiguration>() ?? new HostConfiguration());
if (setup.IsFailure)
{
    throw new InvalidOperationException(setup.Error);
}

var host = setup.Value;
var settings = host.Configuration;
builder.Services.AddSingleton(host);

builder.Services.AddMagicLink(server => server
        .SetIssuer(host.Issuer)
        .AddSigningCertificate(host.SigningCertificate)
        .AddEncryptionCertificate(host.EncryptionCertificate))
    .AddCore(core => core.UsePostgreSql(store =>
    {
        store.ConnectionString = settings.Store.ConnectionString;
        store.ApplyMigrationsOnStartup = settings.Store.ApplyMigrationsOnStartup;
        store.PruneExpiredData = settings.Store.PruneExpiredData;
    }));

foreach (var api in host.Apis)
{
    builder.Services.AddMagicLinkApi(api.Audience!, [.. api.Scopes]);
}

// The session cookie and the antiforgery tokens of the sign-in pages are protected with Data Protection. Its key ring
// lives in the store, so it outlives the container and every instance on the same database shares it (spec "deliver as
// a NuGet package and a container image", criterion 4), encrypted with the certificate that encrypts tokens.
builder.Services.AddDataProtection()
    .SetApplicationName("MagicLink.NET")
    .PersistKeysToMagicLinkStore()
    .ProtectKeysWithCertificate(host.EncryptionCertificate);

if (host.UsesSignInDatabase)
{
    builder.Services.AddMagicLinkSignInDatabase(NpgsqlFactory.Instance, options =>
    {
        options.ConnectionString = settings.SignInDatabase.ConnectionString;
        options.Query = settings.SignInDatabase.Query;
    });
}
else
{
    builder.Services.AddMagicLinkSignInFile(options => options.Path = settings.SignInFile.Path);
}

builder.Services.Configure<MagicLinkOptions>(section);

// Behind a reverse proxy, the client's IP address, which the per-client sign-in limit counts, comes from the
// X-Forwarded-For header, but only from the proxies the settings trust (spec "confirm sign-in with a link or a code",
// criterion 8). Without any, no forwarded header is read at all, so the connection's address counts: also when
// ASPNETCORE_FORWARDEDHEADERS_ENABLED makes the framework add the middleware with every caller trusted.
if (host.TrustsProxies)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = null;
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var proxy in host.TrustedProxies)
        {
            options.KnownProxies.Add(proxy);
        }

        foreach (var network in host.TrustedProxyNetworks)
        {
            options.KnownIPNetworks.Add(network);
        }
    });
}
else
{
    builder.Services.Configure<ForwardedHeadersOptions>(static options => options.ForwardedHeaders = ForwardedHeaders.None);
}
builder.Services.Configure<MagicLinkSmtpOptions>(section.GetSection("Smtp"));

// Registered after the store, so its migrations have run when the clients are registered.
builder.Services.AddHostedService<ClientRegistration>();

var app = builder.Build();

// docker run magiclink-net check-sign-in ann@example.com answers from the source in the settings and exits, without
// starting the server (issue #9).
if (await CheckSignInCommand.TryRunAsync(app.Services, args, Console.Out, CancellationToken.None).ConfigureAwait(false) is { } exitCode)
{
    return exitCode;
}

if (host.TrustsProxies)
{
    app.UseForwardedHeaders();
}

app.MapMagicLink();
await app.RunAsync().ConfigureAwait(false);
return 0;

/// <summary>The container's host. Public for the tests' <c>WebApplicationFactory</c>.</summary>
public partial class Program;
