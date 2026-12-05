# ADR-261: Record the sign-in defaults MagicLink.NET was built with

## Status

accepted (2026-12-05)

## Context

An acceptance check of MagicLink.NET on 2026-12-05, of main at release 0.2.4, found every criterion of its six Specs met, apart from SQL Server in the container image (#52). It also found four choices in the code that are fixed and documented in code comments, but appear in no Spec, ADR or open question. None of them was an open question, so none was settled silently; they were only unrecorded. Applications and operators depend on all four.

## Decision

Three as built, each with its reason from the code, and one changed:

* **A session lasts 8 hours by default, and the host can change that.** After it the person confirms their email address again; the cookie does not slide. Today the 8 hours are fixed (`MagicLinkSession.Lifetime`); making it a setting is #90.
* **The subject is the email address, lowercased.** The source of who may sign in knows people only by their address ([ADR-014](0014-look-up-who-may-sign-in-and-their-groups-through-a-pluggable-source.md)), so it is the one stable identifier. A person whose address changes becomes a new subject (`MagicLinkIdentity.Create`).
* **Groups go into the access token and the id token on every sign-in, whatever the scopes.** Applications take teams and roles from the groups, as from any other identity provider ([ADR-009](0009-offer-magic-link-sign-in-as-a-separate-oidc-provider.md)). They go out as one claim holding a JSON array, so a single group is still a list.
* **The sign-in code is 8 characters**, drawn from an alphabet of 26 letters and digits that leaves out look-alikes such as O and 0 or I and 1, and shown in two groups as ABCD-EFGH (`SignInRequest`). With 5 attempts per code ([confirm Spec](../specs/magiclink-net-confirm-sign-in-with-a-link-or-a-code.md), criterion 3) a guess has a negligible chance.

## Consequences

* Applications can rely on the subject, the groups and the code format as stable behaviour; changing any of them is a breaking change for them.
* An organisation can choose shorter or longer sessions once #90 is built; the default stays 8 hours.
* An address change means a new identity in every application. Accepted for now: the source knows people only by address. A stable id supplied by the source can come later, in a Spec of its own.
* Groups always reach the token, also for an application that did not ask for them, and no `groups` scope gates them. An application that ignores them loses nothing.
