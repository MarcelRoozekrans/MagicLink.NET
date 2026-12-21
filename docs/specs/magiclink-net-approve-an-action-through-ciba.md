# MagicLink.NET: approve an action through CIBA

Status: agreed (2026-12-13)

## Goal

An app or AI agent asks MagicLink.NET to have a person approve one action, and gets a token once the person approves.

## Context

* Builds on [Run an OIDC provider for applications and CLIs](magiclink-net-run-an-oidc-provider-for-applications-and-clis.md).
* An agent's action can wait for a person's approval, as in AI.Sentinel and Themis.NET.
* Standard: [OpenID Connect Client-Initiated Backchannel Authentication (CIBA) Core 1.0](https://openid.net/specs/openid-client-initiated-backchannel-authentication-core-1_0.html). A client asks the provider to authenticate a known person, who approves on another device; the client then fetches tokens with the CIBA grant. The request carries a short `binding_message` describing the action.
* Follows [ADR-011](../adr/0011-confirm-magic-link-sign-in-with-a-button-or-a-short-code.md): opening a link in an email decides nothing, only pressing a button does. Who may be asked comes from the same source as sign-in ([ADR-014](../adr/0014-look-up-who-may-sign-in-and-their-groups-through-a-pluggable-source.md)).
* The page with open requests is its own Spec: [See and decide open approval requests](magiclink-net-see-and-decide-open-approval-requests.md).

## Scope

**In**

* The CIBA backchannel authentication endpoint at `connect/ciba`, in poll mode only. The client authenticates with its secret (`client_secret_basic` or `client_secret_post`); a public client gets `invalid_client`. The person is named by their email address in `login_hint`.
* An email to the person that names the asking client and shows the `binding_message`, with a link to a page with **Approve** and **Deny**.
* One decision per request. A request is open for 10 minutes by default; a client may ask for less with `requested_expiry`.
* Only clients that are allowed the CIBA grant may ask, in code and in the container's settings.
* An address the source does not know, or does not allow to sign in, gets the error `unknown_user_id`, and MagicLink.NET logs it.

**Out**

* Ping and push mode.
* A code to type: there is no screen where the request started.
* Step-up for a person who is present in an app.
* Channels other than email, such as messaging apps: a later Spec.
* The page with open requests: its own Spec.

## Acceptance criteria

1. A client allowed CIBA that posts to the backchannel authentication endpoint with a known address in `login_hint` and a `binding_message` gets an `auth_req_id`, `expires_in` and `interval`.
2. The person gets an email that names the client and shows the `binding_message`, with a link. Opening the link shows the action with **Approve** and **Deny**, and decides nothing.
3. After **Approve**, the client's token request with the CIBA grant and the `auth_req_id` returns tokens for that person, with the same subject and groups as at sign-in. Before a decision it returns `authorization_pending`, and polling faster than `interval` returns `slow_down` and changes nothing. The tokens' `auth_time` is when the person approved.
4. After **Deny** the token request returns `access_denied`; after expiry it returns `expired_token`. A request can be decided once; its link then no longer works.
5. A request is open for 10 minutes by default. A shorter `requested_expiry` is honoured; a longer one is capped at the default.
6. A client that is not allowed CIBA gets `unauthorized_client`. An address the source does not know or does not allow gets `unknown_user_id`, and MagicLink.NET logs the refusal for the operator.
7. The discovery document lists the backchannel authentication endpoint, `poll` as the only token delivery mode, and the CIBA grant type.
8. The container image allows CIBA per client from its settings, and the flow runs under Native AOT, covered by a flow test in the `aot-proof` job.

## Open questions

* *Does OpenIddict support CIBA, or does MagicLink.NET build it as a custom grant type?* Answered: OpenIddict 7.10.1 has no CIBA support, so MagicLink.NET registers the grant type with `AllowCustomFlow`, serves the endpoint itself and stores each open request as an OpenIddict token entry (hash of the `auth_req_id` only).
* *Is `binding_message` required, or optional with a generic text in the email?* Answered: required; a request without one gets `invalid_request`.
* *Do the tokens carry the approved action, for example the `binding_message` as a claim, so the app can show what was approved?*
  *Answered (issue #147): not in this milestone. The tokens carry the same claims as a code sign-in; the `binding_message` stays with the stored request and is not a claim.*
* *When messaging apps come as a channel, does that change the decision to keep sign-in to email only?*

## Tasks

Milestone "Action approval": https://github.com/MarcelRoozekrans/MagicLink.NET/milestone/5

* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/145
* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/146
* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/147
* https://github.com/MarcelRoozekrans/MagicLink.NET/issues/148
