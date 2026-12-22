---
id: hosting
title: Hosting in an ASP.NET Core app
sidebar_position: 2
description: Host MagicLink.NET in an existing ASP.NET Core app with AddMagicLink, the PostgreSQL store and MapMagicLink, and plug in your own source of who may sign in or your own mail sender.
---

# Hosting in an ASP.NET Core app

An existing ASP.NET Core app hosts MagicLink.NET with a few calls. The app keeps its own authentication and pages:
MagicLink.NET adds an OIDC provider next to them. Its options and interfaces, such as `MagicLinkSmtpOptions`, are in the
namespace `MagicLink`.

<!-- snippet: Hosting_AddMagicLink -->
```cs
builder.Services.AddMagicLink(server => server
        .SetIssuer(new Uri("https://signin.example.com/"))
        .AddSigningCertificate(signing)
        .AddEncryptionCertificate(encryption))
    .AddCore(core => core.UsePostgreSql(store => store.ConnectionString = storeConnectionString));
builder.Services.AddMagicLinkSignInFile(options => options.Path = "people.json");
builder.Services.Configure<MagicLinkSmtpOptions>(smtp =>
{
    smtp.Host = "smtp.example.com";
    smtp.From = "Sign-in <signin@example.com>";
});

var app = builder.Build();
app.MapMagicLink();
```
<!-- endSnippet -->

## AddMagicLink

`services.AddMagicLink(configure)` adds the OpenID Connect server on OpenIddict. It allows the authorization code flow
with PKCE for browser sign-in, the device authorization grant for command-line tools, and refresh tokens for
applications that ask for `offline_access`. It registers the scopes `openid`, `email` and `offline_access`.

The callback gets OpenIddict's server builder and sets what depends on the host. It needs at least:

* **The issuer**, with `SetIssuer`: the address people and applications reach MagicLink.NET on. The link in the sign-in
  email is built on the issuer, never on the request's `Host` header, so a forged header cannot send the link
  elsewhere. MagicLink.NET does not start without it.
* **A signing key**, for example with `AddSigningCertificate`. It signs the tokens.
* **An encryption key**, for example with `AddEncryptionCertificate`. It encrypts the tokens only MagicLink.NET reads,
  such as authorization codes. Access tokens are signed but not encrypted, so applications and their APIs can check
  them as plain signed JWTs against the published keys.

The callback is OpenIddict's own builder, so its other settings work too. For example, a refresh token lasts
OpenIddict's default of 14 days, and `SetRefreshTokenLifetime` changes that.

`AddMagicLink` returns OpenIddict's builder, to which you add the store.

## The store: AddCore and UsePostgreSql

<!-- snippet: Hosting_Store -->
```cs
.AddCore(core => core.UsePostgreSql(store =>
{
    store.ConnectionString = storeConnectionString;
    store.ApplyMigrationsOnStartup = true; // the default
    store.PruneExpiredData = true;         // the default
}));
```
<!-- endSnippet -->

`UsePostgreSql` comes from the `MagicLink.NET.PostgreSql` package. It keeps OpenIddict's applications, authorizations,
scopes and tokens in PostgreSQL, without Entity Framework Core, in the schema `magiclink`. The sign-in requests live
there too, as tokens of their own type.

| Setting | Default | What it does |
| --- | --- | --- |
| `ConnectionString` | none, required | The PostgreSQL database that holds the store. The host fails at startup without it. |
| `ApplyMigrationsOnStartup` | `true` | Applies the store's migrations when the host starts, under a PostgreSQL advisory lock, so several instances can start at once. Switch it off where a DBA applies the scripts, which ship in the package under `sql/`. |
| `PruneExpiredData` | `true` | Runs a job every hour that deletes tokens and authorizations created more than 14 days ago that are no longer valid. With the job store in the store's database, the default, several instances run it once per hour in total. It is read when `UsePostgreSql` runs, so set it in that callback. |

The pruning job runs on ZeroAlloc.Scheduling. When the app has not called `AddScheduling`, `UsePostgreSql` calls it and
keeps the jobs in the store's database. An app that uses ZeroAlloc.Scheduling itself must call `AddScheduling` before
`UsePostgreSql`; the job then runs on the app's job store. With a job store that several instances do not share, such
as the in-memory one, every instance runs the job. The package's
[README](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/src/MagicLink.NET.PostgreSql/README.md) has the
details.

## MapMagicLink

`app.MapMagicLink()` maps the endpoints:

| Path | What it is |
| --- | --- |
| `/connect/authorize` | The authorization endpoint. A person without a session is sent to the sign-in page first. |
| `/connect/token` | The token endpoint. |
| `/connect/userinfo` | User info, answered by OpenIddict. |
| `/connect/device` | Where a command-line tool asks for a device code. |
| `/connect/verify` | The page where a person types the user code a command-line tool shows. |
| `/approvals` | The page where a signed-in person sees their open CIBA approval requests and approves or denies them. |
| `/signin` | The sign-in page, where a person types their email address and then confirms with the link or the code. |

OpenIddict answers discovery and the key set itself. The endpoints allow anonymous access, so an app whose fallback
policy requires a signed-in user still lets people reach the sign-in page. They do their own checks: OpenIddict
validates each request, and the authorization endpoint issues a code only to a person with a MagicLink.NET session.

The authentication middleware must run before these endpoints. A `WebApplication` adds it by itself; an app that
orders its middleware itself calls `UseAuthentication` before `UseRouting` or the endpoints.

## Registering applications

An application, or client, may sign people in only once it is registered with OpenIddict. MagicLink.NET has no API of
its own for this: the app registers its clients through OpenIddict's `IOpenIddictApplicationManager`, which stores them
in the PostgreSQL store. A hosted service that runs at start does it; register it after the store, so the store's
migrations have run first:

<!-- snippet: Hosting_ClientRegistration -->
```cs
using Npgsql;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

public sealed class ClientRegistration(IServiceProvider services, string storeConnectionString) : IHostedService
{
    // The advisory lock's key: any 64-bit number of your own that no other code locks on in this database. This one
    // spells "MYAPPCL1" in ASCII. MagicLink.NET's store takes a lock of its own for its migrations, under another key.
    private const long RegistrationLock = 0x4D59_4150_5043_4C31L;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var client = new OpenIddictApplicationDescriptor
        {
            ClientId = "wiki",
            ClientType = ClientTypes.Public,
            RedirectUris = { new Uri("https://wiki.example.com/signin-oidc") },
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.ResponseTypes.Code,
                Permissions.Scopes.Email,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };

        // Several instances may start together. Two that both find no client would both try to add it, and the second
        // fails: OpenIddict refuses a duplicate client id before it writes. A PostgreSQL advisory lock lets one instance
        // look up and write at a time. The lock belongs to this connection's session, so the connection stays open until
        // the lock is released. Release it explicitly: with connection pooling, closing the connection does not end its
        // session right away.
        await using var connection = new NpgsqlConnection(storeConnectionString);
        await connection.OpenAsync(cancellationToken);
        await ExecuteAsync(connection, "SELECT pg_advisory_lock(@key)", cancellationToken);
        try
        {
            await RegisterAsync(client, cancellationToken);
        }
        finally
        {
            await ExecuteAsync(connection, "SELECT pg_advisory_unlock(@key)", CancellationToken.None);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("key", RegistrationLock);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task RegisterAsync(OpenIddictApplicationDescriptor client, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();

        var existing = await manager.FindByClientIdAsync(client.ClientId!, cancellationToken);
        if (existing is null)
        {
            await manager.CreateAsync(client, cancellationToken);
        }
        else
        {
            await manager.UpdateAsync(existing, client, cancellationToken);
        }
    }
}
```
<!-- endSnippet -->

Register it:

<!-- snippet: Hosting_RegisterClients -->
```cs
builder.Services.AddHostedService(services => new ClientRegistration(services, storeConnectionString));
```
<!-- endSnippet -->

The lock goes around both the lookup and the write. Retrying on a lost race is harder to get right: besides a
`ConcurrencyException` on the update or a unique violation on the insert, the instance that loses gets OpenIddict's
`ValidationException` for a duplicate client id, which looks like any other invalid client. The container image takes
the same kind of lock around its registration, so only one instance registers at a time. The
[hosted sample](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/samples/MagicLink.NET.Samples.Hosted/SampleClientRegistration.cs)
registers two clients this way.

The permissions match what the container image gives a client from its settings:

* **Browser sign-in** with the authorization code flow needs the redirect URIs, the authorization and token endpoints,
  the authorization code grant, the `code` response type, and PKCE as a requirement.
* **The device flow**, for a CLI, needs the token endpoint, `Permissions.Endpoints.DeviceAuthorization` and
  `Permissions.GrantTypes.DeviceCode`.
* **Refresh tokens** need `Permissions.Prefixes.Scope + Scopes.OfflineAccess` and `Permissions.GrantTypes.RefreshToken`.
* **The `email` scope** needs `Permissions.Scopes.Email`. Every client may ask for `openid`.
* **A confidential client**, such as a web app with a server side, sets `ClientType = ClientTypes.Confidential` and a
  `ClientSecret`.

## Registering an API

An API that trusts MagicLink.NET's access tokens checks the audience in `aud`. Register it in code with
`AddMagicLinkApi`, with the audience the API checks and the scopes it owns. Without scopes, the API gets one scope named
after its audience:

<!-- snippet: Hosting_RegisterApi -->
```cs
services.AddMagicLinkApi("https://api.example.com/", "orders.read", "orders.write");
```
<!-- endSnippet -->

A client lists the API scopes it may ask for in its own permissions, next to `openid`; a token issued for such a scope
has the API's audience in `aud`. Registering fails with an `ArgumentException` for a missing audience, a second API with
the same audience (or one that differs only by a trailing slash), or a scope that is not a valid OAuth scope token, is
another API's, or is `openid`, `email` or `offline_access`. The container does the same from its settings; see
[APIs](container-image.md#apis).

### The JWT bearer set-up of the API

The API itself is a standard ASP.NET Core app with the `Microsoft.AspNetCore.Authentication.JwtBearer` package. It needs
no MagicLink.NET package: it reads the signing keys from MagicLink.NET's discovery document.

<!-- snippet: Hosting_JwtBearerApi -->
```cs
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = "https://signin.example.com/";
        options.Audience = "https://api.example.com/";
        options.MapInboundClaims = false;
        options.TokenValidationParameters.ValidTypes = ["at+jwt"];
    });
builder.Services.AddAuthorization();
```
<!-- endSnippet -->

* **`Authority`** is MagicLink.NET's issuer.
* **`Audience`** is the audience the API registered. A token issued for another API is refused.
* **`ValidTypes`** is `at+jwt`, the type MagicLink.NET gives its access tokens (RFC 9068). `Audience` already refuses
  an ID token, whose `aud` is the client's ID. But without `ValidTypes`, any other JWT of the same issuer and keys
  whose `aud` matches would pass, such as an ID token for a client whose ID equals the API's audience. Checking the
  `typ` header is defence in depth, as RFC 9068 recommends: only access tokens are accepted.
* `MapInboundClaims = false` keeps the claim names as they are in the token, such as `sub`.

## The app keeps its own authentication

MagicLink.NET adds two authentication schemes: its session cookie and OpenIddict's. Its session is never the app's
default scheme. ASP.NET Core makes an app's only scheme its default without the app naming it; MagicLink.NET's two
schemes would take that default away, so `AddMagicLink` gives it back. A default the app set itself is left alone.

A person's session at MagicLink.NET lasts 8 hours. After that the person confirms their email address again.

## Data Protection and the key ring

The session cookie and the antiforgery tokens of the sign-in pages are protected with ASP.NET Core Data Protection.
`AddMagicLink` leaves Data Protection to the app, which may have a key ring of its own already. By default ASP.NET Core
keeps the keys on the machine, so a new container or another instance cannot read cookies and forms the last one
protected: sessions end and an open sign-in page fails with 400.

To keep the key ring in the store, shared by every instance on the same database, add `PersistKeysToMagicLinkStore`
from the `MagicLink.NET.PostgreSql` package, in the namespace `Microsoft.AspNetCore.DataProtection`, with a certificate
to encrypt the keys:

<!-- snippet: Hosting_DataProtection -->
```cs
builder.Services.AddDataProtection()
    .SetApplicationName("my-app")
    .PersistKeysToMagicLinkStore()
    .ProtectKeysWithCertificate(keyEncryptionCertificate);
```
<!-- endSnippet -->

It needs `UsePostgreSql`, and keeps the keys in table `magiclink.data_protection_keys`, which the store's migrations
create. Every instance needs the same application name and the same certificate. Without `ProtectKeysWithCertificate`
or another key encryptor, the keys are stored unencrypted and ASP.NET Core logs a warning. With
`ApplyMigrationsOnStartup` off and the table missing, the host does not start. The container image does the same,
encrypted with its encryption certificate; see
[Sessions and the key ring](container-image.md#sessions-and-the-key-ring).

## Extension points

MagicLink.NET needs a source of who may sign in, and sends the sign-in email over SMTP unless you register another
sender.

### The source of who may sign in

Register one of these. There is one source: the one registered last replaces any registered before it.

* `AddMagicLinkSignInFile(options => options.Path = ...)`: a JSON file kept in git.
* `AddMagicLinkSignInDatabase(provider, options => ...)`: a read-only query on an existing PostgreSQL or SQL Server
  database.
* `AddMagicLinkSignInSource<TSource>()`: your own `ISignInSource`, such as one that asks an API or LDAP, created once
  for the whole process.

[Who may sign in](who-may-sign-in.md) covers each one.

### The mail sender

The default senders use SMTP with the settings in `MagicLinkSmtpOptions`. Register your own `ISignInMessageSender` (and
`IApprovalMessageSender` for the approval email of a CIBA request) to
replace it, before or after `AddMagicLink`:

<!-- snippet: Hosting_MailSender -->
```cs
builder.Services.AddSingleton<ISignInMessageSender, MyMailServiceSender>();
builder.Services.AddSingleton<IApprovalMessageSender, MyMailServiceSender>();
```
<!-- endSnippet -->

The SMTP settings are not needed and not checked once both senders are replaced. A host that replaces only the sign-in
sender keeps the SMTP approval sender, so it still needs valid SMTP settings, or it stops at start with a message naming
the approval sender. [The sign-in email](sign-in-email.md) covers both.

### The limits

The sign-in limits and the code's lifetime are in `MagicLinkOptions`:

<!-- snippet: Hosting_Limits -->
```cs
builder.Services.Configure<MagicLinkOptions>(options =>
{
    options.CodeLifetime = TimeSpan.FromMinutes(10);
    options.MaxCodeAttempts = 5;
});
```
<!-- endSnippet -->

[Sign-in security](sign-in-security.md) lists every setting and its default.

## Behind a reverse proxy

The per-client sign-in limit counts the connection's remote address. Behind a reverse proxy, the app must apply the
forwarded headers of the proxies it trusts, with ASP.NET Core's `UseForwardedHeaders`, or every person counts as the
proxy.

## Checking who may sign in

`CheckSignInCommand.TryRunAsync` runs the `check-sign-in` command on a built host. An app can run it when its arguments
start with `check-sign-in`, as the container image does:

<!-- snippet: Hosting_CheckSignIn -->
```cs
var app = builder.Build();

if (await CheckSignInCommand.TryRunAsync(app.Services, args, Console.Out, CancellationToken.None) is { } exitCode)
{
    return exitCode;
}

app.MapMagicLink();
await app.RunAsync();
return 0;
```
<!-- endSnippet -->

It returns `null` for any other arguments. See [Who may sign in](who-may-sign-in.md#checking-an-address) for its
output and exit codes.

## Starting fails loudly

MagicLink.NET checks its settings when the host starts and does not start while one is missing or wrong. It names
each problem: no issuer, no source of who may sign in, a sign-in file that cannot be read, a database query that fails,
SMTP settings without a host or a valid sender address while SMTP is the sender, or a limit that is zero or negative.
With `PersistKeysToMagicLinkStore`, a missing table `magiclink.data_protection_keys` stops the start too.
