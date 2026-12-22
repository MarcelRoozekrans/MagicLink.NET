---
id: container-image
title: Running the container image
sidebar_position: 3
description: Pull or build the MagicLink.NET container image, configure it with MagicLink__ environment variables, check who may sign in, serve HTTPS, and register the applications that may sign people in.
---

# Running the container image

The container image runs MagicLink.NET on its own. It is a thin host around the same packages an app uses, published
as a Native AOT binary on a chiseled base image, without a shell or package manager.

## Get it

Releases publish the image to GitHub Container Registry, from 0.2.2 on. For an older version, build it yourself as
described below.

```bash
docker pull ghcr.io/marcelroozekrans/magiclink.net:latest
```

| Tag | What it is |
| --- | --- |
| `X.Y.Z` | That release, such as `0.3.0`. Pin this in production. |
| `latest` | The newest release without a prerelease suffix. |

Each tag is one multi-platform image for linux/amd64 and linux/arm64, so Docker picks the one for the machine. Before
1.0 there is no `X.Y` tag. The tags `X.Y.Z-amd64` and `X.Y.Z-arm64` are the single-architecture images the release
builds; use `X.Y.Z` instead.

Run it with its settings in an env file; see [Settings](#settings), and
[Checking who may sign in](#checking-who-may-sign-in) for an example env file. That example is enough for
`check-sign-in`. The server also needs the two required SMTP settings, `MagicLink__Smtp__Host` and
`MagicLink__Smtp__From`, and does not start without them:

```bash
docker run -d --name magiclink -p 8080:8080 --env-file magiclink.env \
  -v "$PWD/certs:/certs:ro" \
  -v "$PWD/people.json:/config/people.json:ro" \
  ghcr.io/marcelroozekrans/magiclink.net:X.Y.Z
```

The commands below call the image `magiclink-net`, the name of a local build. With the published image, use
`ghcr.io/marcelroozekrans/magiclink.net:X.Y.Z` instead.

## Build it

To build the image yourself, run this from the repository root:

```bash
docker build -t magiclink-net .
```

It builds for the machine it runs on, linux/amd64 or linux/arm64. Native AOT does not cross-compile between the two, so
build an arm64 image on an arm64 machine.

## Settings

Every setting comes from an environment variable, or from an `appsettings.json` mounted in `/app`. The container listens
on port 8080 and runs as a user without root rights, so mounted files must be readable for that user.

The variables use .NET's configuration names: `__` separates the levels, and a list is numbered from 0.

| Variable | What it sets |
| --- | --- |
| `MagicLink__Issuer` | The https address people and applications reach MagicLink.NET on, such as `https://signin.example.com/`, without a query. The links in the sign-in email start with it. Required. |
| `MagicLink__Store__ConnectionString` | The PostgreSQL database that holds MagicLink.NET's own data. Required. |
| `MagicLink__Store__ApplyMigrationsOnStartup` | Whether the store applies its migrations at start. `true` by default. |
| `MagicLink__Store__PruneExpiredData` | Whether an hourly job deletes expired tokens and authorizations. `true` by default. |
| `MagicLink__SigningCertificate__Path`, `MagicLink__SigningCertificate__Password` | A PKCS#12 file, `.pfx`, with the certificate and private key that sign tokens, and its password. Required. |
| `MagicLink__EncryptionCertificate__Path`, `MagicLink__EncryptionCertificate__Password` | The same for the certificate that encrypts the tokens only MagicLink.NET reads, such as authorization codes, and the Data Protection keys in the store. Required. See [Sessions and the key ring](#sessions-and-the-key-ring). |
| `MagicLink__SignInFile__Path` | The file of who may sign in and with which groups, kept in git. |
| `MagicLink__SignInDatabase__ConnectionString`, `MagicLink__SignInDatabase__Query` | Instead of the file: a query on an existing PostgreSQL database. Set the file or the database, not both. |
| `MagicLink__Smtp__Host`, `__Port`, `__Security`, `__UserName`, `__Password`, `__From`, `__Subject` | The SMTP server that sends the sign-in email. `Host` and `From` are required. See [The sign-in email](sign-in-email.md) for the defaults. |
| `MagicLink__CodeLifetime` | How long a code works, from when the sign-in page answers. `00:10:00` by default; it must be longer than `MagicLink__MinimumAnswerTime`. |
| `MagicLink__MaxCodeAttempts` | How often a code may be tried. `5` by default. |
| `MagicLink__MaxEmailsPerAddress`, `MagicLink__EmailLimitWindow` | How many emails one address gets, `5` by default, within a sliding window of `00:15:00` by default. Sign-in emails and CIBA approval emails count together. |
| `MagicLink__MaxSignInsPerClient`, `MagicLink__ClientLimitWindow` | On the sign-in page, how many sign-ins one client IP address starts, for any addresses, and at the CIBA backchannel endpoint, how many requests one client id makes: `20` by default, within a sliding window of `00:15:00` by default. An IPv6 address counts by its /64 network. |
| `MagicLink__MinimumAnswerTime` | The least time the sign-in page takes to answer a typed address, known or not, so the time does not tell which addresses exist. `00:00:00.500` by default; `00:00:00` turns it off, and it can be at most `00:00:10` and must be shorter than `MagicLink__CodeLifetime`. See [the same time to answer](sign-in-security.md#the-same-time-to-answer). |
| `MagicLink__ForwardedHeaders__KnownProxies__0` | A reverse proxy whose `X-Forwarded-For` and `X-Forwarded-Proto` headers are trusted, as an IP address such as `10.0.0.5`. |
| `MagicLink__ForwardedHeaders__KnownNetworks__0` | The same for a network of proxies, in CIDR notation such as `10.0.0.0/8`. |
| `MagicLink__Clients__0__ClientId` | An application that may sign people in. See [Clients](#clients). |
| `MagicLink__Clients__0__RedirectUris__0` | Where MagicLink.NET sends the person back to with the authorization code. |
| `MagicLink__Clients__0__DeviceFlow` | `true` for a CLI that signs in with the device flow. |
| `MagicLink__Clients__0__Ciba` | `true` for a client that asks a person to approve an action with CIBA. It needs `MagicLink__Clients__0__ClientSecret`: CIBA is for confidential clients. |
| `MagicLink__Clients__0__ClientSecret` | The secret of a web app with a server side. |
| `MagicLink__Clients__0__Scopes__0` | A scope the client may ask for besides `openid`. |
| `MagicLink__Clients__0__DisplayName` | The name of the application, for people. |
| `MagicLink__Apis__0__Audience`, `MagicLink__Apis__0__Scopes__0` | An API with the audience its tokens carry, and its scopes. See [APIs](#apis). |

The image sets `PGGSSENCMODE=disable`, because it has no Kerberos libraries for PostgreSQL's GSS encryption. To
override it, set the `PGGSSENCMODE` environment variable, or `GSS Encryption Mode` in a connection string, which wins
over the variable.

In the container the database source reads PostgreSQL only. SQL Server works when an app hosts MagicLink.NET; see
[Native AOT](native-aot.md#sql-server-in-the-container).

The container does not start while a setting is missing or wrong. It checks the issuer, the store's connection string,
the two certificates, the choice of source, the clients, the APIs and the trusted proxies first, and lists every problem among
those at once, each named as the environment variable that sets it. After these checks pass, the server checks the
rest when it starts: the SMTP settings, whether the sign-in file can be read or the database query works, and the
limits.

## Checking who may sign in

With the same settings, the `check-sign-in` command shows whether an address may sign in and with which groups,
without starting the server and without sending an email. Mount the files the settings name, read-only, at the paths
they name. With an env file such as this one:

```bash
MagicLink__Issuer=https://signin.example.com/
MagicLink__Store__ConnectionString=Host=db.example.com;Database=magiclink;Username=magiclink;Password=change-me
MagicLink__SigningCertificate__Path=/certs/signing.pfx
MagicLink__SigningCertificate__Password=change-me
MagicLink__EncryptionCertificate__Path=/certs/encryption.pfx
MagicLink__EncryptionCertificate__Password=change-me
MagicLink__SignInFile__Path=/config/people.json
```

run it as:

```bash
docker run --rm --env-file magiclink.env \
  -v "$PWD/certs:/certs:ro" \
  -v "$PWD/people.json:/config/people.json:ro" \
  magiclink-net check-sign-in ann@example.com
```

Each file the env file names must exist inside the container: the command checks the settings as the server does
and loads both certificates before it runs. With the database source, leave out the mount of the sign-in file. The
command does not connect to the store's database and does not check the SMTP settings, but it does need the issuer,
the store's connection string and the certificates, and any clients or APIs listed must be valid, because they are checked
first. When one of those
is wrong, the container stops with the list of problems before the command runs.

The command then runs the start check of the source in use, so it refuses what MagicLink.NET would refuse to start
with. Its exit code says the answer:

| Exit code | Meaning |
| --- | --- |
| `0` | The address may sign in. The output lists its groups. |
| `1` | The address may not sign in. |
| `2` | That cannot be told: the source cannot answer, or the arguments are not one email address. |

## HTTPS and forwarded headers

OpenID Connect needs HTTPS. There are two ways to provide it.

**Let Kestrel serve it.** Set `ASPNETCORE_URLS=https://+:8443`, with the certificate in
`ASPNETCORE_Kestrel__Certificates__Default__Path` and `ASPNETCORE_Kestrel__Certificates__Default__Password`.

**Put a proxy in front that ends TLS**, and name it in `MagicLink__ForwardedHeaders__KnownProxies__0` or
`MagicLink__ForwardedHeaders__KnownNetworks__0`. MagicLink.NET then reads the client's address and scheme from that
proxy's `X-Forwarded-For` and `X-Forwarded-Proto` headers only. Behind a proxy, set them, or every person counts as the
proxy against the per-client sign-in limit.

Without those settings no forwarded header is read, also not with `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`. That
switch would trust the headers from any caller and let a client pick the address the per-client limit counts.

## Sessions and the key ring

The session cookie and the antiforgery tokens of the sign-in pages are protected with ASP.NET Core Data Protection. The
container keeps its key ring in the store, in table `magiclink.data_protection_keys`, with each key encrypted with the
encryption certificate. So a person stays signed in and an open sign-in page still works when the container is
recreated, and every instance on the same database shares the keys, so instances behind a load balancer need no sticky
sessions. Every instance must use the same encryption certificate.

**Replacing the encryption certificate ends every session.** The keys in the store were encrypted with the old
certificate, which the container no longer has, so it cannot read them: people sign in again, and a sign-in page that
was open before the change has to be opened again. The container makes a new key with the new certificate. It still
reads the old rows each time it loads the key ring and logs a `fail` entry from `XmlKeyManager` for each, with "Unable to
retrieve the decryption key". Once every instance runs with the new certificate, delete the old rows to stop those
entries:

```sql
-- Only the keys made after the change stay; check the time first.
DELETE FROM magiclink.data_protection_keys WHERE created_at < '2026-12-03T12:00:00Z';
```

**With migrations off**, `MagicLink__Store__ApplyMigrationsOnStartup=false`, apply
`002_create_data_protection_keys.sql` from the `MagicLink.NET.PostgreSql` package's `sql/` folder before you start this
version. Without the table the container does not start, and says so, naming that setting.

## Clients

An app that hosts MagicLink.NET registers its applications in code, through OpenIddict. The container has no code of
its own, so it reads them from its settings:

```bash
MagicLink__Clients__0__ClientId=wiki
MagicLink__Clients__0__DisplayName=Team wiki
MagicLink__Clients__0__ClientSecret=change-me
MagicLink__Clients__0__RedirectUris__0=https://wiki.example.com/signin-oidc
MagicLink__Clients__0__Scopes__0=email
MagicLink__Clients__0__Scopes__1=offline_access

MagicLink__Clients__1__ClientId=cli
MagicLink__Clients__1__DeviceFlow=true
MagicLink__Clients__1__Scopes__0=email

MagicLink__Clients__2__ClientId=agent
MagicLink__Clients__2__ClientSecret=change-me-too
MagicLink__Clients__2__Ciba=true
```

* **Redirect URIs** give the client the authorization code flow with PKCE. Each must be an https address, or http on
  localhost or a loopback address, as a CLI uses for its callback. It must not have a fragment, or an `iss` parameter,
  which MagicLink.NET adds itself.
* **`DeviceFlow`** set to `true` lets the client sign in with the device flow: the person types a user code in a
  browser.
* **`Ciba`** set to `true` lets the client ask a person to approve an action with CIBA: the person decides from
  an email, or on the `/approvals` page after signing in. It needs a `ClientSecret`, since CIBA is for confidential
  clients; without one the start stops and names the setting.
* A client needs redirect URIs, the device flow, CIBA, or a combination.
* **`ClientSecret`** makes the client confidential, such as a web app with a server side. Without it the client is
  public, such as a CLI, and proves itself with PKCE.
* **Scopes**: `email`, and `offline_access` for refresh tokens. Every client may ask for `openid`. A scope that an API
  owns, see [APIs](#apis), is allowed too. Any other scope is refused at start.
* Each `ClientId` must be unique.

The clients in the settings are the full list. Each start adds new ones, updates changed ones, and removes clients that
are no longer listed, together with their authorizations and tokens. Instances that start together take turns, under
a PostgreSQL advisory lock.

An older version that does not know `Ciba` reads the same settings without it. Before you go back to such a version:

* Let open approval requests finish or expire, and stop the clients from starting new ones. The older version takes
  the CIBA permission away from a client that has other flows, so that client's approval requests fail at the token
  endpoint, even those a person already approved.
* Give every client that has only `Ciba` a redirect URI or the device flow, or remove it from the list. The older
  version refuses a client with neither and does not start at all, for any client. A client you remove is removed from
  the store at its start, together with its authorizations and tokens.

## APIs

An API that trusts MagicLink.NET's access tokens checks the audience in `aud` and the token type `at+jwt` in the `typ`
header. The [JWT bearer set-up](hosting.md#the-jwt-bearer-set-up-of-the-api) shows both checks. The container registers APIs from its
settings, as an app does in code with `AddMagicLinkApi`:

```bash
MagicLink__Apis__0__Audience=https://api.example.com/
MagicLink__Apis__0__Scopes__0=orders.read
MagicLink__Apis__0__Scopes__1=orders.write

MagicLink__Clients__0__Scopes__2=orders.read
```

* **`Audience`** is required: the value the API checks in `aud`.
* **Scopes** are optional. Without any, the API gets one scope named after its audience. A client lists the API scopes it
  may ask for in its own `Scopes`, next to `email` and `offline_access`; a token for such a scope has the API's audience.
* The container does not start when: an API has no audience; two APIs have the same audience, or audiences that differ
  only by a trailing slash; an audience equals a client's ID, or differs from it only by a trailing slash; a scope is
  not a valid OAuth scope token (RFC 6749, section 3.3), including the default one taken from an audience; two APIs use
  the same scope; an API scope is `openid`, `email` or `offline_access`; or a client lists a scope that is neither `openid`, `email` or `offline_access` nor owned by an API.
