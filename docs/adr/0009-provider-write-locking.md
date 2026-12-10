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
- A reader was a deadlock victim on SQL Server without `READ_COMMITTED_SNAPSHOT` (found by the
  parallel test; the graph of trace flag 1222 showed readers that wait for the variant rows while
  an update held them and waited for the experiment row). Cause: the update deleted the variant rows
  before it updated the experiment row, but the list query, insert and delete go experiment row, then
  variant rows. The update now takes the experiment row first (`UPDATE` with the version check), then
  replaces the variant rows in the same transaction. The SQL Server test fails when the server
  deadlock counter moves, so the retry cannot hide a lock-order defect.
- As a second guard, the store runs each write as one unit (context, transaction, commit) in the
  EF Core execution strategy (`ExecuteInTransactionAsync`), and the SQL Server and PostgreSQL providers
  set `EnableRetryOnFailure` (5 retries, 2 s maximum delay). A transient error (deadlock victim 1205,
  `40P01`, serialization failure) runs the unit again. If the error came from the commit, the strategy
  first runs a verify check: it looks for the `write_id` (a GUID column) that only this write set on the row.
  The insert and the update set a new `write_id`; the delete checks for a missing row. A write that did
  commit is then a success, and a write that did not commit is not taken for a success when another
  writer saved the same key or version. The default strategy of SQLite runs the unit once.
- The store does not set an isolation level. The `version` concurrency token stays as a guard for
  a row that changes outside the store.
- A failed write (duplicate key, old version, unknown key) rolls back, so the counter stays the same.
- The packages are `ExperimentKit.EntityFrameworkCore.PostgreSql`
  (`Npgsql.EntityFrameworkCore.PostgreSQL` 8.0.10 / 10.0.0) and `ExperimentKit.EntityFrameworkCore.SqlServer`
  (`Microsoft.EntityFrameworkCore.SqlServer` 8.0.11 / 10.0.15). Each is the lowest patch of its major
  that passes NuGetAudit with all transitive packages (probed one patch at a time): SQL Server 8.0.10
  brings `Azure.Identity`, `Microsoft.Identity.Client` and `System.Formats.Asn1` with known
  vulnerabilities, and 10.0.0 to 10.0.14 bring `System.Security.Cryptography.Pkcs` 9.0.x with known
  vulnerabilities; Npgsql provider 8.0.8 and lower bring `Microsoft.Extensions.Caching.Memory` 8.0.0
  and an old `Npgsql`. Each depends on the core EF package at the exact version (ADR-0008).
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
- The delete verify (the row is gone) cannot tell its own delete from the delete of another writer. The end
  state is the same.
- A write that fails a check still takes the counter lock for a short time before it rolls back.
- A new provider needs migrations, a design-time branch and a Testcontainers test project.
