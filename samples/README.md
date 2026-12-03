# Samples

Two small apps show MagicLink.NET at work, next to a Docker Compose file with what they need. The
[guide](https://marcelroozekrans.github.io/MagicLink.NET/samples) has an overview.

| Sample | What it shows |
| --- | --- |
| [Hosted](MagicLink.NET.Samples.Hosted) | An ASP.NET Core app that hosts MagicLink.NET in its own process, on the PostgreSQL store, registers its clients in code, and signs people in to its own `/profile` page with OpenID Connect against itself. The page shows the email address and the groups. |
| [Device flow](MagicLink.NET.Samples.DeviceFlow) | A command-line tool that signs a person in with the device flow: it prints an address and a code, waits until the person approved in a browser, and prints the claims of the id token. Only `HttpClient` and source-generated `System.Text.Json`, so it also builds as a Native AOT binary. |
| [docker-compose.yml](docker-compose.yml) | PostgreSQL, the [Mailpit](https://mailpit.axllent.org/) mail catcher with its web UI, and MagicLink.NET's published container image with a device-flow client for the command-line tool. |

Both apps let `ann@example.com`, in the groups `admins` and `developers`, and `bob@example.com`, without groups, sign
in; see [people.json](people.json). No email leaves your machine: Mailpit catches every one.

Everything here is for development. The [Hosting](https://marcelroozekrans.github.io/MagicLink.NET/hosting) and
[Running the container image](https://marcelroozekrans.github.io/MagicLink.NET/container-image) guides say what a real
deployment needs.

`MagicLink.NET.AotProof` in this folder is not a sample: it is the app CI publishes with Native AOT to prove that
MagicLink.NET runs as a native binary. `MagicLink.NET.Samples.DocsSnippets` is not one either: it holds the code
examples of the guides, which `dotnet mdsnippets` writes into the pages.

## What you need

* Docker with Compose.
* The .NET 10 SDK, for the two apps.
* `openssl` and `bash`, for the development certificates.
* Ports 5432, 1025, 8025 and 8443 free on 127.0.0.1, and 5080 for the hosted sample.

Run the commands below from the repository root.

## 1. Make the development certificates

```bash
samples/dev-certs.sh
```

The container needs a certificate to sign tokens, one to encrypt them, and one for HTTPS. The script writes them to
`samples/certs/`, which git ignores, with a fresh random password in `samples/certs/certs.env`. It also writes
`samples/certs/ca.crt`, the local certificate authority that signed the HTTPS certificate for `localhost`. Nothing of
it is in the repository. Run it again with `--force` for new ones.

## 2. Bring the stack up

```bash
docker compose -f samples/docker-compose.yml up -d
```

This starts PostgreSQL, Mailpit and MagicLink.NET from `ghcr.io/marcelroozekrans/magiclink.net:0.2.2`. MagicLink.NET
listens on `https://localhost:8443/`; `https://localhost:8443/.well-known/openid-configuration` lists its endpoints.
Open the Mailpit UI at [http://localhost:8025](http://localhost:8025): every sign-in email lands there.

To try a build of your own working copy instead of the published image:

```bash
docker build -t magiclink-net .
MAGICLINK_IMAGE=magiclink-net docker compose -f samples/docker-compose.yml up -d
```

## 3. Sign in from the command line

```bash
dotnet run --project samples/MagicLink.NET.Samples.DeviceFlow -- \
  --issuer https://localhost:8443/ --client-id magiclink-cli --ca-file samples/certs/ca.crt
```

`--ca-file` makes the tool trust the local certificate authority from step 1, for this run only. The tool prints an
address and a code:

```text
To sign in, open this address in a browser:

    https://localhost:8443/connect/verify

and enter the code:

    4476-4175-7481
```

1. Open the address in a browser. It warns about the certificate, because it does not know the local certificate
   authority; accept it for `localhost`, or import `samples/certs/ca.crt` in the browser.
2. Type `ann@example.com` and send.
3. In Mailpit, open the email "Your sign-in link and code". Open its link in the same browser and press the button, or
   type its code on the page that is still open.
4. Type the code the tool printed and confirm.

The tool sees the approval at its next poll and prints who signed in:

```text
Approved.

Signed in as ann@example.com
Groups: admins, developers

All claims of the id token:
  iss: "https://localhost:8443/"
  aud: "magiclink-cli"
  sub: "ann@example.com"
  email: "ann@example.com"
  email_verified: true
  groups: ["admins","developers"]
  ...
```

The issuer and the client id can also come from `MAGICLINK_ISSUER` and `MAGICLINK_CLIENT_ID`, and the certificate
authority from `MAGICLINK_CA_FILE`. To build the tool as a native binary:
`dotnet publish samples/MagicLink.NET.Samples.DeviceFlow -c Release -r linux-x64`.

## 4. Run the hosted sample

The hosted sample uses the PostgreSQL and Mailpit of the stack, but not the container: it runs MagicLink.NET itself.

```bash
dotnet run --project samples/MagicLink.NET.Samples.Hosted
```

1. Open [http://localhost:5080/profile](http://localhost:5080/profile). The app sends you to its own MagicLink.NET
   sign-in page.
2. Type `ann@example.com`, then use the link or the code from the email in Mailpit.
3. You land on the profile page, which shows `ann@example.com` and the groups `admins` and `developers`.

It runs on plain `http://localhost`, so it needs no certificate. The browser must accept Secure cookies from
`http://localhost`, as Chromium does; a real deployment serves https. Its settings are in its
[appsettings.json](MagicLink.NET.Samples.Hosted/appsettings.json), each overridable by an environment variable with the
container's names, such as `MagicLink__Store__ConnectionString` or `MagicLink__Smtp__Host`.

Its signing and encryption keys are made anew at every start. After a restart, the tokens of the earlier run no longer
work, and a sign-in or device approval that was under way fails and has to start again. The session cookies are
protected by ASP.NET Core Data Protection, whose keys persist in your user profile by default, so a browser that signed
in before the restart, and is still open, still opens `/profile`.

Run one address per database. The web client's redirect URI is the address of the instance that started last, so a
second instance on another port with the same database takes the client over, and the first can no longer sign anyone
in. Several instances behind one address share a database fine.

The hosted sample registers a device-flow client too, so the command-line tool also signs in against it:

```bash
dotnet run --project samples/MagicLink.NET.Samples.DeviceFlow -- \
  --issuer http://localhost:5080/ --client-id hosted-sample-cli
```

## Clean up

```bash
docker compose -f samples/docker-compose.yml down --volumes
rm -rf samples/certs
```
