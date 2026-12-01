---
id: native-aot
title: Native AOT
sidebar_position: 7
description: What in MagicLink.NET runs as a Native AOT binary, how CI checks it, and why the container image reads the sign-in database from PostgreSQL only.
---

# Native AOT

Native AOT compiles a .NET program ahead of time into a native executable. There is no just-in-time compiler at run
time, and code the compiler cannot see being used is trimmed away. The result starts fast and uses little memory, which
suits a small service that runs next to other products.

Native AOT is a requirement for MagicLink.NET.

## What runs under Native AOT

* **OpenIddict's server stack.** Since OpenIddict 7.0 its assemblies are marked as trimming- and AOT-compatible, and a
  proof showed the server stack runs in an AOT-compiled ASP.NET Core app.
* **The store, `MagicLink.NET.PostgreSql`.** OpenIddict's Entity Framework Core stores do not work under Native AOT,
  so MagicLink.NET has its own small store on PostgreSQL, without Entity Framework Core.
* **The core, `MagicLink.NET`**: the sign-in page, the authorization, token and device endpoints, and the background
  email, sent over SMTP with MailKit.
* **The container image**, which publishes its host as a Native AOT binary. Its settings are bound by the configuration
  binding source generator, which runs under Native AOT.

Your app can publish with Native AOT and host MagicLink.NET, as long as everything else it uses supports it too.

## How it is checked

* Every package under `src/` builds with `IsAotCompatible`, and warnings are errors, so a trim or AOT warning fails the
  build.
* The `aot-proof` job in CI publishes a proof app as a native binary. The app hosts MagicLink.NET through its public
  hosting API on the PostgreSQL store. The job starts it on PostgreSQL and runs flow tests against it: they sign a person
  in through the sign-in page with the code from the email, cover the authorization code flow with PKCE, refresh
  tokens, the groups in the access token and an API that checks the token, and sign a CLI in with a user code.
* The `container-image` job builds the image natively on linux-x64 and linux-arm64 and runs the host's flow tests
  against both.

An OpenIddict or .NET SDK upgrade that breaks Native AOT turns CI red.

## SQL Server in the container

The database source of [who may sign in](who-may-sign-in.md#a-database-query) works with PostgreSQL and SQL Server.
The container image reads PostgreSQL only, because Microsoft.Data.SqlClient gives trim warnings under Native AOT. An
app that hosts MagicLink.NET without Native AOT can still use SQL Server, by passing `SqlClientFactory.Instance` to
`AddMagicLinkSignInDatabase`.

## Further reading

* [ADR-016: Aim for Native AOT, with an own store on PostgreSQL](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/docs/adr/0016-aim-for-native-aot-with-an-own-store-on-postgresql.md)
* [Spec: Prove OpenIddict runs under Native AOT](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/docs/specs/magiclink-net-prove-openiddict-runs-under-native-aot.md)
* [Spec: Deliver as a NuGet package and a container image](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/docs/specs/magiclink-net-deliver-as-a-nuget-package-and-a-container-image.md)
