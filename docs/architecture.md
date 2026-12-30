# Architecture

Status: ACCEPTED (owner decisions of 2026-12-10). Requirements and scenarios: [spec.md](spec.md). Decisions:
[adr/](adr/README.md).

## Packages and dependencies

```text
ExperimentKit.AdminKit (net10.0) ──► AdminKit
        │
        ▼
ExperimentKit.AspNetCore ──────────► ExperimentKit ◄── ExperimentKit.EntityFrameworkCore
                                                              ▲
                     ExperimentKit.EntityFrameworkCore.PostgreSql / .SqlServer / .Sqlite
```

- `ExperimentKit` has no dependency on ASP.NET Core or EF Core (ADR-0001).
- A host that only evaluates experiments from code uses `ExperimentKit` with the in-memory store.
- `ExperimentKit.AdminKit` depends on `ExperimentKit` only. It does not depend on the EF Core
  packages, so it works with any `IExperimentStore`.

## Core model (`ExperimentKit`)

| Type | Kind | Purpose |
|---|---|---|
| `Experiment` | sealed record | The definition and state (spec R-1). Immutable. |
| `ExperimentStatus` | enum | `Draft`, `Running`, `Paused`, `Stopped`. |
| `Variant` | sealed record | `Key`, `WeightBasisPoints`, `Payload` (JSON string or null). |
| `TargetingRule` | sealed record | A list of `TargetingCondition` (AND). |
| `TargetingCondition` | sealed record | `Attribute`, `TargetingOperator`, `Values`. |
| `TargetingOperator` | enum | Spec R-24. |
| `ExperimentSubject` | sealed record | `Id`, `Country`, `Platform`, `AppVersion`, `Attributes`. |
| `ExperimentAssignment` | sealed record | Spec R-33. |
| `AssignmentReason` | enum | `NotFound`, `Forced`, `NotRunning`, `NotTargeted`, `NotInTraffic`, `Assigned`, `Unavailable`. |
| `ExposureEvent` | sealed record | Spec R-38. |
| `ExperimentDefinition` | sealed record | The input of create and update (no state fields). `From(Experiment)` builds an editable copy, forced variants included (R-43a). |
| `ExperimentValidationError` | sealed record | `Field` (path, for example `Variants[1].Key`) and `Message` of one validation error. |
| `ExperimentPreview` | sealed record | Result of `IExperimentManager.PreviewAsync` and `PreviewAllAsync`: the `Experiment`, the `ExperimentAssignment` and the allocation and variant buckets. |

## Core services

| Type | Lifetime | Purpose |
|---|---|---|
| `BucketHasher` | static | `GetBucket(salt, key, purpose, subjectId)` (ADR-0003). Public, so a host can check a bucket. |
| `ReassignmentEstimator` | static | `Estimate(before, after)`: moved, leaving and entering shares (spec R-46a). Public, because the AdminKit module uses it. |
| `MurmurHash3` | static, internal | `Hash32(ReadOnlySpan<byte>, uint seed)`: own MurmurHash3 x86 32-bit (ADR-0003). |
| `ExperimentAssigner` | static | `Assign(Experiment, ExperimentSubject)`: the pure steps of spec R-32 for a known experiment: the `Stopped` part of step 1 (`NotFound`, also for a forced subject), then steps 2 to 6. No I/O. The caller handles only a missing key. |
| `TargetingEvaluator` | internal | Matches rules and conditions (spec R-21 to R-27). |
| `ExperimentValidator` | internal | All checks of spec R-2 to R-9, R-13, R-28, R-29. Gives all errors. The status rule of R-14 (reshuffle only in `Draft` and `Paused`) is a state check of the manager (`InvalidExperimentStateException`). |
| `AppVersion` | internal | Parses and compares a version of 1 to 4 numeric parts (spec R-25). |
| `IExperimentEvaluator` | singleton | `EvaluateAsync`, `EvaluateAllAsync`, `TrackExposureAsync`. Uses the snapshot cache. |
| `IExperimentManager` | scoped | Management operations (spec R-43), including `ApplyNowAsync` and `PreviewAllAsync`. Validates, writes through the store, refreshes the snapshot of its own process (spec R-45), then calls the optional changed hook. |
| `ExperimentSnapshotCache` | singleton, internal | The snapshot and the change-token check (ADR-0007). |
| `IExperimentSnapshotRefresher` | singleton | `RefreshAsync`: a check that ignores the interval (spec R-52c). Public, so a host can call it from its own broadcast. `ExperimentSnapshotCache` implements it. |
| `IAssignmentsChangedNotifier` | host-defined | Optional hook after each successful write, in the writer process only (spec R-52d). Default: none. |
| `IExperimentStore` | scoped | Port to the storage. Implemented by the in-memory store and the EF Core store. |
| `IExposureSink` | host-defined, singleton | Optional port to the analytics tool (server path). Default: `NullExposureSink`. |
| `ExperimentKitMetrics` | singleton, internal | The meter `ExperimentKit` of one service provider and its two counters (spec R-66). |
| `DeduplicatingExposureSink` | singleton, internal | Optional decorator (spec R-42). |

The evaluator is a singleton, and the store is scoped (an EF Core context is scoped). The cache
makes its own scope (`IServiceScopeFactory`) for each check and load.

When the first load from an evaluation fails, evaluations give `Unavailable`, event 7004 is
logged, and the next load is after `ChangeCheckInterval`, so a store that is down does not get one
load for each request (spec R-51). A forced check (the refresh after a manager write, or
`RefreshAsync`) that fails logs 7002 or 7003, also when no snapshot exists yet, and marks the
snapshot as due, so the next evaluation starts a check at once (spec R-45). Data that the snapshot
cannot use (a null list or token, a null or duplicate key) is a failed check. Each check completes
and frees the single flight, also when it throws, so no evaluation and no refresh waits forever.

### Store port

```csharp
public interface IExperimentStore
{
    Task<IReadOnlyList<Experiment>> ListAsync(ExperimentStatus? status, CancellationToken ct);
    Task<Experiment?> GetAsync(string key, CancellationToken ct);
    Task<string> GetChangeTokenAsync(CancellationToken ct);
    Task InsertAsync(Experiment experiment, CancellationToken ct);
    Task UpdateAsync(Experiment experiment, int expectedVersion, CancellationToken ct);
    Task DeleteAsync(string key, int expectedVersion, CancellationToken ct);
}
```

The store saves and loads; it has no business rules. The manager makes all decisions (status
transitions, validation, version increment) and gives the store the new `Experiment`. A version
mismatch in the store gives `ExperimentConcurrencyException`; a duplicate key gives
`DuplicateExperimentKeyException`. A stopped experiment stays in the store, so its key cannot
be used again (spec R-2).

### Registration

```csharp
builder.Services.AddExperimentKit(options => options.ChangeCheckInterval = TimeSpan.FromSeconds(10))
    .UsePostgreSql(connectionString)          // or .UseInMemoryStore(seed)
    .AddExposureSink<AnalyticsExposureSink>()
    .AddAssignmentsChangedNotifier<DevicePushNotifier>()   // optional
    .AddExposureDeduplication()
    .AddEndpoints();                          // ExperimentKit.AspNetCore: options + subject resolver

app.MapExperimentKit("/experiments");         // requires authorization by default
```

`AddExperimentKit` returns `ExperimentKitBuilder`. The store, the sink and the optional packages
extend the builder. Without a store, the resolution of `IExperimentManager` fails with a clear
message, and evaluations give `Unavailable` (event 7004).

## Evaluation flow

```text
EvaluateAsync(key, subject)
  ├─ validate the arguments (ArgumentException)
  ├─ snapshot = cache.GetAsync()          first call: load; later: start a check if old, do not wait
  │     └─ no snapshot and the load fails → Unavailable
  ├─ experiment = snapshot[key]           missing → NotFound (the assigner handles Stopped)
  ├─ ExperimentAssigner.Assign(experiment, subject)
  │     Stopped → NotFound; forced → Forced; not Running → NotRunning; targeting → NotTargeted;
  │     allocation bucket ≥ traffic → NotInTraffic; else variant bucket → Assigned
  ├─ count the evaluation (meter)
  └─ if InExperiment and TrackExposure → sink.OnExposureAsync (exceptions logged, not thrown;
     the default sink does nothing)
```

## Change propagation and immediate apply

```text
operator writes (set/remove forced variant, edit, status, Apply now = version bump + hook)
  └─ manager: validate ─► store write (one commit) ─► cache.RefreshAsync (ignores the interval)
        ─► IAssignmentsChangedNotifier (optional, writer process only)

other process:  evaluation older than ChangeCheckInterval ─► background token check
        ─► token changed ─► load ─► new snapshot      (delay ≤ interval + g1 + load + g2, spec R-52b)
        host broadcast ─► IExperimentSnapshotRefresher.RefreshAsync ─► at once (spec R-52c)

client:  GET /assignments  (If-None-Match: "<tag>")
        ─► evaluate ─► tag = hash of the body ─► same tag → 304, else 200 with the new tag
```

The tag is computed from the response body, so the server stores nothing and a `304` is as fresh as
a `200`. A push to devices is not in the library (the hook is the extension point).

## Exposure paths

```text
Primary (client):  client ── GET /assignments ──► server (no exposure)
                   client shows variant ── exposure event (experiment, variant, reason,
                   deduplicationKey) ──► analytics tool
Optional (server): EvaluateAsync / GET /assignments/{key} / POST /exposures
                   ──► IExposureSink (host) ──► queue ──► analytics tool
```

The primary path needs no server code for exposures, and the event comes from the place where
the subject sees the variant. The server path is for a variant that the server shows, or for a
server copy of the events (spec R-36a, R-36b).

## Error handling

- Evaluation: never throws for data or store problems (spec R-35). The reason tells the host
  what happened.
- Management: exceptions that derive from `ExperimentKitException` (spec R-44). The AdminKit
  module shows them as form errors. The endpoints package does not expose management.
- Endpoints: problem details (`application/problem+json`) for `400` and `409`; the host's
  authorization gives `401` and `403`.

## EF Core storage

`ExperimentKitDbContext` (ADR-0005):

| Table | Columns |
|---|---|
| `experimentkit_experiments` | `id` (PK, int identity), `key` (unique, 64), `name` (200), `description` (2000, null), `status` (int), `salt` (32), `epoch` (int), `traffic_bp` (int), `targeting` (text JSON), `forced_variants` (text JSON), `version` (int, concurrency token), `write_id` (guid, new at each insert and update; the store reads it back to verify a write after a lost commit reply), `created_at`, `updated_at`, `started_at` (null), `stopped_at` (null) |
| `experimentkit_changes` | `id` (PK, always 1), `counter` (bigint). Each write increments it in its transaction. |
| `experimentkit_variants` | `experiment_id` (FK, cascade), `position` (int), `key` (64), `weight_bp` (int), `payload` (text, null); PK (`experiment_id`, `position`); unique (`experiment_id`, `key`) |

- The migration history is in `experimentkit_migrations_history`, not in the history table of
  the host (spec R-53).
- Times are UTC `DateTimeOffset`. SQLite stores them as integer microseconds since the Unix epoch
  through a value converter (ADR-0008). PostgreSQL stores `timestamptz` (microseconds) and SQL Server
  `datetimeoffset`. The mapper converts each time to UTC before the write.
- Provider packages: `.Sqlite`, `.PostgreSql` (Npgsql) and `.SqlServer` (SQL Server 2019 and later,
  Azure SQL Database). Each has its own `Migrations/` and depends on the core EF package at the
  exact version. The design-time host picks the provider by the first argument after `--`.
- Forced variants are a JSON map in the experiment row, because there are 1000 or fewer and the
  evaluator always needs all of them with the experiment.
- One management operation is one transaction. Reads use `AsNoTracking` and load the
  variants with the experiment (one query with a join, `AsSplitQuery` not needed for 20 rows).
- Change token: the `experimentkit_changes` counter, then `COUNT(*)`, `SUM(version)` and
  `MAX(updated_at)` of `experimentkit_experiments`, joined with `.` into one string (ADR-0008).
- Each write is one transaction (one commit) at the default isolation level of the provider. The first statement of a write increments the row of `experimentkit_changes`. A parallel
  writer waits there, so writers run one after the other and take their locks in one order: change
  counter, the experiment row, the variant rows (ADR-0009; the list query reads in the same order). No range lock and no `Serializable` level, so
  there is no deadlock between writers on SQL Server and no serialization failure on PostgreSQL.
  The store then loads the row and compares the version. The `UPDATE` has `WHERE version = <loaded
  version>`; no row changed gives `ExperimentConcurrencyException`. A duplicate key is found by a
  check in the transaction (and by the unique index as a second guard). A failed write rolls back,
  so the counter does not change. The whole write runs in the EF Core execution strategy
  (`ExecuteInTransactionAsync` with a verify check). The SQL Server and PostgreSQL providers enable retry
  on a transient error, and a write that committed before a lost reply is a success (ADR-0009).
- Host API: `UseSqlite`, `UsePostgreSql` or `UseSqlServer` (`(connectionString)`, provider package) calls `UseEntityFrameworkCore(configure)`
  (core EF package), which registers the context factory and the store as singletons.
  `IServiceProvider.MigrateExperimentKitAsync()` applies the migrations.
- Migrations are made with `tools/ExperimentKit.MigrationsHost` (ADR-0008).

## ASP.NET Core endpoints

| Method and path | Result | Exposure |
|---|---|---|
| `GET {prefix}/assignments` | `200 { "assignments": [ { "experiment", "variant", "payload", "reason", "deduplicationKey" } ] }` with an `ETag` header; `304` when `If-None-Match` matches (spec R-55a, R-55b) | no (the client sends it) |
| `GET {prefix}/assignments/{key}?track=` | `200 { "experiment", "variant", "payload", "reason", "inExperiment", "deduplicationKey" }` | yes, unless `track=false` |
| `POST {prefix}/exposures` (optional: `MapExposureEndpoint`) | `204`; `409` problem details; `400` for a body that is not valid | yes, if the variant is the same |

Each response has `Cache-Control: no-store`. A `400` response is `application/problem+json`.
`payload` is written as raw JSON, not as a string. The golden JSON files of the tests fix the
wire format (spec R-60). The group has `RequireAuthorization()` by default (spec R-56).

### Subject trust

| Source | Attributes | Can the client set it? |
|---|---|---|
| Claims of the authenticated user | subject ID | No |
| `PlatformHeader`, `AppVersionHeader` (defaults `X-Client-Platform`, `X-Client-Version`) | `platform`, `appVersion` | Yes (client-reported) |
| `TrustedCountryHeader` (default: none) | `country` | No, if the host's proxy writes the header and removes it from client requests |
| `EnrichSubject` callback | `country`, custom attributes | No |
| Host `ISubjectResolver` for anonymous calls | subject ID and any attribute | Depends on the host. A client-chosen ID lets the client choose its variant (spec R-57a). |

### Registration

```csharp
builder.Services.AddExperimentKit().UseInMemoryStore()
    .AddEndpoints(o => o.TrustedCountryHeader = "X-Geo-Country");   // options + ClaimsSubjectResolver
    // .AddSubjectResolver<DeviceTokenResolver>()                    // replaces the default resolver
app.MapExperimentKit("/experiments");                                // RequireAuthorization() by default
// app.MapExperimentKit().AllowAnonymous();                          // only with a host resolver
```

The handlers only bind, call `IExperimentEvaluator` and write the body. The body is written with
`Utf8JsonWriter`, so the property order and the raw payload are exact. The tag is the first 16 bytes
of the SHA-256 of the body in base64url, in quotes.

The library ships no anonymous resolver. With `AllowAnonymous()` and the default resolver, an
anonymous call gets `400`.

## AdminKit module

- Module ID `experiments`. The package `ExperimentKit.AdminKit` is a Razor class library for `net10.0`. It
  depends on `AdminKit` 1.x and 2.x (`[1.2.0, 3.0.0)`; ADR-0001) and on `ExperimentKit` at the same exact version. The
  host calls `AddExperimentKitAdmin(o => ...)` on the AdminKit builder, after `AddExperimentKit` and a store.
- Options (`ExperimentKitAdminOptions`): `UserType` (the user type that gets the tab; the module passes it
  to `AddUserTab`, so AdminKit hides the tab for another type, spec R-61a) and `ResolveSubjectAsync`
  (spec R-61c; the callback gets the `IServiceProvider` of the Blazor circuit scope) and `Attributes` (the
  catalog of targeting attributes for the rule editor and the preview page, spec R-61e to R-61g). The catalog
  types are `TargetingAttributeDefinition`, `TargetingAttributeValue` and `TargetingAttributeKind`. The catalog
  changes only the pages: the evaluator, the stored definition and the client contract do not read it.
  `AddExperimentKitAdmin` checks it and throws `InvalidOperationException` for a wrong entry.
- Permissions: `experiments.read` (Admin and Manager), `experiments.edit` (Admin), `experiments.forced`
  (sensitive, no role) and `experiments.lifecycle` (sensitive, no role). Every routable page has
  `[AdminPermission]`.
- Routes (all under `/experiments`, relative to the AdminKit prefix): `/experiments` (list),
  `/experiments/new`, `/experiments/edit/{key}` (edit permission), `/experiments/view/{key}` (details),
  `/experiments/forced/{key}` and `/experiments/preview` (read permission). The fixed segment before the key
  keeps a key such as `new` from clashing with a route.
- Menu: group `experiments` with the items List and Preview. User tab: `ExperimentsUserTab` (spec R-61a to R-61c).
- Services (internal, scoped): `ExperimentReadService` (every read checks `experiments.read`),
  `ExperimentAdminService` (create, update, status actions, Apply now) and `ForcedVariantService` (set and
  remove a forced variant). AdminKit 0.4 actions cannot target an experiment, so the writes are dialogs
  that call these services (spec R-63). A service checks the permission with
  `IAdminAuthorization.EnsurePermissionAsync`, checks the reason, then writes the audit entries around the
  manager call with `IAdminAuditLog.WriteAroundAsync` (the manager commits outside the AdminKit
  transaction). The audit action names are `experiments.create`, `.update`, `.start`, `.pause`, `.resume`,
  `.stop`, `.reshuffle`, `.delete`, `.apply_now`, `.forced.set` and `.forced.remove`; the target is the experiment key.
- The pages are public Razor components, because the AdminKit router needs public types (AdminKit
  ADR-0010). They are marked `EditorBrowsable(Never)`; they are not a contract. The contract is the module
  ID, the permission names, the audit action names and the routes.
- Apply now shows only when an `IAssignmentsChangedNotifier` is registered
  (`IServiceProviderIsService`, spec R-61d).
- Strings: `Resources/ExperimentsStrings.resx` (English). AdminKit reads module text from the resources of the
  module assembly, so a translation is a new `ExperimentsStrings.<culture>.resx` file in this package, not a file
  of the host. The module sets `ResourceLocation("Resources")`, so the host option `ResourcesPath` does not move
  the lookup. A test checks that every key that the code uses is in the file.
- Style: the module ships no stylesheet and no script. It uses the AdminKit field and alert components
  (`AdminTextField`, `AdminSelect<T>`, `AdminMultiSelect<T>`, `AdminNumericField<T>`, `AdminAlert`) and MudBlazor
  layout and text components, like the other AdminKit modules.

## Logging

| Event ID | Level | Message |
|---|---|---|
| 7001 | Warning | The exposure sink failed. |
| 7002 | Warning | The change-token check failed. The old snapshot stays. |
| 7003 | Warning | The snapshot load failed. The old snapshot stays. |
| 7004 | Error | The first snapshot load failed. Evaluations give `Unavailable`. |
| 7005 | Information | A new snapshot is active (experiment count, token). |
| 7006 | Warning | The assignments changed hook failed. The write stays successful. |
| 7010 | Information | An experiment changed status (key, from, to). |
| 7011 | Information | An experiment changed (key, version). |

Logs never contain a variant payload. A subject ID is logged only at Debug level.

## Test strategy

- Unit tests (`ExperimentKit.Tests`): every scenario of spec sections 5.1 to 5.8, with a fake
  `TimeProvider` and the in-memory store. The MurmurHash3 reference vectors and the bucket test
  vectors run on every target framework and operating system (the release workflow).
- Store tests: one abstract test suite for `IExperimentStore`, run on the in-memory store, SQLite,
  PostgreSQL and SQL Server (spec S-EF-1). The PostgreSQL and SQL Server tests have the trait
  `Category=Docker`.
- Endpoint tests: `WebApplicationFactory` with a test authentication handler.
- AdminKit tests (`ExperimentKit.AdminKit.Tests`): bUnit tests of the pages and the user tab and tests of
  the services, over the real manager and the in-memory store, with a fake authorization and a recording
  audit log. `ExperimentKit.AdminKit.Browser.Tests` packs the two packages, builds an AdminKit host from the
  packed `.nupkg` files (AdminKit 2.0.0 from nuget.org by default, or another version by an environment variable; PostgreSQL in Testcontainers), signs in with Chromium and
  checks each page (stylesheets load, controls have a border or a background, no horizontal scroll at 360 and
  1280 px), the user tab and the forced-variants page. It has the trait `Category=Docker`.
