# MagicLink.NET: issue access tokens with an audience for an API

Status: agreed (2026-12-06)

## Goal

An API that trusts MagicLink.NET can check that an access token was issued for it, through the standard `aud` claim, as with any other OIDC provider.

## Context

* Builds on [Run an OIDC provider for applications and CLIs](magiclink-net-run-an-oidc-provider-for-applications-and-clis.md).
* Needed by the ZeroAlloc.Templates API templates, which accept MagicLink.NET's tokens and check their audience.
* Today MagicLink.NET registers the scopes `openid`, `email` and `offline_access`, puts the requested scopes on the identity and sets no resources, so access tokens carry no `aud`. They are signed and not encrypted.
* OpenIddict's own way: a scope names one or more resources, and a token issued for that scope carries them as `aud`. The PostgreSQL store already keeps a scope's resources.
* A client already lists the extra scopes it may ask for (`MagicLink__Clients__0__Scopes__0`).

## Scope

**In**

* Registering an API with two settings: its audience, which identifies the API, and one or more scopes a client asks for to get a token for it. Without scopes, the API gets one scope named after its audience. In code for a hosted MagicLink.NET, and in configuration for the container image.
* An access token issued for a request that includes an API's scope carries that API's audience in `aud`; a refresh keeps it.
* A client may ask only for API scopes it is allowed to, as with other scopes today.

**Out**

* Per-API groups or claims: the `groups` claim stays as it is.
* Token exchange, or several audiences chosen at run time beyond what the requested scopes give.

## Acceptance criteria

1. With an API registered with audience `orders-api` and no scopes, so its scope is `orders-api`, a client allowed that scope that asks for `openid orders-api` gets an access token whose `aud` is `orders-api`.
2. The same holds after a refresh, and for the device flow.
3. A client that is not allowed `orders-api` and asks for it is refused with `invalid_scope`.
4. A request without an API scope gives the same access token as today, without `aud`.
5. An API registered with audience `orders-api` and scopes `orders.read` and `orders.write` gives a token with `aud` `orders-api` for either scope, and the scopes in the token's `scope` claim.
6. The container image registers APIs from configuration, and its start-up check reports an API without an audience, a scope used by two APIs, or a client that lists an unknown API scope.
7. A standard ASP.NET Core JWT bearer API with `Authority` set to MagicLink.NET and `Audience` set to `orders-api` accepts the token from criterion 1 and rejects one issued for another API; tested in MagicLink.NET's own tests.
8. The discovery document lists the registered API scopes in `scopes_supported`.
9. The new settings appear in `docs/hosting.md`, `docs/container-image.md`, and in the configuration schema once the interaction contract work of milestone 3 has it.

## Open questions

* *Are scope and audience one setting or two?* Two, and the scope defaults to the audience. The audience identifies the API and the scopes say what a client may do with it, as in RFC 8707 resource indicators and in OpenIddict's scope-to-resource model. Settled on 2026-12-06.
* *Does this break existing applications?* No: a token without an API scope stays the same, so it ships as a `feat` in a minor release. Settled on 2026-12-06.

## Tasks

None yet.
