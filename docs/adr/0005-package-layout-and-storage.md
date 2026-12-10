# ADR-0005: Package layout and EF Core storage with provider packages

Status: ACCEPTED
Date: 2026-12-10

## Context

Hosts use different databases. A host that only reads experiments must not get a database
dependency. A host that manages experiments at run time needs a database store. Each database
needs its own migrations.

## Options

1. **Model in the host's `DbContext`.** The host applies the model and owns the migrations. The
   host must make a migration for each library change, and the library cannot test the schema
   that each host makes.
2. **Own `DbContext` with migrations for each provider in a provider package.** The library owns
   the schema and tests it on each provider. The host applies the migrations with one call or
   one script.
3. **Raw SQL for each provider, no EF Core.** Full control. Much more code to keep.

## Decision

Option 2.

- `ExperimentKit.EntityFrameworkCore` holds `ExperimentKitDbContext`, the entity mapping and
  `EntityFrameworkExperimentStore`. It uses only LINQ and EF Core features that all three
  providers support. JSON data (targeting, payload, forced variants) is in `text` columns.
- `ExperimentKit.EntityFrameworkCore.PostgreSql`, `.SqlServer` and `.Sqlite` hold the provider
  registration (`UsePostgreSql(connectionString)`, …) and the migrations of their provider.
- Tables have the prefix `experimentkit_` and use the default schema of the connection.
- Experiment data does not need a transaction with host data. So an own context is safe.
- The host applies the migrations with `MigrateExperimentKitAsync()` at start, or with a script
  from `dotnet ef migrations script`.

## Consequences

- One shared store test suite runs on each provider (SQLite in each test run; PostgreSQL and
  SQL Server with Testcontainers, Linux only).
- A new provider is a new package with its migrations; the store code does not change.
- Each schema change needs a migration in each provider package in the same pull request. A CI
  check fails when a model change has no migration.
- This differs from a library that puts its model in the host's `DbContext`. A host that needs
  the experiment tables in its own context is not supported in v1 (owner decision, 2026-12-10).
- Table names are fixed (`experimentkit_*`, default schema of the connection). A configurable
  schema is not in v1, because the shipped migrations would need a custom SQL generator.
