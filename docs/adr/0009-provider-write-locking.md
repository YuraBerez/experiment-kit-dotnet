# ADR-0009: PostgreSQL and SQL Server providers and the write lock order

Status: ACCEPTED
Date: 2026-12-10

## Context

PR 7 of the plan adds the PostgreSQL and SQL Server providers (ADR-0005). The store of PR 5
(ADR-0008) runs each write at `IsolationLevel.Serializable`. This is right for SQLite, but not for
the other two providers:

- On SQL Server, `Serializable` takes range locks on the key index. A range lock makes unrelated
  inserts wait for each other, and a reader, a writer and the variant delete can form a lock cycle
  (error 1205, deadlock victim).
- On PostgreSQL, `Serializable` makes a parallel writer fail with `40001` (serialization failure).
  The store does not map this error, so a caller would see a provider exception instead of
  `ExperimentConcurrencyException`.
- The row of `experimentkit_changes` is written by every write. It is a hot row. If one writer takes
  it last and another takes it first, the two can deadlock.

## Decision

- Each write takes the row of `experimentkit_changes` first (an `UPDATE` that increments the counter)
  and then reads and writes the experiment rows and the variant rows. All writers use this one lock
  order. A parallel writer waits on the counter row until the first writer ends. The checks after
  the lock (duplicate key, version) see the committed data of the earlier writer at the default
  isolation level of each provider (`READ COMMITTED`; on SQLite the write lock is taken by the
  first statement).
- A reader can still be a deadlock victim on SQL Server without `READ_COMMITTED_SNAPSHOT`: the list
  query reads the experiment and variant rows with one join while a writer changes them (found
  by the parallel test, about one run in three). The store therefore runs each write as one unit
  (context, transaction, commit) inside the EF Core execution strategy, and the SQL Server and
  PostgreSQL providers set `EnableRetryOnFailure` (5 retries, 2 s maximum delay). A deadlock victim
  (1205, `40P01`) or a serialization failure then runs again with a new context. Reads retry
  without a transaction. The default strategy of SQLite runs the unit once.
- The store does not set an isolation level. The `version` concurrency token stays as a guard for
  a row that changes outside the store.
- A failed write (duplicate key, old version, unknown key) rolls back, so the counter stays the same.
- The packages are `ExperimentKit.EntityFrameworkCore.PostgreSql` (`Npgsql.EntityFrameworkCore.PostgreSQL`
  8.0.11 / 10.0.0) and `ExperimentKit.EntityFrameworkCore.SqlServer`
  (`Microsoft.EntityFrameworkCore.SqlServer` 8.0.34 / 10.0.15; the lower versions bring
  `Azure.Identity`, `Microsoft.Identity.Client` or `System.Security.Cryptography.Pkcs` with a known
  vulnerability, which NuGetAudit rejects). Each depends on the core EF package at the exact version
  (ADR-0008).
- The mapper converts each time to UTC. PostgreSQL (`timestamptz`) accepts only the zero offset.
- The design-time host has one factory. The first argument after `--` picks the provider
  (`sqlite` by default, `postgresql`, `sqlserver`). CI runs `has-pending-model-changes` for each.
- The provider tests run on Testcontainers (PostgreSQL 17; SQL Server 2019, set
  `EXPERIMENTKIT_TEST_MSSQL_IMAGE` to change the image, `EXPERIMENTKIT_TEST_POSTGRES_IMAGE` for
  PostgreSQL) and have the trait `Category=Docker`. The SQL Server suite runs on a database with
  `READ_COMMITTED_SNAPSHOT` off and on.

## Consequences

- Writes are serial in one database, which is the target scale (a few writes a day from an admin).
  Reads are not blocked on PostgreSQL and on SQL Server with `READ_COMMITTED_SNAPSHOT`. On SQL Server
  without it, a read waits for a running write for a short time.
- A retried write can see an earlier attempt that committed but lost its reply. The retry then gives
  `ExperimentConcurrencyException` or `DuplicateExperimentKeyException` for a write that is saved.
  This is rare (a network failure at the moment of the commit) and the caller reloads the experiment.
- A write that fails a check still takes the counter lock for a short time before it rolls back.
- A new provider needs migrations, a design-time branch and a Testcontainers test project.
