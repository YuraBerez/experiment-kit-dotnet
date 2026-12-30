# ADR-0001: Dependency policy

Status: ACCEPTED
Date: 2026-12-10

## Context

Every dependency of a library becomes a dependency of its users and can cause version conflicts.
The assignment code must work in every host without extra packages.

## Decision

- `ExperimentKit` uses only the .NET base library and these packages:
  `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Options` and
  `Microsoft.Extensions.Logging.Abstractions`. JSON validation (`System.Text.Json`),
  `TimeProvider` and `System.Diagnostics.Metrics` come from the base library. The MurmurHash3
  implementation is own code in the core (ADR-0003), not a package.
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
- **Version range of AdminKit.** AdminKit before 1.0 can break the API in a minor version. The
  package references a range that spans the versions whose module API we checked: now
  `[1.2.0, 3.0.0)` (1.x and 2.x; 0.2.2 and earlier also covered 0.4 to 0.6). From 1.0 AdminKit follows SemVer, so the upper bound is
  the next major version; a new major version needs a new check. AdminKit 2.0 was checked: it renames the
  provider call `UseNpgsql` to `UsePostgreSql`, moves a few module-page APIs and removes `AddAdminFiles`, and the module
  uses none of these. The floor stays 1.2.0, so ExperimentKit 1.1 adds 2.x and takes nothing away (ADR-0010 allows a floor
  rise only for a security advisory or an API of the new floor, and neither applies). The module uses `IAdminModule`, `AddUserTab`,
  `IAdminAuditLog`, `IAdminAuthorization`, the shell components and the form components `AdminFormSection`,
  `AdminFormActions`, `AdminButton`, `AdminStatusChip` and `AdminConfirmDialog`, and the field wrappers
  `AdminTextField`, `AdminSelect<T>`, `AdminMultiSelect<T>`, `AdminNumericField<T>` and `AdminAlert`. The wrappers exist
  from AdminKit 1.2, so the lower bound is 1.2.0: it follows the oldest AdminKit version that has them. The
  module has no direct MudBlazor tag for a field or an alert, so a MudBlazor bump of AdminKit does not break it. The
  API the module uses is the same in all 1.x and 2.x versions. When
  a new AdminKit minor version appears, the maintainer runs the packed-host browser test against it
  (set `EXPERIMENTKIT_TEST_ADMINKIT_VERSION`, and `EXPERIMENTKIT_TEST_ADMINKIT_FEED` for a local pack) and
  (before 1.0) widens the upper bound by one minor version only when the test passes. An upper bound stays, so a host
  never gets an AdminKit version that was not checked.
- A new dependency needs an ADR.

## Consequences

- The core package has a small install footprint and few conflicts.
- No third-party hash package: the core has its own MurmurHash3 code, tested against the
  reference vectors (ADR-0003).
