# ADR-0001: Dependency policy

Status: PROPOSED
Date: 2026-12-10

## Context

Every dependency of a library becomes a dependency of its users and can cause version conflicts.
The assignment code must work in every host without extra packages.

## Decision

- `ExperimentKit` uses only the .NET base library and these packages:
  `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Options` and
  `Microsoft.Extensions.Logging.Abstractions`. SHA-256, JSON validation (`System.Text.Json`),
  `TimeProvider` and `System.Diagnostics.Metrics` come from the base library.
- `ExperimentKit.AspNetCore` adds only the framework reference `Microsoft.AspNetCore.App`.
- `ExperimentKit.EntityFrameworkCore` adds only `Microsoft.EntityFrameworkCore.Relational`.
- Each provider package adds only its EF Core provider:
  `Npgsql.EntityFrameworkCore.PostgreSQL`, `Microsoft.EntityFrameworkCore.SqlServer` or
  `Microsoft.EntityFrameworkCore.Sqlite`.
- For each target framework, a `Microsoft.*` or EF Core reference uses the lowest version of the
  matching major that has no known vulnerability (NuGetAudit): major 8 for `net8.0`, major 10
  for `net10.0`. This is a lower bound, so a host on a later patch gets no downgrade error
  (NU1605). Dependabot does not propose a new major for these packages.
- `ExperimentKit.AdminKit` adds only `AdminKit` (and what it brings). It targets `net10.0`,
  because AdminKit targets `net10.0` only.
- A new dependency needs an ADR.

## Consequences

- The core package has a small install footprint and few conflicts.
- No third-party hash package: the hash comes from the base library (ADR-0003).
