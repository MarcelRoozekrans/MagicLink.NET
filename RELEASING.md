# Releasing MagicLink.NET

Releases are cut by release-please and published to nuget.org by `release-please.yml`. Nothing is published by hand.

## How a release happens

1. Conventional commits on `main` make release-please keep a release pull request open, named `chore(main): release X.Y.Z`. Its version comes from the commit types; before 1.0 a breaking change raises the minor, and a `feat` or a `fix` raises the patch, as `bump-minor-pre-major` and `bump-patch-for-minor-pre-major` in `release-please-config.json` say.
2. Merging that pull request tags `vX.Y.Z` and creates the GitHub release.
3. The `publish` job of the same workflow checks out the tag, builds and packs with `-p:Version=X.Y.Z`, logs in to nuget.org through Trusted Publishing, and pushes the `.nupkg` files with `--skip-duplicate`.
4. The packages and a CycloneDX SBOM are attached to the GitHub release.

The publish job runs no tests. The release pull request already passed `ci.yml`, and the tests need that workflow's PostgreSQL and SQL Server services.

A pack without a version supplied on the command line, `-p:Version` or `-p:PackageVersion`, fails on purpose with `MLVERSION001`, and a pack whose assemblies carry another version fails with `MLVERSION002`, so no package ships as 1.0.0 by accident (see `Directory.Build.props`).

## Settings that must exist

- **Trusted Publishing:** a policy on nuget.org for the repository `MarcelRoozekrans/MagicLink.NET` and the workflow file `release-please.yml`. A policy that allows new packages as well as new versions is needed when a package id is new.
- **`NUGET_USER`:** a GitHub repository variable holding the nuget.org user name that owns the policy.
- **Release bot:** the repository variable `RELEASE_BOT_CLIENT_ID` and the secret `RELEASE_BOT_PRIVATE_KEY` of the release bot App. The release-please job acts through its token, so that the release pull request starts CI like any other pull request. Without them the job fails when it creates the token, before any release pull request or publish job starts.

Without the first two, `publish` fails at its login or push step. A push that fails partway can leave some packages on nuget.org, so check which ones arrived before re-running.

## Re-running a publish

When a publish died partway, for example after an expired nuget.org policy, dispatch the workflow on `main` with the version of the existing release:

    gh workflow run release-please.yml --ref main -f version=X.Y.Z

It builds the tag's code but runs `main`'s workflow file, which is the one the Trusted Publishing policy names. `--skip-duplicate` skips packages that already arrived.

A published version can be unlisted on nuget.org but never replaced. If a wrong package went out, release the next patch version.

## Breaking changes

The `pack` job compares each package's public API with its last release (see `AGENTS.md`). A public addition needs `feat:`. A deliberate break needs a commit and a pull request title marked as breaking, and from 1.0 on a committed `CompatibilitySuppressions.xml`.
