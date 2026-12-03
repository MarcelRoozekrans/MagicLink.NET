---
id: getting-started
title: Getting started
slug: /
sidebar_position: 1
description: What MagicLink.NET is, how a sign-in works, and how to host it in an ASP.NET Core app or run it from the container image.
---

# Getting started

MagicLink.NET is a small identity provider for .NET. It signs people in with a link or a short code sent by email, and
speaks OpenID Connect (OIDC) to everything else. It is meant for organizations without an identity provider of their
own: applications keep speaking plain OIDC, and MagicLink.NET handles the email sign-in behind it.

## How it works

An application sends the person to MagicLink.NET, as it would to any OIDC provider. The person types their email
address, and MagicLink.NET sends an email with a link and a short code. Opening the link never signs anyone in: the
person presses the button on the page the link opens, in the browser that started the sign-in, or types the code there.
MagicLink.NET then sends the person back to the application with an authorization code, and the application exchanges
it for tokens. A command-line tool signs in with the device flow instead: it shows a user code that the person types in
a browser.

Who may sign in, and with which groups, comes from a source you choose: a file kept in git, a read-only query on an
existing PostgreSQL or SQL Server database, or your own code. The groups go into the `groups` claim of the tokens.
MagicLink.NET is built on [OpenIddict](https://github.com/openiddict/openiddict-core) and keeps OpenIddict's data in its
own store on PostgreSQL.

## Two ways to run it

* **Inside an ASP.NET Core app**, through the NuGet packages. See [Hosting in an ASP.NET Core app](hosting.md).
* **On its own**, from the container image: a thin host around the same packages, published as a Native AOT binary. See
  [Running the container image](container-image.md).

Both ways use the same calls, so they behave the same.

## Install the packages

MagicLink.NET targets .NET 10. Add the core and the PostgreSQL store:

```bash
dotnet add package MagicLink.NET
dotnet add package MagicLink.NET.PostgreSql
```

`MagicLink.NET` holds the OIDC server, the sign-in page and the email. `MagicLink.NET.PostgreSql` holds OpenIddict's
data: applications, authorizations, tokens and scopes.

## A minimal host

<!-- snippet: GettingStarted_MinimalHost -->
```cs
using MagicLink;

var builder = WebApplication.CreateBuilder(args);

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
app.Run();
```
<!-- endSnippet -->

Here `signing` and `encryption` are `X509Certificate2` certificates with their private keys, and
`storeConnectionString` points at the PostgreSQL database for the store. The file `people.json` lists who may sign in:

```json
{
  "people": [
    { "email": "ann@example.com", "groups": ["admins", "developers"] },
    { "email": "bob@example.com" }
  ]
}
```

## Run it

Start the app. By default the store applies its own migrations when the host starts, so an empty PostgreSQL database
is enough. MagicLink.NET does not start while a required setting is missing or wrong, and says which: no issuer, no
source of who may sign in, a sign-in file it cannot read, or SMTP settings without a host or sender address.

The minimal host above registers no application yet, so no application can sign anyone in. MagicLink.NET has no
API of its own for that: an app registers its applications with OpenIddict's application manager, as shown in
[Registering applications](hosting.md#registering-applications). The container image reads them from its settings; see
[Clients](container-image.md#clients).

## Where to read on

* [Who may sign in](who-may-sign-in.md): the file, the database query, your own source, and the `groups` claim.
* [The sign-in email](sign-in-email.md): SMTP settings, your own sender, and retries.
* [Sign-in security](sign-in-security.md): why opening the link signs nobody in, and the limits that protect mailboxes.
* [Native AOT](native-aot.md): what runs as a native binary.
* [Samples](samples.md): a hosted app and a device-flow CLI to run on your own machine.

What MagicLink.NET should do, and why, is written down in the
[specifications](https://github.com/MarcelRoozekrans/MagicLink.NET/tree/main/docs/specs) and the
[architecture decisions](https://github.com/MarcelRoozekrans/MagicLink.NET/tree/main/docs/adr) in the repository.
