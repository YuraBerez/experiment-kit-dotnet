# Changelog

All notable changes are listed here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/).

## [Unreleased]

## [1.1.0] - 2026-12-30

Support for AdminKit 2.x. No change to the public API, the wire and storage contracts or the floor of any
dependency range.

### Changed

- `ExperimentKit.AdminKit` supports AdminKit 2.x: the `AdminKit` range is now `[1.2.0, 3.0.0)` (it was
  `[1.2.0, 2.0.0)`). The floor does not change, so a host on AdminKit 1.x needs no update. The module
  uses no API that AdminKit 2.0 renames or removes. A host that moves to AdminKit 2.0 follows the AdminKit
  upgrade guide (`UseNpgsql` of the AdminKit options is now `UsePostgreSql`). The public API does not change.
- The AdminKit guide, the README and the packed-host browser test use `UsePostgreSql` for AdminKit 2.x. CI tests
  the floor and the newest version of AdminKit 1.x and 2.x. The public API does not change.

## [1.0.0] - 2026-12-29

First stable release. From 1.0.0 the public API, the wire and storage contracts and the dependency
ranges follow the [1.x compatibility policy](docs/adr/0010-1x-compatibility-policy.md) (ADR-0010).
Version 0.4.0 was skipped: its only change, the breaking entry below, ships in 1.0.0. To upgrade from 0.3.0,
read the [upgrade guide](docs/guides/upgrade-to-1.0.md). The `### Breaking` list ends here: a 1.x
release has no `### Breaking` section.

### Breaking

- `IExperimentManager` has a new member, `RemoveSubjectAsync`. A class that implements the interface
  (a test double, for example) must add it. ADR-0010 allows this at the 1.0.0 boundary only, and does
  not allow it after 1.0.0. The default `ExperimentManager` of the package is not affected.

### Added

- `IExperimentManager.RemoveSubjectAsync(subjectId)` erases one subject: it removes the subject ID from
  the forced variants of every experiment, in every status, with no expected version. The call is
  idempotent and returns the keys of the changed experiments. The new default interface member
  `IExperimentStore.RemoveSubjectAsync(subjectId, now)` does the work. The in-memory store and the EF Core
  store (all three providers) override it and are atomic. A custom store still compiles and uses a default
  that changes one experiment at a time. When that default fails after it changed some experiments, it
  throws `SubjectRemovalIncompleteException` (new, with `ChangedKeys`), and the manager still does the log, the
  snapshot refresh and the hook for the changed experiments. No schema change. The public API adds `RemoveSubjectAsync` on the manager and the store, and the new exception type.
- Docs: the guide "Privacy and erasure" (what is stored for a subject, the other places where a subject ID can appear, the erasure route, what the host
  owns, AdminKit audit entries) and `docs/privacy-review-1x.md` (the security and privacy review before 1.0). The public API does not change.

- Contract tests for the 1.x policy of ADR-0010: a golden file of the assignments (four experiments, 505
  subjects, the buckets, the reason, the variant and the deduplication key, with its SHA-256 pinned, and a
  store round trip that keeps the variant order); a schema snapshot of each EF Core provider; a test of the
  `key:epoch:variantKey:subjectId` format of `DeduplicationKey`; a check that each public enum says that more
  values can be added; a test of the default members and the test doubles of the host interfaces; and a
  check of the `CHANGELOG.md` markers. The public API does not change.

### Changed

- Requires AdminKit 1.2.0 or later: `ExperimentKit.AdminKit` depends on `AdminKit` `[1.2.0, 2.0.0)` (was
  `[1.0.0, 2.0.0)`). The module pages use the AdminKit components `AdminTextField`, `AdminSelect<T>`,
  `AdminMultiSelect<T>`, `AdminNumericField<T>` and `AdminAlert` in place of direct MudBlazor tags. Alerts keep
  `role="status"` (and `role="alert"` for an error). The reason field no longer shows a character counter; its
  help text still states the limit. Fields and alerts now use the dense AdminKit style, so the pages look more compact
  than before. Each text field has an explicit maximum length (AdminKit 1.2.0 renders `maxlength="0"` when none is set).
  A host on AdminKit 1.0 or 1.1 stays on the
  previous `ExperimentKit.AdminKit` version. The public API does not change.
- CI: the `adminkit-compat` matrix reads the floor from the project file and the newest stable AdminKit 1.x
  version from NuGet (`scripts/adminkit-matrix.sh`), in place of a hand-kept list. The public API does not change.
- Docs: the getting started guide is rewritten for 1.0.0 (register, define an experiment, read the variant, log the exposure). New guides: the assignment and exposure contract (hash, assignment JSON, `ExposureEvent`, deduplication key) and the upgrade guide from 0.x to 1.0. The README shows version 1.0.0. ADR-0010 now names the hash purposes `allocation` and `variant`. The public API does not change.

## [0.3.0] - 2026-12-29

### Breaking

- `ExperimentKit.AdminKit` depends on `AdminKit` `[1.0.0, 2.0.0)` (was `[0.4.0, 2.0.0)`), because the editor
  uses the form components of AdminKit 1.0. A host on AdminKit 0.4 to 0.6 stays on `ExperimentKit.AdminKit`
  0.2.2. The public API does not change. This is a minor release, not a patch release.

### Added

- CI gate: the `test` job checks the merged line coverage against a minimum and against the committed
  baseline in `.quality/coverage-baseline` (at most 0.5 pp lower), with `scripts/check-coverage.sh`.

### Changed

- Docs: ADR-0010 states the compatibility policy of 1.x (public API, wire and storage contracts,
  dependency ranges, deprecation and CHANGELOG markers).
- `ExperimentKit.AdminKit`: the experiment editor is rebuilt on the AdminKit form components. The page has
  the sections General, Traffic, Variants, Targeting and Change note (`AdminFormSection`). Traffic and
  variant weights are typed in percent (two decimals) and stored as basis points; the page shows the
  total of the weights, a message when it is not 100 %, and a "Split evenly" button. Variant rows are
  aligned, with an icon button to remove a variant. A targeting rule is a card with a title, cards are
  joined by "or", and "Add rule" has its own line. The attribute, operator and value controls are
  `MudSelect` lists, and the operators show as text ("is one of"). The save bar (`AdminFormActions`) is
  sticky, gives the reason while Save is disabled, and shows a save error right above it. A form with
  unsaved changes asks before the admin leaves it. The details page shows a weight as "20 %" only.
- `ExperimentKit.AdminKit`: the list, the details page, the forced-variants page, the preview page and the
  user tab are rebuilt on the AdminKit components. A status is a chip with an icon and a text. Loading,
  error (with Retry) and empty states use `AdminStateView`; a filter with no match and an empty store give
  different texts. Tables use the AdminKit table style with row headers and become cards on a narrow
  screen. Every status action and every forced-variant write opens a confirm dialog with the reason field
  (it replaces the inline reason panel); Cancel and Esc write nothing, a write error shows in the dialog,
  and a success shows a toast. Row actions are icon buttons that name their row. The native selects of
  the preview page and of the forced-variant dialog are `MudSelect` lists, and Preview shows why it is
  disabled. The public API does not change.
- CI: the `adminkit-compat` job tests AdminKit 1.0.0 and 1.1.0; the packed-host browser test checks the
  editor layout, the weight message and the unsaved-changes dialog at 360 and 1280 pixels. It also checks
  every other page and dialog (borders, no native select, icon button size, no horizontal scroll).
- CI: the `upgrade-from-0.1.0` job upgrades a database with the 0.1.0 schema and data (SQLite, PostgreSQL,
  SQL Server) to the current migrations. The data stays and the assignments do not change (S-EF-6).
- Tests: the AdminKit page tests wait for the store, the navigation, the dialogs and the preview result by
  polling the condition, not by a bUnit `WaitForAssertion` (it re-checks only on a render). This removes a
  flaky failure on CI. The public API does not change.
- Tests: every assertion after a UI action in the AdminKit page tests now polls, so none races the render.

## [0.2.2] - 2026-12-26

### Fixed

- `ExperimentKit.AdminKit` works with AdminKit 1.x. The package now depends on `AdminKit`
  `[0.4.0, 2.0.0)` (0.2.1: `[0.4.0, 0.7.0)`), so a host on AdminKit 1.0 or 1.1 restores without
  `NU1608`. The module registers and its pages work on 1.0.0 and 1.1.0 (service tests and the
  packed-host browser test). The module code and the public API do not change.

### Changed

- CI: the AdminKit module is also tested against AdminKit 1.0.0 and 1.1.0 (`adminkit-compat` job).
- CI: a failed test is re-run once (`scripts/test-retry.sh`, xUnit on VSTest). A test that passes on
  the re-run is reported as flaky in the job summary and does not fail the job; a test that fails
  again fails the job. Only the failed tests are re-run. Test artifacts are kept for 7 days.

## [0.2.1] - 2026-12-14

### Fixed

- `ExperimentKit.AdminKit` works with AdminKit 0.6.0. The package now depends on `AdminKit`
  `[0.4.0, 0.7.0)` (0.2.0: `[0.4.0, 0.6.0)`), so a host on AdminKit 0.6.0 restores without `NU1608`.
  The module registers and its pages work on 0.6.0 (service tests and the packed-host browser test).
  The public API does not change.

### Changed

- CI: the AdminKit module is tested against AdminKit 0.4.0, 0.5.2 and 0.6.0 (`adminkit-compat` job).

## [0.2.0] - 2026-12-11

### Added

- `ExperimentKitAdminOptions.Attributes`: a catalog of targeting attributes for the AdminKit
  module (`TargetingAttributeDefinition`, `TargetingAttributeValue`, `TargetingAttributeKind`).
  The rule editor offers the catalog as a drop-down list with a "Custom..." entry, only the
  operators that are valid for the kind, and a list of the allowed values. A rule that names an
  attribute that is not in the catalog shows a warning. The preview page offers the same
  catalog. The catalog has `country`, `platform` and `appVersion` by default. Existing rules load
  and save as before. The evaluator, the stored definition and the client contract do not change
  (spec R-61e to R-61g).
- `AddExperimentKitAdmin` throws `InvalidOperationException` for a catalog with a duplicate or
  empty name, wrong allowed values or a value with a comma.

## [0.1.0] - 2026-12-10

First release.

### Added

- `ExperimentDefinition.From(Experiment)` builds an editable definition from a stored experiment,
  with the forced variants and the salt. `UpdateAsync` still replaces the forced variants with the
  ones in the definition, so start an edit from `From` to keep them (spec R-43a).
- `ExperimentKitAdminOptions.ResolveSubjectAsync` gets the `IServiceProvider` of the Blazor
  circuit scope as its second argument, so the callback can use scoped services of the host.
- `ClaimsSubjectResolver.BuildSubjectAsync(context, id, ct)` builds a subject for an ID that you
  chose, with the platform, app version and country headers and `EnrichSubject`. A custom resolver
  for anonymous devices calls it, so a guest gets the same attributes as a user.
- Host guides in `docs/guides/`: getting started (stores, migrations, all options), experiments,
  client integration (the assignments contract, `ETag`, exposures to an analytics tool, web, iOS
  and Flutter examples), server evaluation (exposure sink, cache delay, refresh, changed hook,
  push), anonymous users, the AdminKit module, bucketing outside .NET (Python, TypeScript, Java
  and PostgreSQL, checked against the test vectors) and troubleshooting. The README has a
  5-minute quick start.
- `ExperimentKit.AdminKit` (`net10.0`, AdminKit 0.4 or 0.5): the AdminKit module `experiments` with the pages
  list, create, edit (with the reassignment estimate before a save), details with the status
  actions and Apply now, forced variants and preview, the user tab "Experiments" (set or remove a
  forced variant), the permissions `experiments.read`, `experiments.edit`, `experiments.forced` and
  `experiments.lifecycle`, and an audit entry with a reason for each write.
  `AddExperimentKitAdmin` with `ExperimentKitAdminOptions.UserType` and `ResolveSubjectAsync` (with the `IServiceProvider` of the Blazor circuit scope). Tests: bUnit
  tests for the scenarios S-ADM-1 to S-ADM-16 and a Chromium test in a host that uses the packed packages
  (trait `Category=Docker`).
- `ExperimentKit.EntityFrameworkCore.PostgreSql` and `ExperimentKit.EntityFrameworkCore.SqlServer`:
  `UsePostgreSql(connectionString)`, `UseSqlServer(connectionString)` and the migrations. The shared
  store suite runs on both with Testcontainers (trait `Category=Docker`). ADR-0009. The design-time
  host picks the provider by an argument, and CI checks pending model changes for each provider.
- `ExperimentKit.EntityFrameworkCore`: `ExperimentKitDbContext`, `EntityFrameworkExperimentStore`
  (optimistic concurrency on `version`, change counter), `UseEntityFrameworkCore` and
  `MigrateExperimentKitAsync` (own history table `experimentkit_migrations_history`).
- `ExperimentKit.EntityFrameworkCore.Sqlite`: `UseSqlite(connectionString)` and the migrations
  (times as integer microseconds). The shared store suite runs on SQLite. ADR-0008, `dotnet-ef`
  tool manifest and a CI check for pending model changes.
- Spec: forced variants from the user page of the AdminKit module, Apply now, the assignments
  tag (`ETag`, `304`), refresh on demand and the changed hook (requirements R-31a, R-45, R-46b,
  R-52a to R-52d, R-55a, R-55b, R-61a to R-61d).
- Repository scaffold: build settings, analyzers, public API tracking, CI (lint, test, content
  check, security, CodeQL), release workflow and Dependabot.
- v1 specification, architecture, ADRs 0001 to 0007 and the v1 plan. Assignment uses
  MurmurHash3 x86 32-bit buckets; the client sends exposures to the analytics tool; the
  deduplication key has the experiment epoch.
- Core model: `Experiment`, `ExperimentDefinition`, `Variant`, `ExperimentStatus`,
  `TargetingRule`, `TargetingCondition`, `TargetingOperator`, `ExperimentSubject`,
  `ExperimentAssignment` and `AssignmentReason`.
- Own MurmurHash3 x86 32-bit implementation, tested against the published reference vectors, and
  `BucketHasher.GetBucket` with the spec test vectors (ADR-0003).
- `ExperimentAssigner.Assign`: the pure assignment steps (forced variant, status, targeting,
  traffic, variant bucket) with independent allocation and variant buckets.
- Targeting rules (OR between rules, AND between conditions; a missing attribute does not match)
  and version and number operators.
- `ReassignmentEstimator.Estimate`: the moved, leaving and entering shares of a change.
- Definition validation with all errors in one `ExperimentValidationException`
  (`ExperimentValidationError` with the field path), and the base `ExperimentKitException`.
- `IExperimentStore` (the storage port) and `InMemoryExperimentStore`, with a shared abstract
  store test suite in the test library `ExperimentKit.Testing` (not packed).
- `IExperimentManager`: create, get, list, update, start, pause, resume, stop, delete a draft,
  forced variants, reshuffle, preview (`ExperimentPreview` with the buckets) and
  `EstimateReassignment`. The exceptions `ExperimentNotFoundException`,
  `ExperimentConcurrencyException`, `InvalidExperimentStateException` and
  `DuplicateExperimentKeyException`.
- Registration: `AddExperimentKit`, `ExperimentKitBuilder`, `ExperimentKitOptions` (validated at
  start) and `UseInMemoryStore`.
- `IExperimentEvaluator`: `EvaluateAsync` (with `EvaluationOptions.TrackExposure`),
  `EvaluateAllAsync` and `TrackExposureAsync`. Evaluation reads an in-memory snapshot and never
  throws for a store problem (reason `Unavailable`).
- Snapshot cache with a background change-token check after `ChangeCheckInterval`, single
  flight, and `IExperimentSnapshotRefresher.RefreshAsync` for a refresh on demand.
- Exposures on the server path: `IExposureSink`, `ExposureEvent`, `NullExposureSink`,
  `AddExposureSink<TSink>()` and the optional `AddExposureDeduplication()`.
- Every management write refreshes the snapshot of its own process before it returns, and then
  calls the optional changed hook `IAssignmentsChangedNotifier` (`AssignmentsChangedEvent`,
  `AssignmentsChangeKind`, `AddAssignmentsChangedNotifier<TNotifier>()`).
- `IExperimentManager.ApplyNowAsync` (a version bump that calls the hook with `AppliedNow`) and
  `PreviewAllAsync` (the previews of all experiments that are not stopped, for operators).
  `ExperimentPreview` has the `Experiment` too, so an operator page can show its status and use
  its version.
- Meter `ExperimentKit` with the counters `experimentkit.evaluations` and
  `experimentkit.exposures` (an unknown key has the tag `experiment=unknown`), and the log events
  7001 to 7006.
- `ExperimentKit.AspNetCore`: `MapExperimentKit(prefix)` with `GET assignments` (an `ETag` that is a
  hash of the body, `If-None-Match` gives `304`), `GET assignments/{key}` and the optional
  `POST exposures`. The group requires authorization and sends `Cache-Control: no-store`.
  `ISubjectResolver`, `ClaimsSubjectResolver` (no built-in anonymous resolver),
  `ExperimentKitEndpointOptions` (client-reported platform and version headers, trusted country
  header, `EnrichSubject`) and `ExperimentSubjectBuilder`. The wire format is fixed by golden
  JSON files. The package needs the core package at the exact same version.

### Changed

- The EF Core store takes the change counter row first in each write and no longer uses the
  `Serializable` isolation level, so parallel writes do not deadlock on SQL Server and do not fail
  with a serialization error on PostgreSQL (ADR-0009). Each write runs in the execution strategy and the SQL Server and PostgreSQL providers retry a transient error. The mapper writes times in UTC.

[Unreleased]: https://github.com/YuraBerez/experiment-kit-dotnet/compare/v1.1.0...HEAD
[1.1.0]: https://github.com/YuraBerez/experiment-kit-dotnet/compare/v1.0.0...v1.1.0
[1.0.0]: https://github.com/YuraBerez/experiment-kit-dotnet/compare/v0.3.0...v1.0.0
[0.3.0]: https://github.com/YuraBerez/experiment-kit-dotnet/compare/v0.2.2...v0.3.0
[0.2.2]: https://github.com/YuraBerez/experiment-kit-dotnet/compare/v0.2.1...v0.2.2
[0.2.1]: https://github.com/YuraBerez/experiment-kit-dotnet/compare/v0.2.0...v0.2.1
[0.2.0]: https://github.com/YuraBerez/experiment-kit-dotnet/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/YuraBerez/experiment-kit-dotnet/releases/tag/v0.1.0
