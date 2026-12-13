# ADR-267: MagicLink.NET does not start from a ZeroAlloc template

## Status

accepted (2026-12-13)

## Context

Product-line ADR-264 (2026-12-06) says every new web API or app starts from a ZeroAlloc template, unless an ADR of the product says why not. It names MagicLink.NET as an example of a product built on OpenIddict that cannot use a template, and asks that product to record why in its own ADR.

* MagicLink.NET is an OIDC provider built on OpenIddict ([ADR-010](0010-build-magiclink-net-on-openiddict.md)). OpenIddict shapes its authorization, token and device endpoints; MagicLink.NET adds its own sign-in pages around them.
* It has its own OpenIddict store on PostgreSQL, built on ZeroAlloc.ORM without EF Core ([ADR-016](0016-aim-for-native-aot-with-an-own-store-on-postgresql.md), product-line ADR-228).
* It was built and released between 2026-11-20 and 2026-12-03, before ADR-264 existed. The templates, `za-clean` and `za-vertical-slice`, are Web APIs wired with ZeroAlloc libraries such as Mediator and Validation, not OIDC providers.

## Decision

* MagicLink.NET does not start from, or move to, a ZeroAlloc template.
* It keeps using ZeroAlloc libraries where they fit, as product-line ADR-220 and ADR-264 ask, such as ZeroAlloc.ORM in its store.

## Consequences

* MagicLink.NET's structure follows OpenIddict, not the templates.
* A pull request that adds a job a ZeroAlloc library could do still says why it does not use one (ADR-220).
* This settles ADR-264's open question for MagicLink.NET only.
