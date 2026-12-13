# AGENTS.md — rules for AI coding agents

This file is the single source of truth for AI assistants that work in this repository.

## Project

ExperimentKit is a standalone, open-source .NET library for A/B experiments in ASP.NET Core.
It has no dependency on, and no knowledge of, any application that uses it. It targets
`net8.0` and `net10.0` (the AdminKit module targets `net10.0` only); CI runs the tests on both.

Read before you change code: [docs/spec.md](docs/spec.md) (requirements and numbered
scenarios), [docs/architecture.md](docs/architecture.md), [docs/adr/](docs/adr/README.md) and
the plan in [docs/plans/](docs/plans/v1.md).

## Hard rules

- **No external project references.** Code, comments, docs, samples, test fixtures, commit
  messages, pull request and issue text, and package metadata must not mention any application,
  company project, private repository, internal ticket, cloud resource name or business detail.
  Use neutral placeholders (`com.example.app`, `checkout-button-color`, `user-42`). CI rejects
  forbidden content.
- **Commit identity.** Every commit uses the maintainer's configured `user.name` and
  `user.email` (no `user@host.local` address made from the machine name). No commit or pull
  request names an AI assistant as a co-author (`Co-Authored-By: Claude ...`) or adds a
  "Generated with" line. CI (`scripts/check-commits.sh`) rejects both.
- **No secrets and no real user data.** Never commit connection strings with passwords, real
  user IDs or real analytics data. Generate synthetic test data in the tests.
- **Public API is a contract.** Every public member has XML docs. Breaking changes go in
  `CHANGELOG.md` and follow SemVer (ADR-0002).
- **The hash is a contract.** Do not change the bucket algorithm (ADR-0003) or its test vectors.
  A change moves real users between variants.
- **Evaluation never breaks a request.** Evaluation code does not throw for data or store
  problems; it gives a reason (spec R-35).

## Workflow

1. Branch from `main`; open a pull request into `main` (direct pushes are blocked).
2. Write tests first for new behavior. Name or mark each test with its spec scenario
   (`S-ASN-6`). Cover the happy path, errors and edge cases.
3. Run before you push:

   ```bash
   dotnet build ExperimentKit.slnx -c Release        # warnings are errors
   dotnet format ExperimentKit.slnx --verify-no-changes --severity warn
   dotnet test ExperimentKit.slnx -c Release
   ```

4. Add a `CHANGELOG.md` entry under `[Unreleased]`.
5. If the change adds or changes a requirement, change `docs/spec.md` in the same pull request.
   A new dependency or a new package needs an ADR.

## Layout

```text
src/ExperimentKit/            core: model, assignment, targeting, evaluator, management, in-memory store
tests/ExperimentKit.Tests/    xUnit tests for the core package
src/ExperimentKit.EntityFrameworkCore/         EF Core store and context
src/ExperimentKit.EntityFrameworkCore.Sqlite/  SQLite provider and migrations
src/ExperimentKit.EntityFrameworkCore.PostgreSql/ PostgreSQL provider and migrations
src/ExperimentKit.EntityFrameworkCore.SqlServer/  SQL Server provider and migrations
src/ExperimentKit.AspNetCore/                  endpoints, subject resolver, ETag
src/ExperimentKit.AdminKit/                    AdminKit module: pages, user tab, services, strings (net10.0)
tests/ExperimentKit.EntityFrameworkCore.Tests/ store suite and scenarios on SQLite
tests/ExperimentKit.EntityFrameworkCore.PostgreSql.Tests/, ...SqlServer.Tests/  the same on Testcontainers (Category=Docker)
tests/ExperimentKit.AspNetCore.Tests/           endpoint scenarios on a Kestrel host, golden JSON files
tests/ExperimentKit.AdminKit.Tests/            bUnit and service tests of the S-ADM scenarios
tests/ExperimentKit.AdminKit.Browser.Tests/    Chromium test in a host built from the packed packages (Category=Docker)
tools/ExperimentKit.MigrationsHost/            design-time host for dotnet ef (not packed)
docs/spec.md                  requirements and Given/When/Then scenarios
docs/architecture.md          packages, types, flows, storage, logging
docs/adr/                     architecture decision records
docs/plans/                   work split into pull requests
docs/guides/                  host guides (usage and setup), one file for each topic
scripts/check-content.sh      forbidden-content check used by CI
scripts/check-commits.sh      commit identity check used by CI
scripts/test-retry.sh         runs dotnet test, re-runs failed tests once (flaky-test policy)
```

Add each new package to this layout when it is created.

## CI

`.github/workflows/ci.yml` runs on GitHub-hosted runners: `lint` (build with warnings as errors,
`dotnet format`, pack with package validation), `test` (xUnit + coverage), `content-check`
(forbidden content and commit identity) and `security` (gitleaks secret scan + vulnerable NuGet
packages). `codeql.yml` runs CodeQL for C# and for the workflows. A `v*` tag runs
`release.yml`: it tests on Linux, Windows and macOS on both target frameworks and then publishes
to NuGet. Only a maintainer tags.

Tests run through `scripts/test-retry.sh`: a failed test is re-run once, and a test that passes on the re-run is reported as flaky (job summary), not failed ([CONTRIBUTING](CONTRIBUTING.md#flaky-tests)).

Tests that need Docker (Testcontainers) have the trait `Category=Docker`. Only the Linux runner
runs them.

## Security checks

- Build: `AnalysisModeSecurity=All` turns every .NET security rule into a build error; NuGetAudit
  fails restore on a known-vulnerable package (direct or transitive).
- CI `security` job: gitleaks scans the full history and the pull request for secrets; the
  vulnerable-package check runs `dotnet list package --vulnerable --include-transitive`.
- GitHub: secret scanning with push protection, CodeQL code scanning (C# and Actions),
  Dependabot alerts and security updates.
- Never suppress a security rule to make the build pass; fix the code, or record the reason in
  a justification next to a narrow suppression.
