---
compress_memory: enabled
---

# Project Roadmap

Design: `docs/superpowers/specs/2026-11-20-roadmap-design.md`. Source of truth: `docs/specs/` and `docs/adr/`.

## Milestone 1: First version [status: complete]
**Goal:** Deliver every Spec in `docs/specs/`, tracked as GitHub milestone "First version" (issues #1–#12).
**Started:** 2026-11-20
**Completed:** 2026-11-22
**Definition of Done:**
- [x] Every acceptance criterion in `docs/specs/` holds, with tests where a test can show it, with two exceptions: the container image cannot read who may sign in from SQL Server (#52), which the deliver Spec keeps as an open question, and a sign-in that overruns the minimum answer time gets a code that lasts less than `CodeLifetime` from the answer, against confirm criterion 9 (#88)
- [x] Issues #1–#12 closed, each through a pull request with green CI
- [x] Required status checks set on the `Main` ruleset
- [x] The Native AOT proof result written down

### Phase 1.1: Repo scaffolding and CI [status: complete]
**Goal:** Solution layout, build/test with PostgreSQL and SQL Server, ci-baseline checks, commitlint, coverage, release-please.
**Surface:** Infra
**HelpWanted:** no
**Plan:** `docs/superpowers/plans/2026-11-20-phase-1-1-scaffolding.md`
**Completed:** 2026-11-20

### Phase 1.2: Prove OpenIddict runs under Native AOT [status: complete]
**Goal:** Write down whether OpenIddict's server stack runs in an AOT-compiled ASP.NET Core app.
**Surface:** Backend
**HelpWanted:** no
**Plan:** _to be written_
**Issue:** #1

### Phase 1.3: Own OpenIddict store on PostgreSQL [status: complete]
**Goal:** An OpenIddict store for applications, authorizations, tokens and scopes on PostgreSQL through ZeroAlloc.ORM, without EF Core.
**Surface:** Data
**HelpWanted:** no
**Plan:** _to be written_
**Issue:** #2

### Phase 1.4: Browser sign-in through OIDC [status: complete]
**Goal:** An application that speaks OIDC signs a person in through MagicLink.NET in the browser.
**Surface:** Backend
**HelpWanted:** no
**Plan:** _to be written_
**Issue:** #3

### Phase 1.5: Pluggable mail sender [status: complete]
**Goal:** SMTP by setting alone, an own sender can replace it, sending in the background with retries.
**Surface:** Backend
**HelpWanted:** no
**Plan:** _to be written_
**Issue:** #6

### Phase 1.6: Pluggable source for who may sign in [status: complete]
**Goal:** A source interface for who may sign in and their groups, with the git file as first implementation.
**Surface:** Backend
**HelpWanted:** no
**Plan:** _to be written_
**Issue:** #7

### Phase 1.7: Sign-in page [status: complete]
**Goal:** Link with a button, code entry, request bound to the browser that started it.
**Surface:** UI
**HelpWanted:** no
**Plan:** _to be written_
**Issue:** #4

### Phase 1.8: Same answer for unknown addresses [status: complete]
**Goal:** Unknown addresses get the same message and timing, no email, and the refusal is logged.
**Surface:** Backend
**HelpWanted:** no
**Plan:** _to be written_
**Issue:** #5

### Phase 1.9: Database source for PostgreSQL and SQL Server [status: complete]
**Goal:** A read-only database source, checked once at startup with a dummy address.
**Surface:** Data
**HelpWanted:** no
**Plan:** _to be written_
**Issue:** #8

### Phase 1.10: Test command for an email address [status: complete]
**Goal:** A command that shows whether an address may sign in and with which groups, without sending email.
**Surface:** Backend
**HelpWanted:** no
**Plan:** _to be written_
**Issue:** #9

### Phase 1.11: Refresh tokens [status: complete]
**Goal:** An application extends a session with a refresh token, without a new email.
**Surface:** Backend
**HelpWanted:** no
**Plan:** _to be written_
**Issue:** #10

### Phase 1.12: NuGet package with services.Add registration [status: complete]
**Goal:** Host MagicLink.NET in an existing ASP.NET Core app through services.Add...
**Surface:** Backend
**HelpWanted:** no
**Plan:** _to be written_
**Issue:** #11

### Phase 1.13: Container image [status: complete]
**Goal:** A thin host around the package, with the same behaviour.
**Surface:** Infra
**HelpWanted:** no
**Plan:** _to be written_
**Issue:** #12

## Milestone 2: Second version [status: complete]

Agreed by Marcel on 2026-11-22 and closed the same day. Tracked as GitHub milestone "Second version", issues #53 to #55 with pull requests #56 to #58 and #60.

All three are built, released and met in the acceptance check of main at 0.2.4 on 2026-12-05:

- [x] A limit on how many sign-ins one client IP address starts: confirm Spec, criterion 8.
- [x] Sign-in email over port 465 too, through MailKit: send Spec, criterion 3, and the ADR-015 amendment.
- [x] The container image for linux-x64 and linux-arm64: deliver Spec, criterion 2.
