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

* Registering an API with two settings: its audience, which identifies the API, and one or more scopes a client asks for to get a token for it. Without scopes, the API gets one scope named after its audience. Each API has its own audience, and two audiences that differ only by a trailing slash count as the same, because ASP.NET Core's JWT bearer check ignores that slash by default. An audience may not equal a client's ID, also not when the two differ only by a trailing slash; this is checked when APIs are registered, so it catches mistakes in the settings but cannot see a client registered later through OpenIddict or ID tokens of a removed client. Every API scope must be a valid OAuth scope token (RFC 6749, section 3.3: no spaces, quotes or backslashes), so an audience that is not one needs explicit scopes. An API scope, including one named after its audience, may not be one of the built-in scopes `openid`, `email` and `offline_access`, so allowing an API never allows a built-in scope. In code for a hosted MagicLink.NET, and in configuration for the container image, with the same checks.
* An access token carries in `aud` the audiences of the API scopes it is issued for. A refresh and a device-code redemption keep the grant's audiences, the ones set at sign-in or device approval, also through a refresh narrowed with a `scope` parameter: without a `scope` parameter a refresh keeps every scope and so the audience, and a `scope` parameter that leaves out the API scope gives a token without that audience. The grant records the API each of its scopes was authorized for. An API scope whose API changed since the grant, also to another API of the same grant, or that an API took over after the grant, is left out of the new token with its audience, and the token response's `scope` leaves it out; when no scope is left, the request is refused with `invalid_grant`.
* A client may ask only for API scopes it is allowed to, as with other scopes today.
* An API accepts only access tokens. An ID token carries its client's ID in `aud` and is signed with the same key, and ASP.NET Core's JWT bearer check accepts any token type by default, so an API whose audience matches a client's ID would otherwise accept that client's ID tokens without the API scope. Access tokens carry the `typ` header `at+jwt` (RFC 9068, OpenIddict's default) and ID tokens do not, so an API sets `TokenValidationParameters.ValidTypes` to `at+jwt`. The documentation shows this for every API, and the ZeroAlloc.Templates API templates set it.

**Out**

* Per-API groups or claims: the `groups` claim stays as it is.
* Token exchange, or several audiences chosen at run time beyond what the requested scopes give.

## Acceptance criteria

1. With an API registered with audience `orders-api` and no scopes, so its scope is `orders-api`, a client allowed that scope that asks for `openid orders-api` gets an access token whose `aud` is `orders-api`.
2. The same holds after a refresh without a `scope` parameter, and for the device flow. A refresh of that token that asks only for `openid` gives an access token without `aud`.
3. A client that is not allowed `orders-api` and asks for it is refused with `invalid_scope`.
4. A request without an API scope, including a refresh that asks for no API scope, gives the same access token as today, without `aud`.
5. An API registered with audience `orders-api` and scopes `orders.read` and `orders.write` gives a token with `aud` `orders-api` for either scope, and the scopes in the token's `scope` claim.
6. The container image registers APIs from configuration, and its start-up check reports an API without an audience, two APIs with the same audience or audiences that differ only by a trailing slash, an audience that equals a client's ID or differs from it only by a trailing slash, a scope that is not a valid OAuth scope token, including a default one taken from an audience, a scope used by two APIs, an API scope named `openid`, `email` or `offline_access`, or a client that lists an unknown API scope. Registering APIs in code refuses the same cases.
7. A standard ASP.NET Core JWT bearer API with `Authority` set to MagicLink.NET and `Audience` set to `orders-api` and `ValidTypes` set to `at+jwt` accepts the token from criterion 1, and rejects one issued for another API and an ID token whose `aud` is `orders-api`; tested in MagicLink.NET's own tests.
8. The discovery document lists the registered API scopes in `scopes_supported`.
9. The new settings appear in `docs/hosting.md`, `docs/container-image.md`, and in the configuration schema once the interaction contract work of milestone 3 has it. `docs/hosting.md` shows an API's JWT bearer set-up with `Audience` and `ValidTypes`.
10. A refresh or a device-code redemption keeps the grant's audiences: when a scope moved to another API after the grant, also to one another scope of the grant belongs to, the new access token and the response's `scope` leave out that scope and the other API's audience, scopes that did not move keep their audience, also after a narrowed refresh, and a request whose every scope moved is refused with `invalid_grant`.

## Open questions

* *Are scope and audience one setting or two?* Two, and the scope defaults to the audience. The audience identifies the API and the scopes say what a client may do with it, as in RFC 8707 resource indicators and in OpenIddict's scope-to-resource model. Settled on 2026-12-06.
* *How does an API tell an ID token from an access token?* By the `typ` header: an API accepts only `at+jwt`. Checking audiences against client IDs alone cannot cover a client registered later through OpenIddict or ID tokens of a removed client, so that check stays as a guard against mistakes in the settings. Settled on 2026-12-10.
* *Does this break existing applications?* No: a token without an API scope stays the same, so it ships as a `feat` in a minor release. Settled on 2026-12-06.

## Tasks

Milestone "API audiences": https://github.com/MarcelRoozekrans/MagicLink.NET/milestone/4

* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/138
* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/139
* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/140
* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/141
* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/142
