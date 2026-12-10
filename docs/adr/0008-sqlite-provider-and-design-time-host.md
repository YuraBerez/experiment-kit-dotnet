# ADR-0008: SQLite provider, design-time host and the change counter

Status: ACCEPTED
Date: 2026-12-10

## Context

PR 5 of the plan adds the EF Core store and the SQLite provider (ADR-0005). Four points need a
decision:

1. `dotnet ef` needs the package `Microsoft.EntityFrameworkCore.Design` in the startup project.
   That package brings `System.Security.Cryptography.Xml` and `System.Security.Cryptography.Pkcs`
   9.0.0, which have known vulnerabilities. NuGetAudit fails restore on them (ADR-0001).
2. `Microsoft.EntityFrameworkCore.Sqlite` brings `SQLitePCLRaw` 2.1.6 (`net8.0`) or 2.1.11
   (`net10.0`). Both bundle a SQLite with a known high severity vulnerability (CVE-2025-6965).
3. SQLite has no date type and cannot compare or aggregate a `DateTimeOffset` in a query.
4. The change token (spec R-48) must change at each write. A count, a sum of versions and the
   latest update time give the same value after "delete, then insert another experiment with the
   same version" and after "insert, then delete" on an empty table.

## Decision

- The design-time tools live in `tools/ExperimentKit.MigrationsHost` (not packed, not shipped).
  It references `Microsoft.EntityFrameworkCore.Design` as a private asset and raises the two
  `System.Security.Cryptography.*` packages to a fixed version. No shipped package depends on
  `Design`.
- `ExperimentKit.EntityFrameworkCore.Sqlite` references `SQLitePCLRaw.bundle_e_sqlite3` 2.1.14
  directly. This raises the bundled SQLite above the vulnerable version. It is a new package
  dependency of the provider package only.
- The SQLite model stores each time as integer microseconds since the Unix epoch (UTC) through a
  value converter. The converter is applied only when the provider is SQLite, so the other
  providers keep their native date type.
- The one-row table `experimentkit_changes` holds a counter. Each write increments it in the same
  transaction as the write. The token is the counter plus the count, the sum of versions and the
  latest update time (the last three also change when someone edits a row without the store).
- Each write is one transaction at `IsolationLevel.Serializable` and one `SaveChanges` call. On
  SQLite this takes the write lock at the start. The `version` column is also an EF Core
  concurrency token, so a provider with row-level locking gives the same result.
- Migrations classes are `internal` (the public API analyzer would list them) and a
  `.editorconfig` in `Migrations/` marks them as generated code.

## Consequences

- The shared store suite, with the parallel same-version update and the parallel duplicate insert,
  runs on SQLite in each test run.
- Each schema change needs `dotnet ef migrations add ... -s tools/ExperimentKit.MigrationsHost
  --framework net10.0` and a manual change of the new migration classes to `internal`. CI runs
  `has-pending-model-changes` and fails when a model change has no migration.
- The provider package depends on the core EF package at the exact version (`[x.y.z]`). The
  project sets `ExactProjectReferenceVersions`, and `Directory.Build.targets` rewrites the project
  reference version at pack time. A CI step reads the nuspec of the packed package and fails when
  the dependency is not exact. The migrations match the model of one version of the core package.
- A later provider (PostgreSQL, SQL Server) gets its own table type for the counter without a
  change in the store.
