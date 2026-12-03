---
id: samples
title: Samples
sidebar_position: 8
description: Two runnable samples, an ASP.NET Core app that hosts MagicLink.NET and signs its own pages in, and a command-line tool that signs in with the device flow, with a Docker Compose stack of PostgreSQL, a mail catcher and the container image.
---

# Samples

The repository has two small apps that show MagicLink.NET at work, and a Docker Compose file with what they need. They
run on your own machine: every sign-in email lands in a local mail catcher, and nothing needs a real mail server or
domain.

The [samples README](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/samples/README.md) walks through them
step by step: make the development certificates, bring the stack up, sign in from the command line, and sign in to the
hosted app.

## The hosted app

[MagicLink.NET.Samples.Hosted](https://github.com/MarcelRoozekrans/MagicLink.NET/tree/main/samples/MagicLink.NET.Samples.Hosted)
is an ASP.NET Core app that hosts MagicLink.NET in its own process, as [Hosting in an ASP.NET Core app](hosting.md)
describes. It:

* calls `AddMagicLink` with `AddCore` and `UsePostgreSql`, a sign-in file, and SMTP to the mail catcher;
* registers two clients in code with a hosted service that is safe when several instances start at once: its own pages,
  and a command-line tool with the device flow;
* protects a `/profile` page with its own OpenID Connect handler, pointed at itself, and shows the signed-in email
  address and the `groups` claim.

Its comments say what each call does and what a real deployment changes: real certificates instead of keys made at
every start, an https issuer, and a real mail server.

## The command-line tool

[MagicLink.NET.Samples.DeviceFlow](https://github.com/MarcelRoozekrans/MagicLink.NET/tree/main/samples/MagicLink.NET.Samples.DeviceFlow)
signs a person in with the device authorization grant. It reads the endpoints from discovery, asks for a device code,
prints the verification address and the user code, and polls the token endpoint at the interval the server asks for,
handling `slow_down`, `access_denied` and `expired_token`. Then it prints the claims of the id token, among them the
email address and the groups.

It uses only `HttpClient` and source-generated `System.Text.Json`, without an OpenID Connect client library, so it also
builds as a Native AOT binary. It signs in against the container in the Compose stack, or against the hosted app.

## The Compose stack

[samples/docker-compose.yml](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/samples/docker-compose.yml)
starts PostgreSQL, the Mailpit mail catcher with its web UI, and the published
[container image](container-image.md) with a device-flow client for the command-line tool. A script,
[samples/dev-certs.sh](https://github.com/MarcelRoozekrans/MagicLink.NET/blob/main/samples/dev-certs.sh), makes the
signing, encryption and HTTPS certificates the container needs, with a fresh password, outside git.

Everything in the samples is for development. CI builds both apps with the rest of the solution, so they keep compiling
against the current packages.
