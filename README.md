# MagicLink.NET

![MagicLink](https://raw.githubusercontent.com/MarcelRoozekrans/MagicLink.NET/main/assets/brand/icon-192.png)

[![CI](https://github.com/MarcelRoozekrans/MagicLink.NET/actions/workflows/ci.yml/badge.svg)](https://github.com/MarcelRoozekrans/MagicLink.NET/actions/workflows/ci.yml)
[![codecov](https://codecov.io/gh/MarcelRoozekrans/MagicLink.NET/graph/badge.svg)](https://codecov.io/gh/MarcelRoozekrans/MagicLink.NET)
[![MagicLink.NET](https://img.shields.io/nuget/v/MagicLink.NET?label=MagicLink.NET)](https://www.nuget.org/packages/MagicLink.NET)
[![MagicLink.NET.PostgreSql](https://img.shields.io/nuget/v/MagicLink.NET.PostgreSql?label=MagicLink.NET.PostgreSql)](https://www.nuget.org/packages/MagicLink.NET.PostgreSql)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/LICENSE)

A small identity provider for .NET that signs people in with a link or a short code sent by email, and speaks OpenID Connect (OIDC) to everything else. It is meant for organizations without an identity provider of their own: applications keep speaking plain OIDC, and MagicLink.NET handles the email sign-in behind it.

**Status:** before 1.0, so the public API can still change between minor versions. `MagicLink.NET` and `MagicLink.NET.PostgreSql` are on NuGet. The container image is on GitHub Container Registry as `ghcr.io/marcelroozekrans/magiclink.net`, from 0.2.2 on, for linux/amd64 and linux/arm64. The documentation is at <https://marcelroozekrans.github.io/MagicLink.NET/>.

## What it does

* Acts as an OIDC provider on [OpenIddict](https://github.com/openiddict/openiddict-core), for browser applications and for command-line tools through the device flow.
* Sends a sign-in email with a link and a short code. Opening the link never signs anyone in; only pressing the button on the page, or typing the code, does. This keeps link-scanning mail filters from using up the link.
* Decides who may sign in, and with which groups, from an existing database (read-only) or a file in git, and puts the groups in the token.
* Runs on its own as a container, or inside an existing ASP.NET Core app as a NuGet package, and as a Native AOT binary.

## Hosting it in an ASP.NET Core app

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

`MagicLink.NET.PostgreSql` holds OpenIddict's data. Registering the applications that may sign people in, replacing the source of who may sign in or the SMTP sender, and the container image's settings are in the guides.

## Documentation

* [Getting started](https://marcelroozekrans.github.io/MagicLink.NET/)
* [Hosting it in an ASP.NET Core app](https://marcelroozekrans.github.io/MagicLink.NET/hosting)
* [Running the container image](https://marcelroozekrans.github.io/MagicLink.NET/container-image)
* [Who may sign in](https://marcelroozekrans.github.io/MagicLink.NET/who-may-sign-in)
* [The sign-in email](https://marcelroozekrans.github.io/MagicLink.NET/sign-in-email)
* [Sign-in security](https://marcelroozekrans.github.io/MagicLink.NET/sign-in-security)
* [Native AOT](https://marcelroozekrans.github.io/MagicLink.NET/native-aot)
* [Samples](https://marcelroozekrans.github.io/MagicLink.NET/samples): a hosted app, a device-flow CLI and a Docker Compose stack, in [samples/](https://github.com/MarcelRoozekrans/MagicLink.NET/tree/main/samples)

What MagicLink.NET does, and why, is also in the agreed [specifications](https://github.com/MarcelRoozekrans/MagicLink.NET/tree/main/docs/specs) and [architecture decisions](https://github.com/MarcelRoozekrans/MagicLink.NET/tree/main/docs/adr).

## Building

```bash
dotnet build
dotnet test
```

The SDK version is pinned in `global.json`. Tests that need PostgreSQL or SQL Server read their connection strings from `MAGICLINK_TEST_POSTGRES` and `MAGICLINK_TEST_SQLSERVER`; CI provides both databases.

## License

[MIT](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/LICENSE)
