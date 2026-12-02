# Releasing MagicLink.NET

Releases are cut by release-please and published to nuget.org and GitHub Container Registry, GHCR, by `release-please.yml`. Nothing is published by hand.

## How a release happens

1. Conventional commits on `main` make release-please keep a release pull request open, named `chore(main): release X.Y.Z`. Its version comes from the commit types; before 1.0 a breaking change raises the minor, and a `feat` or a `fix` raises the patch, as `bump-minor-pre-major` and `bump-patch-for-minor-pre-major` in `release-please-config.json` say.
2. Merging that pull request tags `vX.Y.Z` and creates the GitHub release.
3. The `publish` job of the same workflow checks out the tag, builds and packs with `-p:Version=X.Y.Z`, inspects the packages (see [below](#the-package-inspection-before-the-push)), logs in to nuget.org through Trusted Publishing, and pushes the `.nupkg` files with `--skip-duplicate`.
4. The packages and a CycloneDX SBOM are attached to the GitHub release.
5. When the NuGet publish succeeded, the `publish-image` and `image-manifest` jobs publish the container image; see [Container image](#container-image).

The publish job runs no tests. The release pull request already passed `ci.yml`, and the tests need that workflow's PostgreSQL and SQL Server services.

A pack without a version supplied on the command line, `-p:Version` or `-p:PackageVersion`, fails on purpose with `MLVERSION001`, and a pack whose assemblies carry another version fails with `MLVERSION002`, so no package ships as 1.0.0 by accident (see `Directory.Build.props`).

### The package inspection before the push

Between the pack and the NuGet login, the `publish` job runs `tools/release/inspect_packages.py` on the packed `.nupkg` files. It fails the job, so nothing is pushed, when the directory does not hold exactly `MagicLink.NET` and `MagicLink.NET.PostgreSql` at the release version, or when a package lacks its metadata, icon, README, DLL with an embedded PDB, XML documentation or, for the PostgreSQL package, the migration scripts under `sql/`. Every file in a package must be on the script's allowlist. The job checks out the script from the commit the workflow runs on, so a republished older tag is checked by the current rules. The `pack` job of `ci.yml` runs the same inspection, and the script's tests, on every pull request.

When it fails, the log lists every problem at once. Do not push the packages by hand. When the package is wrong, fix the cause in the project files or in `Directory.Build.props` and release the next patch version; the tag of the failed release stays, with nothing on nuget.org. When the rule is wrong, fix the script on `main` and dispatch the same version as in [Re-running a publish](#re-running-a-publish). When a package is meant to gain a file or a dependency on another MagicLink package, change the allowlist or `PACKAGES` in the script, and its tests in `tools/release/test_inspect_packages.py`, in the same pull request. To run it locally:

    dotnet pack MagicLink.NET.slnx -c Release -p:Version=0.0.0-local -o artifacts/nupkg
    python3 tools/release/inspect_packages.py artifacts/nupkg 0.0.0-local
    python3 -m unittest discover -s tools/release -p "test_inspect_packages.py"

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

The same dispatch also republishes the container image of that version, whatever the NuGet push does.

## Container image

Each release publishes `ghcr.io/marcelroozekrans/magiclink.net`:

1. `publish-image` builds the image from the release tag once per architecture, linux/amd64 on `ubuntu-latest` and linux/arm64 on `ubuntu-24.04-arm`, because Native AOT does not cross-compile. Each is pushed as `X.Y.Z-amd64` and `X.Y.Z-arm64`.
2. `image-manifest` joins those two into one multi-platform manifest tagged `X.Y.Z` and `latest`, and fails unless both platforms are in it.

`latest` moves only when the version has no prerelease suffix and is the repository's latest GitHub release, so republishing an older version leaves it alone. There is no `X.Y` tag before 1.0.

The image carries the OCI labels `org.opencontainers.image.source`, `version`, `revision`, `licenses`, `title` and `description`. The `source` label links the GHCR package to this repository.

**Permissions:** the image jobs log in to `ghcr.io` with the workflow's own `GITHUB_TOKEN` and the job permission `packages: write`. No secret or repository variable is needed, and the NuGet credentials are not used.

**A release run never replaces an image.** If `X.Y.Z` already exists on GHCR, the image jobs of a release run fail and name the tag. Re-running the failed jobs of that run fails the same way once `X.Y.Z` exists.

**Re-running a failed image publish:** dispatch the workflow as in [Re-running a publish](#re-running-a-publish). A dispatch builds and pushes both architectures again and replaces `X.Y.Z`, and `latest` when it applies. It also pushes the NuGet packages again, which `--skip-duplicate` makes harmless.

### Visibility of the package

An anonymous pull of 0.2.2 worked right after its release, so the package was public then. Do not rely on that: GitHub may default a new package to private, and the package settings decide. After each release, check from a machine that is not logged in to GHCR that the tag pulls:

    docker pull ghcr.io/marcelroozekrans/magiclink.net:X.Y.Z

If it does not, open the package page, `https://github.com/users/MarcelRoozekrans/packages/container/package/magiclink.net`, check that **MagicLink.NET** is the linked repository, and under **Package settings**, **Danger Zone**, use **Change visibility**. GitHub has no API for that change.

## Breaking changes

The `pack` job compares each package's public API with its last release (see `AGENTS.md`). A public addition needs `feat:`. A deliberate break needs a commit and a pull request title marked as breaking, and from 1.0 on a committed `CompatibilitySuppressions.xml`.
