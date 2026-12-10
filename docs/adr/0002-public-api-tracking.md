# ADR-0002: Public API tracking and versioning

Status: PROPOSED
Date: 2026-12-10

## Context

An open-source library must not break its users by accident.

## Decision

- Use `Microsoft.CodeAnalysis.PublicApiAnalyzers` with `PublicAPI.Shipped.txt` and
  `PublicAPI.Unshipped.txt` in every package. A change to the public API fails the build until
  the files are updated.
- Turn on package validation. After the first release, `PackageValidationBaselineVersion`
  compares each package with the last release.
- Follow SemVer. Before 1.0, a minor version can break the API. `CHANGELOG.md` lists every break.
- An interface that hosts implement (`IExperimentStore`, `IExposureSink`, `ISubjectResolver`)
  gets a new member only with a correct default body. A member without a correct default goes
  into a new optional interface.
- The hash algorithm (ADR-0003) is part of the contract. A change to it is a breaking change,
  because it moves subjects between variants.

## Consequences

- Every public API change is visible in the pull request diff.
- A release moves the unshipped entries to the shipped file.
