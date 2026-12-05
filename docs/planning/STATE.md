# Session State — 2026-12-05

**Date:** 2026-12-05

## Current Position
- **Milestones:** "First version" and "Second version" are both closed, since 2026-11-22.
- **Released:** 0.2.4 on 2026-12-03, as NuGet packages and a container image on GHCR for linux-x64 and linux-arm64.
- **Checked:** on 2026-12-05, every acceptance criterion of the six Specs in `docs/specs/` holds on main at 0.2.4, except reading who may sign in from SQL Server in the container image, and confirm criterion 9 when a start overruns the minimum answer time.
- **Open:** #52, SQL Server in the container image, blocked on Microsoft.Data.SqlClient. #88, the code lifetime after a start that overruns the minimum answer time. Tests to strengthen: #83, #84, #85 and #86.
- **Next:** no milestone is planned. New work starts from a new or changed Spec.

## How to continue
Build sessions in this repository do not use superpowers or its planning flow (product-line ADR-253):

1. Read `AGENTS.md`, the product-line `standards.md`, `docs/specs/` and `docs/adr/`. Specs and ADRs are the source.
2. Take the open issues in the order of their dependencies. Each issue: its own branch, one pull request, a failing test first.
3. Merge when CI is green and CodeRabbit has approved. Write an open question into the issue instead of deciding it silently.

## Blockers
- #52 waits on a Microsoft.Data.SqlClient release that publishes without trim or AOT warnings. Re-check at each release.
