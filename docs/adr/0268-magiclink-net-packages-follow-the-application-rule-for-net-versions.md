# ADR-268: MagicLink.NET's packages follow the application rule for .NET versions

## Status

accepted (2026-12-13)

## Context

Product-line ADR-251 has two rules. Libraries target every supported .NET version, today net10.0 and net11.0. Applications and tools use the newest LTS and STS, and a deployed host or a Native AOT binary publishes for one of the two, named in its `AGENTS.md`. ADR-251 lists MagicLink.NET as an application.

MagicLink.NET also ships two NuGet packages, `MagicLink.NET` and `MagicLink.NET.PostgreSql`, which an ASP.NET Core app hosts ([deliver Spec](../specs/magiclink-net-deliver-as-a-nuget-package-and-a-container-image.md)). As NuGet packages they could fall under the library rule. Every project targets net10.0 only, set in `Directory.Build.props`, and `AGENTS.md` says so.

## Decision

* MagicLink.NET's NuGet packages follow ADR-251's rule for applications, not for libraries: they target one framework, today net10.0, like the container image.

## Consequences

* No net11.0 target is added. An app on net11.0 can still reference the net10.0 packages.
* When MagicLink.NET moves to a newer framework, the packages move with the container image, in a major release as ADR-251 describes.
