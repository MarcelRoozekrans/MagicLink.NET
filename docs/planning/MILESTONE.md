# Milestone 1: First version

**Status:** complete
**Started:** 2026-11-20
**Completed:** 2026-11-22

## Goal
Deliver every Spec in `docs/specs/`: MagicLink.NET runs as an OIDC provider on OpenIddict, signs people in with a link or a short code by email, decides who may sign in from a pluggable source, and ships as a NuGet package and a container image. Native AOT is the aim, decided by the proof in issue #1. Tracked as GitHub milestone "First version", issues #1–#12.

## Definition of Done
- [x] Every acceptance criterion in `docs/specs/` holds, with tests where a test can show it, with two exceptions: the container image cannot read who may sign in from SQL Server (#52), which the deliver Spec keeps as an open question, and a sign-in that overruns the minimum answer time gets a code that lasts less than `CodeLifetime` from the answer, against confirm criterion 9 (#88)
- [x] Issues #1–#12 closed, each through a pull request with green CI
- [x] Required status checks set on the `Main` ruleset
- [x] The Native AOT proof result written down
- [x] All tests passing

## Phases
1. Phase 1.1 — Repo scaffolding and CI [complete]
2. Phase 1.2 — Prove OpenIddict runs under Native AOT [complete]
3. Phase 1.3 — Own OpenIddict store on PostgreSQL [complete]
4. Phase 1.4 — Browser sign-in through OIDC [complete]
5. Phase 1.5 — Pluggable mail sender [complete]
6. Phase 1.6 — Pluggable source for who may sign in [complete]
7. Phase 1.7 — Sign-in page [complete]
8. Phase 1.8 — Same answer for unknown addresses [complete]
9. Phase 1.9 — Database source for PostgreSQL and SQL Server [complete]
10. Phase 1.10 — Test command for an email address [complete]
11. Phase 1.11 — Refresh tokens [complete]
12. Phase 1.12 — NuGet package with services.Add registration [complete]
13. Phase 1.13 — Container image [complete]

## Audit History
| Date | Verdict | Gaps |
|---|---|---|
| 2026-12-05 | Every acceptance criterion of the six Specs holds, checked against main at 0.2.4, with two exceptions: the container image does not behave as a hosting app does for SQL Server, and confirm criterion 9 does not hold when a start overruns the minimum answer time | SQL Server is not available in the container image (#52). Code lifetime after an overrun (#88). Tests to strengthen: #83, #84, #85, #86 |
