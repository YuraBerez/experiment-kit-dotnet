# ExperimentKit v1 specification

Status: ACCEPTED (owner decisions of 2026-12-10)

This document gives the requirements of ExperimentKit v1 and the scenarios that the tests must
prove. Each scenario has a number (`S-<area>-<n>`). A test that proves a scenario has the
scenario number in its name or in a comment, so a reviewer can find it. Section 6 maps each
requirement to its scenarios, and [plans/v1.md](plans/v1.md) maps each scenario to a pull
request.

Architecture: [architecture.md](architecture.md). Decisions: [adr/](adr/README.md).

## 1. Purpose

ExperimentKit runs A/B experiments in an ASP.NET Core host. It does these things:

- It keeps experiment definitions: variants, weights, traffic, targeting and status.
- It gives each subject (a user or a device) a variant. The same subject gets the same variant
  each time, with no stored assignment.
- It gives the client the data to send an exposure to the analytics tool of the host.
- It lets an operator change experiments at run time, without a deploy.

ExperimentKit does not calculate results. The analytics tool of the host joins exposures with
its own events and calculates the metrics.

## 2. Packages

| Package | Targets | Contents |
|---|---|---|
| `ExperimentKit` | `net8.0`, `net10.0` | Model, validation, assignment, targeting, reassignment estimate, evaluator, management service, cache, store and exposure abstractions, in-memory store, DI registration |
| `ExperimentKit.AspNetCore` | `net8.0`, `net10.0` | Client endpoints (assignments, exposures) and the subject resolver |
| `ExperimentKit.EntityFrameworkCore` | `net8.0`, `net10.0` | `ExperimentKitDbContext` and the EF Core store (provider-neutral) |
| `ExperimentKit.EntityFrameworkCore.PostgreSql` | `net8.0`, `net10.0` | PostgreSQL registration and migrations |
| `ExperimentKit.EntityFrameworkCore.SqlServer` | `net8.0`, `net10.0` | SQL Server registration and migrations |
| `ExperimentKit.EntityFrameworkCore.Sqlite` | `net8.0`, `net10.0` | SQLite registration and migrations |
| `ExperimentKit.AdminKit` | `net10.0` | An AdminKit module to manage experiments (AdminKit 1.2 or later, 1.x and 2.x, which targets `net10.0` only) |

## 3. Terms

| Term | Meaning |
|---|---|
| Experiment | A test with a key, two or more variants, a status, traffic and targeting. |
| Experiment key | The stable ID of an experiment, for example `checkout-button-color`. It does not change after the create operation. |
| Variant | One option of an experiment, with a key, a weight and an optional JSON payload. |
| Weight | The part of the traffic that a variant gets, in basis points (1 bp = 0.01 %). The weights of an experiment add up to 10000. |
| Traffic | The part of the targeted subjects that enter the experiment, in basis points (0 to 10000). |
| Subject | The unit that gets a variant: a user ID or a device ID, with attributes. |
| Bucket | A number from 0 to 9999 that the hash gives for a subject. |
| Salt | A random string of the experiment. It goes into the hash. A new salt gives all subjects a new bucket. |
| Epoch | A number of the experiment that starts at 1 and increments at each reshuffle (new salt). |
| Targeting | Rules on subject attributes. Only a subject that matches the rules can enter the experiment. |
| Forced variant | A variant that an operator sets for one subject ID, for QA and support. |
| Apply now | An operator action that bumps the `Version` of an experiment and calls the changed hook (`AppliedNow`), so that a host broadcast can bring all processes up to date at once (R-52a). Alone, it does not make other processes faster. |
| Exposure | The event "subject X saw variant Y of experiment Z". |
| Assignment | The result of an evaluation: the variant (or none) and the reason. |
| Trusted attribute | A subject attribute that the host sets on the server. The client cannot change it. |
| Client-reported attribute | A subject attribute that comes from the request. The client can set any value. |

## 4. Requirements

### 4.1 Experiment definition

- R-1. An experiment has: `Key`, `Name`, `Description` (optional), `Status`, `Salt`, `Epoch`,
  `TrafficBasisPoints`, `Variants`, `Targeting`, `ForcedVariants`, `Version`, `CreatedAt`,
  `UpdatedAt`, `StartedAt` (optional), `StoppedAt` (optional).
- R-2. `Key` matches `^[a-z0-9][a-z0-9._-]{0,63}$`. Keys are unique. A key of a deleted draft can
  be used again. A key of a stopped experiment cannot be used again.
- R-3. `Name` has 1 to 200 characters. `Description` has 0 to 2000 characters.
- R-4. An experiment has 2 to 20 variants. A variant key matches `^[a-z0-9][a-z0-9._-]{0,63}$`
  and is unique in the experiment. The order of the variants is part of the definition.
- R-5. A variant weight is an integer from 0 to 10000. The weights add up to exactly 10000.
- R-6. A variant payload is optional. If it is set, it is a valid JSON value of 8192 UTF-8 bytes
  or fewer. The library does not read the payload; it gives it to the client.
- R-7. `TrafficBasisPoints` is an integer from 0 to 10000.
- R-8. `Salt` matches `^[A-Za-z0-9]{8,32}$`. The create operation makes a random salt of 16
  hexadecimal characters when the caller does not give one. `Epoch` is 1 after the create
  operation.
- R-9. The library rejects a definition that breaks R-2 to R-8. It gives all errors in one
  exception (`ExperimentValidationException`), not only the first error.

### 4.2 Status and lifecycle

- R-10. The status is one of `Draft`, `Running`, `Paused`, `Stopped`.
- R-11. Permitted transitions: `Draft → Running` (start), `Running → Paused` (pause),
  `Paused → Running` (resume), `Running → Stopped` and `Paused → Stopped` (stop). `Stopped` is
  final. Any other transition gives `InvalidExperimentStateException`.
- R-12. Only a `Draft` experiment can be deleted.
- R-13. After the first start, the variant keys, the variant order and the experiment key cannot
  change. Weights, traffic, targeting, payloads, name, description and forced variants can
  change in `Running` and `Paused`.
- R-14. The salt can change only in `Draft` and `Paused` (a reshuffle). A reshuffle gives all
  subjects new buckets and increments `Epoch` by 1.
- R-15. Each change increments `Version`. A change with an old expected version gives
  `ExperimentConcurrencyException` and changes nothing.

### 4.3 Assignment

- R-16. Assignment is a pure function of the experiment definition and the subject. It stores
  nothing (ADR-0004).
- R-17. The bucket of a subject is:
  `MurmurHash3_x86_32(UTF8(salt + ":" + key + ":" + purpose + ":" + subjectId), seed: 0) mod 10000`.
  The hash is the unsigned 32-bit result. `purpose` is `allocation` for the traffic check and
  `variant` for the variant choice (ADR-0003). The subject ID is used byte for byte: no trim, no
  case change, no Unicode normalization.
- R-17a. The core package has its own MurmurHash3 x86 32-bit implementation (no package
  dependency). Its tests include the published reference vectors of the algorithm (ADR-0003).
- R-18. A subject is in the traffic when its `allocation` bucket is less than
  `TrafficBasisPoints`.
- R-19. The variant is the first variant, in definition order, for which the `variant` bucket is
  less than the sum of the weights of that variant and all variants before it. A variant with
  weight 0 gets no subject.
- R-20. The library ships these test vectors. Every implementation of R-17, in any language,
  must give them:

  | Hash input (UTF-8) | MurmurHash3 (hex) | Bucket |
  |---|---|---|
  | `a1b2c3d4e5f60708:checkout-button-color:allocation:user-42` | `0d5baa86` | 1238 |
  | `a1b2c3d4e5f60708:checkout-button-color:variant:user-42` | `c873ef52` | 1106 |
  | `a1b2c3d4e5f60708:checkout-button-color:allocation:user-43` | `431268e6` | 9974 |
  | `a1b2c3d4e5f60708:checkout-button-color:variant:user-43` | `2045a115` | 4133 |
  | `a1b2c3d4e5f60708:checkout-button-color:variant:Ölga-ü` | `dc066c47` | 8455 |
  | `x:onboarding-flow:variant:00000000-0000-0000-0000-000000000001` | `6e52d033` | 1011 |

  The salt `x` in the last row is shorter than R-8 permits. The hash function accepts it; only
  the validation of a definition rejects it.

### 4.4 Targeting

- R-21. `Targeting` is a list of rules. A subject matches when the list is empty or when one or
  more rules match (OR). A rule matches when all of its conditions match (AND).
- R-22. A condition has an `Attribute`, an `Operator` and a list of `Values`.
- R-23. Built-in attributes: `country` (ISO 3166-1 alpha-2, compared without case), `platform`
  (compared without case, for example `ios`, `android`, `web`) and `appVersion`. Any other
  attribute name is a custom attribute and comes from `ExperimentSubject.Attributes`. Section
  4.10 tells which attributes the client can set.
- R-24. Operators:

  | Operator | Values | Matches when |
  |---|---|---|
  | `In` | 1 to 500 | the attribute value is equal to one of the values |
  | `NotIn` | 1 to 500 | the attribute value is not equal to any of the values |
  | `VersionAtLeast` | 1 | the version is greater than or equal to the value |
  | `VersionBelow` | 1 | the version is less than the value |
  | `NumberAtLeast` | 1 | the number is greater than or equal to the value |
  | `NumberBelow` | 1 | the number is less than the value |
  | `Exists` | 0 | the subject has the attribute |
  | `NotExists` | 0 | the subject does not have the attribute |

- R-25. A version has 1 to 4 numeric parts that are separated by a dot (`2`, `2.1`, `2.1.0`,
  `2.1.0.7`). Missing parts are 0, so `2.1` is equal to `2.1.0`. A suffix that starts with `-` or
  `+` is ignored (`2.1.0-beta` is `2.1.0`). A version range is two conditions:
  `VersionAtLeast 2.0` and `VersionBelow 3.0`.
- R-26. Custom attribute values are strings. `In` and `NotIn` compare with ordinal comparison,
  without case. `NumberAtLeast` and `NumberBelow` parse the value as a decimal with the invariant
  culture.
- R-27. When the subject does not have the attribute, or the value cannot be parsed for the
  operator, the condition does not match. This includes `NotIn`. Only `NotExists` matches a
  missing attribute. An empty value is a missing attribute.
- R-28. The validation of a definition rejects an unknown operator, a wrong number of values, and
  a version or number value that cannot be parsed. It also rejects a condition with an empty
  attribute name. An experiment has 50 rules or fewer, and a rule has 20 conditions or fewer. A
  condition has 500 values or fewer (R-24).

### 4.5 Forced variants

- R-29. `ForcedVariants` maps a subject ID to a variant key of the experiment. An experiment has
  1000 forced variants or fewer. A subject ID in `ForcedVariants` has 1 to 256 characters, as in
  R-35.
- R-30. A forced variant applies in `Draft`, `Running` and `Paused`. It ignores the targeting and
  the traffic. It does not apply in `Stopped`.
- R-31. The reason of a forced assignment is `Forced`. Its exposure has the reason `Forced`, so
  the host can remove QA traffic from the analysis.
- R-31a. **Who manages forced variants.** An operator sets or removes a forced variant in three
  places: through `IExperimentManager` (R-43), on the forced-variants page of an experiment
  (R-61), and on the user page of the AdminKit module (R-61a, R-61b). All three call the same
  manager methods, so they have the same validation (R-29), the same limit (1000 for each
  experiment) and the same cache effect (R-45, R-52a). A forced variant change is a management
  write that changes the assignment of a live subject, so it needs a permission and a reason
  in the AdminKit module (R-62, R-63).

- R-31b. **Erase one subject.** `IExperimentManager.RemoveSubjectAsync(subjectId)` removes the
  subject ID from the forced variants of every experiment, in every status, including `Stopped`.
  It takes no expected version and no permission. It is idempotent and returns the keys of the
  changed experiments in the order of creation. Each changed experiment gets the next version and
  a new update time. The process refreshes its snapshot (R-45), and the hook (R-52d) gets one
  `ForcedVariantChanged` event with the subject ID for each changed experiment. The store member
  `IExperimentStore.RemoveSubjectAsync(subjectId, now)` is atomic for the built-in stores, and the
  default interface member of a custom store changes one experiment at a time (ADR-0010).
  It clears forced variants only. It does not change targeting rules, names, descriptions, audit entries,
  exposure events or logs (an operator or the host owns them; see the privacy guide). A custom store
  that fails after it changed some experiments throws `SubjectRemovalIncompleteException`, and the
  manager still does the log, the refresh and the hook for the changed experiments.

### 4.6 Evaluation

- R-32. `IExperimentEvaluator.EvaluateAsync(key, subject)` gives one `ExperimentAssignment`.
  The steps are in this order; the first step that gives a result stops the evaluation:
  1. No experiment with the key, or the experiment is `Stopped`: reason `NotFound`.
  2. The subject ID has a forced variant: reason `Forced`.
  3. The status is not `Running`: reason `NotRunning`.
  4. The subject does not match the targeting: reason `NotTargeted`.
  5. The subject is not in the traffic: reason `NotInTraffic`.
  6. Otherwise: reason `Assigned`, with the variant from R-19.
- R-33. An assignment has `ExperimentKey`, `VariantKey` (null when the subject is not in the
  experiment), `Payload` (the variant payload or null), `Reason`, `InExperiment` (`VariantKey`
  is not null) and `DeduplicationKey` (R-39; null when the subject is not in the experiment).
- R-34. `EvaluateAllAsync(subject)` gives the assignments of all experiments for which the
  subject has a variant (`Assigned` or `Forced`). It does not give the experiments that the
  subject is not in, so a client cannot see the keys of other experiments.
- R-35. Evaluation never throws for a problem with the data or the store. If the store is not
  available and the cache has no snapshot, the reason is `Unavailable` and the variant is null.
  The host then shows its default experience. Evaluation throws `ArgumentException` only for a
  null argument or a subject ID that is empty or longer than 256 UTF-16 characters.
- R-36. Evaluation reads only the in-memory snapshot (section 4.9). It does not wait for the
  store when a snapshot exists.

### 4.7 Exposures

- R-36a. **Primary path: the client sends the exposure.** The client gets all of its
  assignments (`GET {prefix}/assignments`, R-34). When the client shows a variant, it sends one
  exposure event to the analytics tool itself, with the experiment key, the variant key, the
  reason and the deduplication key (R-39) of the assignment. The server sends nothing in this
  path. The host guide documents this path first.
- R-36b. **Optional path: the server sends the exposure.** A host that shows the variant on the
  server, or that wants a server copy, registers an `IExposureSink`. Requirements R-37 to R-42
  apply to this path only. Without a registered sink, no exposure leaves the server.
- R-37. The host implements `IExposureSink`. The library calls
  `IExposureSink.OnExposureAsync(ExposureEvent, ct)` for each exposure. The default sink does
  nothing.
- R-38. `ExposureEvent` has `ExperimentKey`, `Epoch`, `VariantKey`, `SubjectId`, `Reason`
  (`Assigned` or `Forced`), `OccurredAt` (UTC, from `TimeProvider`) and `DeduplicationKey`.
- R-39. `DeduplicationKey` is `key + ":" + epoch + ":" + variantKey + ":" + subjectId`, for
  example `checkout-button-color:1:control:user-42`. It is the same for all exposures of one
  subject to one variant in one epoch. A reshuffle (R-14) gives new keys, so an analytics tool
  that deduplicates on the key keeps the first exposure after the reshuffle. The key does not
  contain the salt. The client or the sink gives the key to the analytics tool as the
  idempotency key of the event, when the tool supports one.
- R-40. `EvaluateAsync` sends an exposure to the sink when the subject is in the experiment,
  unless the caller sets `EvaluationOptions.TrackExposure = false`. `EvaluateAllAsync` sends no
  exposure. A caller uses `TrackExposureAsync(assignment, subject)` when the subject sees the
  variant.
- R-41. An exception from the sink is logged (Warning, event 7001) and does not go to the
  caller. The library does not retry. The sink must return quickly; a sink that sends over the
  network puts the event in a queue and sends it in the background.
- R-42. The optional decorator `AddExposureDeduplication(window, capacity)` drops an exposure
  when the same `DeduplicationKey` went to the sink less than `window` ago in the same process.
  It keeps `capacity` keys or fewer and removes the oldest key first. Defaults: 1 hour, 100000
  keys. It is off by default. It is a cost control, not a guarantee: other processes and a
  restart send the exposure again.

### 4.8 Management

- R-43. `IExperimentManager` has: `CreateAsync`, `GetAsync`, `ListAsync` (filter by status),
  `UpdateAsync` (with the expected version), `StartAsync`, `PauseAsync`, `ResumeAsync`,
  `StopAsync`, `DeleteDraftAsync`, `SetForcedVariantAsync`, `RemoveForcedVariantAsync`,
  `ReshuffleAsync` (new salt), `ApplyNowAsync`, `PreviewAsync`, `PreviewAllAsync` and
  `EstimateReassignment`.
- R-43a. `UpdateAsync` replaces the forced variants with `ExperimentDefinition.ForcedVariants`, so
  an empty map removes them. `ExperimentDefinition.From(Experiment)` builds an editable
  definition that has every field of the experiment, the forced variants and the salt too. A host
  that edits an experiment starts from `From`, so an update keeps the forced variants unless the
  host changes them on purpose.
- R-44. Errors are exceptions that derive from `ExperimentKitException`:
  `ExperimentValidationException` (with the list of errors; each error has the path of the field,
  for example `Variants[1].Key`, and a message), `ExperimentNotFoundException`,
  `ExperimentConcurrencyException`, `InvalidExperimentStateException`,
  `DuplicateExperimentKeyException`.
- R-45. Every management write that succeeds refreshes the snapshot of its own process before
  the call returns. The refresh ignores `ChangeCheckInterval`. The next evaluation in the process
  uses the new data. If the refresh fails, the write stays successful, the old snapshot stays,
  a Warning is logged (event 7002 when the token read failed, event 7003 when the load failed),
  and the next evaluation starts a check at once, without waiting for the interval.
- R-46. `IExperimentManager.PreviewAsync(key, subject)` gives the assignment that the subject
  would get, with the buckets, and sends no exposure. It reads the store, not the cache, so an
  operator sees the effect of a change at once.
- R-46a. **Reassignment estimate.** `ReassignmentEstimator.Estimate(before, after)` (public,
  pure, in the core) gives three shares for a change of a `Running` or `Paused` experiment:
  - `MovedShare`: the part of the subjects that are in the experiment before and after the
    change and get another variant. With `O_i` and `N_i` the bucket ranges of variant `i`
    before and after (R-19), and `|O_i ∩ N_i|` the size of their overlap:
    `MovedShare = 1 − Σ_i |O_i ∩ N_i| / 10000`.
  - `LeavingShare`: the part of the current participants that leave the experiment because the
    traffic decreases: `(T_old − T_new) / T_old` when `T_new < T_old`, else 0. When `T_old` is 0,
    it is 0.
  - `EnteringShare`: the part of the participants after the change that are new because the
    traffic increases: `(T_new − T_old) / T_new` when `T_new > T_old`, else 0.
  - `TargetingChanged`: true when the targeting rules are not equal. The effect of a targeting
    change depends on the population, so the estimate does not give a share for it.

  The allocation and the variant buckets are independent (ADR-0003), so `MovedShare` applies to
  the subjects that stay in the experiment after a traffic change too. A change of the salt is
  not an estimate case: it moves all subjects (R-14).
- R-46b. `IExperimentManager.PreviewAllAsync(subject)` gives, for every experiment that is not
  `Stopped`, an `ExperimentPreview` with the experiment, its buckets and the assignment that the
  subject would get (including the reasons `NotTargeted`,
  `NotInTraffic` and `NotRunning`), ordered by experiment key. It reads the store, not the cache,
  and sends no exposure. The AdminKit user tab uses it (R-61a). An operator-facing result may
  show experiments that the subject is not in. The client endpoints never do (R-34).

### 4.9 Storage, cache and change propagation

- R-47. The store abstraction is `IExperimentStore`. The library ships an in-memory store
  (`UseInMemoryStore()`) for tests and for a single process. The EF Core packages ship a database
  store.
- R-48. `IExperimentStore.GetChangeTokenAsync()` gives an opaque string. The string changes when
  any experiment is created, changed or deleted. It is cheap to read.
- R-49. The evaluator uses one immutable snapshot of all experiments that are not `Stopped`. The
  snapshot is loaded on the first evaluation.
- R-50. When the snapshot is older than `ExperimentKitOptions.ChangeCheckInterval` (default 10 s,
  minimum 1 s), the next evaluation starts one background check of the change token and uses the
  current snapshot. If the token changed, the check loads a new snapshot and replaces the old one
  in one step. An interval less than 1 s fails the options validation at start
  (`OptionsValidationException`).
- R-51. If the check or the load fails, the old snapshot stays, the error is logged (Warning,
  event 7002 or 7003) and the next check is after the interval.
- R-52. A change in one process is visible in all other processes after the change check
  interval plus the load time, or sooner. A change through `IExperimentManager` is visible in its
  own process at once (R-45).
- R-52a. **Apply now.** `IExperimentManager.ApplyNowAsync(key, expectedVersion)` writes a
  "touch": `Version` increments and `UpdatedAt` is the current time, and nothing else in the
  experiment changes. So the change token changes (R-48), and the other processes load the
  experiment at their next check (R-50). The process of the caller refreshes its snapshot before
  the call returns (R-45). It works in `Draft`, `Running` and `Paused`. In `Stopped` it gives
  `InvalidExperimentStateException`. Every write, a forced variant change included, changes
  `Version` and so the token. The other processes still load the change only at their next check
  (R-52b). So the purpose of Apply now is not speed in the other processes. It is the call of the
  changed hook with the kind `AppliedNow` (R-52d): an operator who has a host broadcast (a bus
  message that calls `RefreshAsync` on each server, R-52c, or a push) presses it to send the
  broadcast without a content change. Without a registered notifier it only refreshes the
  writer process, which every write does already, so the AdminKit module does not show the
  action then (R-61d).
- R-52b. **Maximum delay.** For a write that the library commits at time `t`:
  - In the process of the writer, an evaluation that starts after the call returns uses the new
    data. The delay is 0.
  - In another process, the first evaluation that starts the check is the first one after the
    snapshot is `ChangeCheckInterval` old. It still uses the old snapshot. An evaluation that
    starts after the load uses the new data. So the delay is at most
    `ChangeCheckInterval` + `g1` + `L` + `g2`: `g1` is the time from the end of the interval to
    the first evaluation, `L` is the time of one token read and one load, and `g2` is the time
    from the end of the load to the next evaluation. With steady traffic `g1` and `g2` are
    small: the delay is about 10 s with the default interval and about 1 s with the minimum of 1 s.
    Without traffic there is no bound, because no evaluation starts a check.
  - The evaluation that starts the check still uses the old snapshot (R-50). A client that
    polls sees the change in its next poll after the delay.
  - The library gives no faster guarantee without a push (R-52c, R-52d).
- R-52c. **Refresh on demand.** The singleton `IExperimentSnapshotRefresher` has
  `RefreshAsync(CancellationToken)` and gives `true` when the snapshot is current after the call
  and `false` when the check or the load failed (the old snapshot stays, Warning 7002 or 7003).
  It ignores `ChangeCheckInterval`. It shares the single-flight rule of R-50: when a check is
  already running, the call waits for it and then runs one more check, so a change that was
  written after the running check started is not missed. A host calls it from its own broadcast
  (for example a message from a bus) to bring another process up to date at once. The manager
  uses it for R-45.
- R-52d. **Changed hook.** The host can register `IAssignmentsChangedNotifier` with
  `AddAssignmentsChangedNotifier<T>()`. After each successful management write, and after the
  refresh of R-45, the manager calls
  `OnAssignmentsChangedAsync(AssignmentsChangedEvent, CancellationToken)` once, in the process of
  the writer only. The event has `ExperimentKey`, `Version`, `Kind` (`Created`, `Updated`,
  `StatusChanged`, `ForcedVariantChanged`, `Reshuffled`, `Deleted`, `AppliedNow`) and
  `SubjectId` (set for `ForcedVariantChanged`, else null). A failed write does not call the hook.
  An exception from the hook is logged (Warning, event 7006) and does not change the result of
  the write. The default is no notifier. The library sends no push to a device; a host that
  wants one implements this hook (see section 7).
- R-53. The EF Core store keeps the data in its own `ExperimentKitDbContext` with tables that
  start with `experimentkit_`. The migration history is in its own table,
  `experimentkit_migrations_history`, so it does not touch the history table of the host. Each
  provider package ships the migrations for its provider (ADR-0005). The host applies them with
  `IServiceProvider.MigrateExperimentKitAsync()` or with an SQL script. A second call of
  `MigrateExperimentKitAsync()` changes nothing.
- R-54. The EF Core store uses optimistic concurrency on `Version` (R-15). Each management
  operation is one `SaveChanges` call. Reads use `AsNoTracking`.

### 4.10 ASP.NET Core endpoints and subject trust

- R-55. `app.MapExperimentKit(prefix)` maps these endpoints and returns the route group:
  - `GET {prefix}/assignments`: the result of `EvaluateAllAsync`, with the deduplication key of
    each assignment. No exposure. This is the primary client endpoint (R-36a).
  - `GET {prefix}/assignments/{key}`: the result of `EvaluateAsync`. It sends an exposure to the
    sink unless the query has `track=false` (the value is compared without case).
  - `POST {prefix}/exposures` (optional path, R-36b) with
    `{ "experiment": "<key>", "variant": "<key>" }`: the server evaluates the experiment again.
    It sends the exposure only if the variant is the same. Result: `204` when the exposure is
    sent; `409` with problem details when the variant is not the same.
    A body without `experiment` or `variant`, or a body that is not JSON, gives `400`. The
    endpoint is mapped only when `ExperimentKitEndpointOptions.MapExposureEndpoint` is `true` (the
    default is `false`: the client sends the exposure, R-36a).
- R-55a. **Assignments tag.** A `200` response of `GET {prefix}/assignments` has the header
  `ETag`. The value is a strong tag: a quoted string of the first 16 bytes of the SHA-256 of the
  response body, in base64url. The body does not change (R-60), so the golden files do not
  change. The tag changes when, and only when, the assignments of this subject change: a
  variant, a payload, a reason, a deduplication key, or the set of experiments of the subject.
  A change of an experiment that the subject is not in does not change the tag.
- R-55b. **Conditional request.** When the request has `If-None-Match` and one of its tags equals
  the tag of the new response (the weak comparison: the prefix `W/` is ignored), or the value is
  `*`, the response is `304` with no body, with the headers `ETag` and `Cache-Control: no-store`.
  Any other value, also one that is not valid, gives `200` as without the header. The server
  always evaluates first, so a `304` is as fresh as a `200` (R-52b) and no state is stored. The
  `no-store` header stays (R-59): the client app sends `If-None-Match` itself, it does not rely on
  an HTTP cache. The tag is the "assignments version" that a client compares to detect a change
  cheaply.
- R-56. The endpoints require authorization by default (`RequireAuthorization()` with the default
  policy). The host must call `AllowAnonymous()` on the group to permit anonymous calls.
- R-57. `ISubjectResolver` makes the `ExperimentSubject` from the request. The default resolver,
  `ClaimsSubjectResolver`, does these steps:
  1. It takes the subject ID from the `sub` claim, or else from the `NameIdentifier` claim, of
     the authenticated user. Without such a claim it gives no subject.
  2. It reads the client-reported attributes `platform` and `appVersion` from the headers that
     `ExperimentKitEndpointOptions.PlatformHeader` and `AppVersionHeader` name (defaults
     `X-Client-Platform` and `X-Client-Version`).
  3. It reads `country` only from the header that `ExperimentKitEndpointOptions.TrustedCountryHeader`
     names. The default is null: no header is read. The host sets it only for a header that its
     own proxy or GeoIP step writes and that the proxy removes from client requests.
  4. It calls the async callback `ExperimentKitEndpointOptions.EnrichSubject(HttpContext,
     ExperimentSubjectBuilder, CancellationToken)`, if set. The host adds trusted attributes
     here (for example `plan=premium`, `accountAgeDays=40`, or `country` from its own data).
- R-57a. **Anonymous subjects.** The library ships no anonymous resolver. With
  `AllowAnonymous()` and the default resolver, an anonymous call gets no subject (R-59). A host
  that needs anonymous subjects registers its own `ISubjectResolver`. The host guide recommends
  an install ID that is bound to a device token that the server issued and can verify. The guide
  also tells this: if the subject ID is a value that the client chooses, the client can try IDs
  until it gets the variant that it wants, and it can post exposures for other IDs. This is
  acceptable only for low-stakes tests of the user interface. Do not use client-chosen IDs for an
  experiment on prices, access or payments.
- R-58. **Trust of attributes.**
  - The client can target itself through the client-reported attributes `platform` and
    `appVersion`, and through the subject ID when a host resolver takes a client-chosen ID
    (R-57a). Use these attributes only for targeting that a client may set, for example the
    app version that has a feature.
  - The client cannot set the subject ID of an authenticated user, `country` (only the trusted
    header or the callback sets it), or any custom attribute (only the callback sets them).
  - The endpoints never read custom attributes from the query, the body or a header that the
    host did not name.
- R-59. When the resolver gives no subject, the result is `400` with problem details. Responses
  have `Cache-Control: no-store`.
- R-60. **Wire format.** JSON property names are camelCase. Reasons are the camelCase strings
  `notFound`, `forced`, `notRunning`, `notTargeted`, `notInTraffic`, `assigned` and
  `unavailable`. `payload` is written as raw JSON, not as a string. The property order is the
  order of the golden files in the tests (S-API-7), and a change to a golden file is a breaking
  change of the wire format.

  The two endpoints have the same fields on purpose, with one difference. An item of the list
  has `experiment`, `variant`, `payload`, `reason` and `deduplicationKey`. The single result has
  the same fields and also `inExperiment` (between `reason` and `deduplicationKey`). The list has
  only assignments in which the subject has a variant (R-34), so `inExperiment` would always be
  `true` there and the list leaves it out. In both, `variant`, `payload` and `deduplicationKey`
  are `null` when the subject has no variant.

### 4.11 AdminKit module

- R-61. `ExperimentKit.AdminKit` registers one AdminKit module with these pages: list (filter by
  status), create, edit, details with status actions, forced variants, and a preview tool
  (R-46). The details page also has the Apply now action when a notifier is registered (R-61d).
- R-61h. **Editor layout.** The create and edit page has the sections General, Traffic, Variants,
  Targeting and Change note. The traffic and the variant weights are typed in percent (two
  decimals) and stored as basis points. The page shows the total of the weights and says so when
  it is not 100 %. A rule is a card with a title, and the cards are joined by "or". Save is
  disabled with a text that gives the reason while the form cannot save. A form with unsaved
  changes asks before the admin leaves it.
- R-61i. **Pages on the kit components.** The list, the details page, the forced-variants page, the
  preview page and the user tab use the AdminKit components. A status shows as a chip with an icon
  and a text. A load shows a progress state, an error shows with a Retry button, and an empty list
  shows an empty state (a filter with no match and an empty store have different texts). Tables
  have row headers and become cards on a narrow screen. Each status action and each forced-variant
  write opens a confirm dialog with the reason field (required or optional, with a counter); Cancel
  and Esc write nothing, and an error of the write shows in the dialog. A success shows a toast.
  A row button is an icon button with a label that names the row. The preview page has no native
  select and gives the reason while Preview is disabled.
- R-61a. **User tab.** The module adds a tab "Experiments" to the user detail page of AdminKit
  with `AddUserTab<TComponent>` (AdminKit 0.4.0, `docs/modules.md` rule 9; the component gets
  `AdminUserRef User`). The tab shows when the admin has `experiments.read` and, if the option
  `ExperimentKitAdminOptions.UserType` is set, only for users of that type (if the registration
  cannot read the option, the tab component checks `User.UserType` itself and renders nothing for
  another type). The tab calls
  `PreviewAllAsync` (R-46b) for the subject of the user (R-61c). By default the table lists the
  experiments where the subject has a variant: experiment key, status, variant, and reason
  (`Assigned` or `Forced`). A switch "Show all experiments" lists the others with their reason
  (`NotTargeted`, `NotInTraffic`, `NotRunning`), so an operator can force a user into an
  experiment that the user is not in. `Stopped` experiments are not listed.
- R-61b. **Set or remove from the user tab.** Each row has the actions "Set variant" (a choice of
  the variants of the experiment, and the reason) and, for a `Forced` row, "Remove forced
  variant" (the reason). Each action is one step: it calls `SetForcedVariantAsync` or
  `RemoveForcedVariantAsync` with the `Version` that the row showed, and writes one audit entry
  (R-63). AdminKit actions take only a reason as input, so these two are dialogs of the module
  that call a module service. The service checks the permission itself and writes the audit
  entry through `IAdminAuditLog.WriteAroundAsync` (AdminKit `docs/modules.md` rule 14). The table
  shows the new state after the action. A manager exception is shown as a form error and the
  table reloads (R-44).
- R-61c. **Subject of the user.** The module builds the `ExperimentSubject` of a user with the
  callback `ExperimentKitAdminOptions.ResolveSubjectAsync(AdminUserRef, IServiceProvider, CancellationToken)`.
  The `IServiceProvider` is the provider of the Blazor circuit scope (it lives as long as the browser circuit), so
  the callback can use scoped services of the host. The
  default gives a subject whose ID is `UserId` and that has no attributes. A host sets the callback
  when its subject ID is not the AdminKit user ID, or when targeting needs attributes (for
  example `country`). The tab shows a note when no callback is set and an experiment has
  targeting rules. A forced variant ignores targeting (R-30), so a `Forced` row is right in both
  cases.
- R-61d. **Apply now action.** The details page of an experiment has the action "Apply now" only
  when the host registered an `IAssignmentsChangedNotifier` (R-52d). It calls `ApplyNowAsync`
  (R-52a) with a reason. The page text says that the action calls the host hook, and that other
  processes without a broadcast update in about `ChangeCheckInterval` (R-52b, "about": the real
  bound has two more gaps). With no notifier the action does not show.
- R-61e. **Attribute catalog.** The host can declare its targeting attributes in
  `ExperimentKitAdminOptions.Attributes`. A `TargetingAttributeDefinition` has a name, a kind (`String`,
  `Number`, `Version` or `Boolean`), an optional label, an optional description, an optional list of
  allowed values (a value and an optional label) and a `MultiValue` flag. The catalog has the
  built-in attributes by default: `country` (`String`, free entry), `platform` (`String`, the
  values `ios`, `android` and `web`) and `appVersion` (`Version`). The module checks the catalog
  when the host registers it, and throws `InvalidOperationException` for an empty or duplicate
  name (ordinal comparison), a name of more than 64 characters, allowed values on a kind other
  than `String`, an empty or duplicate allowed value, and an allowed value with a comma. The
  catalog changes only the editor. It does not change the evaluator (R-23 to R-27), the stored
  definition or the client contract.
- R-61f. **Rule editor.** On the create and edit pages, a condition has a drop-down list of the
  catalog attributes and the entry "Custom...", which keeps the free text of the attribute name.
  The operator list has only the operators that are valid for the kind: `In`, `NotIn`, `Exists`
  and `NotExists` for `String` and `Boolean`; `VersionAtLeast`, `VersionBelow`, `Exists` and
  `NotExists` for `Version`; `NumberAtLeast`, `NumberBelow`, `Exists` and `NotExists` for
  `Number`. A custom attribute has all operators. An operator that a stored rule already uses
  always stays in the list. For `In` and `NotIn`, an attribute with allowed values (and a
  `Boolean` attribute, with `true` and `false`) shows a list of choices, and one choice only when
  `MultiValue` is `false`. A stored value that is not in the list stays selected. Other
  attributes and operators show a text field. `Exists` and `NotExists` show no value. A rule that
  names an attribute that is not in the catalog loads and saves as before, and the editor shows a
  warning (not an error) for it.
- R-61g. **Preview.** The preview page shows a drop-down list for the attributes of the catalog
  that have allowed values (and for `Boolean` attributes), and a text field for the other
  attributes of the catalog. The field "Other attributes" stays for undeclared attributes.
- R-62. Permissions: `experiments.read`, `experiments.edit`, `experiments.forced` (set or remove a
  forced variant, on the user tab and on the forced-variants page; sensitive) and
  `experiments.lifecycle` (start, pause, resume, stop, reshuffle, delete draft; sensitive).
  Apply now needs `experiments.edit`. The user tab needs `experiments.read`; without
  `experiments.forced` it is read-only.
- R-63. Every write goes through `IExperimentManager`, with a permission check, an audit entry and
  a reason. AdminKit 0.4 actions (`AddAction`) take a user or a host entity as the target and ask
  only for a reason. An experiment is neither, so every write of the module is a dialog of the
  module that calls a module service (`ExperimentAdminService`, `ForcedVariantService`). The
  service checks the permission with `IAdminAuthorization.EnsurePermissionAsync`, checks the
  reason, and writes the audit entries through `IAdminAuditLog.WriteAroundAsync` (an `attempted`
  entry before the manager call and a `succeeded` or `failed` entry after it). The details page
  asks for a confirmation before a status action. Stop, reshuffle, set or remove of a forced
  variant (user tab and forced-variants page), and Apply now require a reason (1 to 1000
  characters after trimming). The other writes (create, update, start, pause, resume, delete a
  draft) take an optional reason. A write without a required reason is not run, changes nothing
  and writes no audit entry. The audit entry has the experiment key as its target. The entry of a
  forced variant change also has the reason, the user ID, and the forced variant key before and
  after (none when the subject has no forced variant).
- R-64. The edit page of a `Running` or `Paused` experiment shows the estimate of R-46a before a
  weight, traffic or targeting change is saved: the moved share, the leaving or entering share,
  and a note when the targeting changed.

### 4.12 Observability

- R-65. Log event IDs are in the range 7000 to 7099. The list is in
  [architecture.md](architecture.md#logging).
- R-66. The meter `ExperimentKit` has the counter `experimentkit.evaluations` (tags
  `experiment`, `reason`; the `experiment` tag is `unknown` when the key is not in the snapshot, so
  a client cannot add a time series for each key that it sends) and the counter `experimentkit.exposures` (tags `experiment`,
  `variant`; it counts the exposures that go to the sink). They use `System.Diagnostics.Metrics`
  and add no package dependency.

## 5. Scenarios

Shared example: experiment `checkout-button-color`, salt `a1b2c3d4e5f60708`, epoch 1, variants
`control` (5000, payload `{"color":"blue"}`) and `green` (5000, payload `{"color":"green"}`),
traffic 10000, no targeting, status `Running`.

### 5.1 Definition and validation

- **S-DEF-1.** Given a definition with key `checkout-button-color`, two variants with weights 5000
  and 5000, and no salt, when the operator creates it, then the experiment has status `Draft`,
  `Version` 1, `Epoch` 1 and a salt of 16 hexadecimal characters.
- **S-DEF-2.** Given a definition with weights 5000 and 4000, when it is validated, then
  `ExperimentValidationException` lists the weight sum error.
- **S-DEF-3.** Given a definition with the key `Checkout Button`, one variant and traffic 10001,
  when it is validated, then one exception lists three errors: key, variant count and traffic.
- **S-DEF-4.** Given a definition with two variants that have the key `control`, when it is
  validated, then the validation rejects the duplicate variant key.
- **S-DEF-5.** Given a variant payload `{"color":` (not valid JSON), when it is validated, then
  the validation rejects the payload.
- **S-DEF-6.** Given an experiment `checkout-button-color` exists, when the operator creates
  another experiment with the same key, then `DuplicateExperimentKeyException` occurs.
- **S-DEF-7 (limits).** Given each value below, when the definition is validated, then the first
  value is accepted and the second value is rejected:
  - name: 200 and 201 characters; description: 2000 and 2001 characters;
  - variants: 20 and 21; variant key: 64 and 65 characters;
  - payload: 8192 and 8193 UTF-8 bytes (a JSON string with multi-byte characters, so that the
    byte count and the character count are different);
  - salt: `abcd1234` (8) and `abc1234` (7), and 32 and 33 characters; salt `abcd-1234` is
    rejected.

### 5.2 Lifecycle and management

- **S-LIFE-1.** Given a `Draft` experiment, when the operator starts it, then the status is
  `Running`, `StartedAt` is the current time and `Version` increments.
- **S-LIFE-2.** Given a `Running` experiment, when the operator pauses it and then resumes it, then
  the status is `Running` and `StartedAt` does not change.
- **S-LIFE-3.** Given a `Stopped` experiment, when the operator starts it, then
  `InvalidExperimentStateException` occurs and nothing changes.
- **S-LIFE-4.** Given a `Running` experiment, when the operator deletes it, then
  `InvalidExperimentStateException` occurs.
- **S-LIFE-5.** Given a `Running` experiment, when the operator adds a variant, removes a variant
  or changes the variant order, then the validation rejects the change.
- **S-LIFE-6.** Given a `Running` experiment, when the operator changes the weights to 2000 and
  8000, then the change is saved.
- **S-LIFE-7.** Given a `Running` experiment, when the operator reshuffles it, then
  `InvalidExperimentStateException` occurs. Given the same experiment `Paused`, the reshuffle is
  saved with a new salt and `Epoch` 2.
- **S-LIFE-8.** Given an experiment with `Version` 3, when two operators update it with expected
  version 3, then the first update is saved and the second gives
  `ExperimentConcurrencyException`.
- **S-LIFE-9.** Given a deleted draft with the key `onboarding-flow`, when the operator creates a
  new experiment with that key, then the create succeeds. Given a stopped experiment with that
  key instead, the create gives `DuplicateExperimentKeyException`.
- **S-LIFE-10 (transition table).** Given each pair of (status, operation) for the four statuses
  and the operations start, pause, resume, stop and delete, when the operation runs, then only the
  pairs of R-11 and R-12 succeed, and every other pair gives `InvalidExperimentStateException`.
- **S-LIFE-11.** Given experiments in `Draft`, `Running` and `Stopped`, when the operator lists
  with the filter `Running`, then only the running experiment is in the list. Without a filter,
  all three are in the list.
- **S-LIFE-12.** Given no experiment with the key `unknown`, when the operator updates, starts or
  sets a forced variant for it, then `ExperimentNotFoundException` occurs.
- **S-LIFE-13 (preview).** Given a store change that the cache does not have yet, when the operator
  previews `user-42`, then the preview uses the new definition, shows the allocation bucket 1238
  and the variant bucket 1106, and no exposure is sent.
- **S-LIFE-14 (apply now).** Given a `Running` experiment at `Version` 3, when the operator calls
  `ApplyNowAsync` with expected version 3, then `Version` is 4, `UpdatedAt` is the current time,
  the change token is different, and every other field is equal. In `Draft` and `Paused` the call
  works. In `Stopped` it gives `InvalidExperimentStateException`. With a wrong version it gives
  `ExperimentConcurrencyException`. For the key `unknown` it gives `ExperimentNotFoundException`.
- **S-LIFE-15 (preview all).** Given a `Running` experiment `a` with the subject in it, a
  `Running` experiment `b` with targeting that the subject does not match, a `Draft` experiment
  `c` with `user-42 → green`, and a `Stopped` experiment `d`, when the operator calls
  `PreviewAllAsync(user-42)`, then the result has three entries ordered by key: `a` `Assigned`,
  `b` `NotTargeted`, `c` `Forced`. No exposure is sent, and a store change that the cache does not
  have yet is in the result.

### 5.3 Assignment, stability and reassignment estimate

- **S-ASN-1.** Given the hash inputs of R-20, when the library calculates the buckets, then they
  are the hashes and buckets of the table.
- **S-ASN-1a.** Given the published MurmurHash3 x86 32-bit reference vectors (ADR-0003), when the
  library hashes each input with its seed, then each result is the reference value.
- **S-ASN-2.** Given the shared example and subject `user-42` (variant bucket 1106), when the
  subject is evaluated 1000 times, in new processes and on all target frameworks, then the
  variant is `control` each time, and the assigner makes no call to a store.
- **S-ASN-3.** Given the shared example and subject `user-43` (variant bucket 4133), when the
  subject is evaluated, then the variant is `control`. Given weights 4133 and 5867, the variant
  is `green`.
- **S-ASN-4.** Given 100000 subjects `user-0` to `user-99999` and weights 5000/5000, when they
  are evaluated, then each variant has between 49000 and 51000 subjects.
- **S-ASN-5.** Given weights 2000/3000/5000 and 100000 subjects, when they are evaluated, then
  each variant has its weight share ±1 percentage point.
- **S-ASN-6 (weight change).** Given weights 5000/5000 and 100000 subjects, when the weights
  change to 2000/8000, then every subject with variant bucket 0–1999 keeps `control`, every
  subject with bucket 5000–9999 keeps `green`, and only the subjects with bucket 2000–4999 (about
  30 %) move from `control` to `green`. No subject moves from `green` to `control`.
- **S-ASN-7 (traffic increase).** Given traffic 1000 (10 %), when the traffic changes to 5000,
  then every subject that was in the experiment stays in it with the same variant.
- **S-ASN-8 (traffic decrease).** Given traffic 5000, when the traffic changes to 1000, then
  every subject that stays in the experiment keeps its variant. The others get
  `NotInTraffic`.
- **S-ASN-9.** Given subject `user-42` (allocation bucket 1238), when the traffic is 1238, then
  the reason is `NotInTraffic`. When the traffic is 1239, the subject is in the experiment.
- **S-ASN-10.** Given two experiments with the same salt and different keys, when 10000 subjects
  are evaluated, then the variant in one experiment does not predict the variant in the other
  (each pair of variants has its expected share ±2 percentage points).
- **S-ASN-11 (reshuffle).** Given a 50/50 experiment with salt `a1b2c3d4e5f60708` and 100000
  subjects, when the salt changes to `b7c6d5e4f3a21009`, then the share of the subjects that get
  the other variant is 50 % ±1 percentage point.
- **S-ASN-12.** Given a variant with weight 0, when 100000 subjects are evaluated, then no subject
  gets it.
- **S-ASN-13 (estimate, two variants).** Given weights 5000/5000, when the estimate is made for
  2000/8000, then `MovedShare` is exactly 0.3000.
- **S-ASN-14 (estimate, three variants).** Given weights 3334/3333/3333, when the estimate is made
  for 2000/4000/4000, then `MovedShare` is exactly 0.2001 (the overlaps are 2000, 2666 and 3333).
  When 100000 subjects are evaluated before and after, the measured moved share is 0.2001 ±0.5
  percentage point.
- **S-ASN-15 (estimate, traffic).** Given traffic 5000, when the estimate is made for traffic
  1000, then `LeavingShare` is 0.8 and `EnteringShare` is 0. Given traffic 1000 and the change to
  5000, `EnteringShare` is 0.8 and `LeavingShare` is 0. Given traffic 0 and the change to 5000,
  `EnteringShare` is 1 and `LeavingShare` is 0. Given a changed targeting rule,
  `TargetingChanged` is true.

### 5.4 Targeting

- **S-TGT-1.** Given no targeting rules, when any subject is evaluated, then the subject matches.
- **S-TGT-2.** Given a rule `country In [UA, PL]`, when a subject has the country `ua`, then it
  matches. When the subject has `DE`, the reason is `NotTargeted`.
- **S-TGT-3.** Given a rule `platform In [ios]` and `appVersion VersionAtLeast 2.3`, when a
  subject has `ios` and `2.3.0-beta`, then it matches. When the subject has `2.2.9` or `android`,
  it does not match.
- **S-TGT-4.** Given a rule with `appVersion VersionAtLeast 2.0` and `appVersion VersionBelow
  3.0`, when the subject has `3.0`, then it does not match. When it has `2.99.1`, it matches.
- **S-TGT-5.** Given two rules `country In [UA]` and `plan In [premium]`, when a subject from
  `DE` has `plan=Premium`, then it matches (OR between rules, and `In` compares without case).
- **S-TGT-6.** Given a rule `country NotIn [DE]`, when a subject has no country, then it does not
  match (R-27).
- **S-TGT-7.** Given a rule `beta NotExists`, when a subject has no `beta` attribute, then it
  matches. Given a rule `beta Exists`, the same subject does not match.
- **S-TGT-8.** Given a rule `appVersion VersionAtLeast 2.0`, when the subject has the version
  `latest`, then it does not match and evaluation does not throw.
- **S-TGT-9.** Given a rule `sessions NumberAtLeast 3`, when a subject has `sessions=3`, then it
  matches. When it has `sessions=abc`, it does not match. Given `sessions NumberBelow 3`, the
  subject with `sessions=2.5` matches.
- **S-TGT-10.** Given a definition with a condition `appVersion VersionAtLeast x.y`, an unknown
  operator, or `In` with no values, when it is validated, then the validation rejects each one.
- **S-TGT-11 (limits).** Given 50 and 51 rules, 20 and 21 conditions in a rule, and 500 and 501
  values in a condition, when the definition is validated, then the first value of each pair is
  accepted and the second is rejected.

### 5.5 Forced variants

- **S-FRC-1.** Given a `Draft` experiment with `qa-user-1 → green`, when `qa-user-1` is
  evaluated, then the variant is `green` and the reason is `Forced`.
- **S-FRC-2.** Given a `Running` experiment with targeting `country In [UA]`, traffic 0 and
  `qa-user-1 → control`, when `qa-user-1` from `DE` is evaluated, then the variant is `control`
  and the reason is `Forced`.
- **S-FRC-3.** Given a `Stopped` experiment with a forced variant, when the subject is evaluated,
  then the reason is `NotFound`.
- **S-FRC-4.** Given a forced variant for `qa-user-1` and a registered sink, when the exposure is
  sent, then the exposure reason is `Forced`.
- **S-FRC-5.** Given a forced variant with a variant key that the experiment does not have, when
  it is validated, then the validation rejects it.
- **S-FRC-6 (limit).** Given 1000 forced variants, when one more is added, then the validation
  rejects it. 1000 forced variants are accepted.
- **S-FRC-7.** Given a `Paused` experiment with `qa-user-1 → green`, when `qa-user-1` is
  evaluated, then the variant is `green` and the reason is `Forced`. Another subject gets
  `NotRunning`.
- **S-FRC-8 (manager).** Given a `Running` experiment at `Version` 2, when the operator sets
  `qa-user-1 → green` with expected version 2, then `Version` is 3 and `qa-user-1` evaluates to
  `green` with `Forced`. When the operator removes it with expected version 3, then `Version` is
  4 and `qa-user-1` evaluates by the normal rules. Setting a variant key that the experiment does
  not have gives `ExperimentValidationException`. Setting a forced variant on a `Stopped`
  experiment gives `InvalidExperimentStateException`. A wrong expected version gives
  `ExperimentConcurrencyException`. Removing a forced variant that does not exist changes nothing
  and does not increment `Version`.

### 5.6 Evaluation

- **S-EVAL-1.** Given no experiment with the key `unknown`, when it is evaluated, then the reason
  is `NotFound`, the variant is null and no exposure is sent.
- **S-EVAL-2.** Given a `Paused` experiment, when a subject without a forced variant is
  evaluated, then the reason is `NotRunning`.
- **S-EVAL-3.** Given three running experiments and a subject that is in two of them, when
  `EvaluateAllAsync` runs, then it gives two assignments and sends no exposure.
- **S-EVAL-4.** Given a store that throws on each call and no snapshot, when a subject is
  evaluated, then the reason is `Unavailable`, the call does not throw, and an Error with event
  7004 is logged.
- **S-EVAL-5.** Given a null subject or a subject ID that is empty, when it is evaluated, then
  `ArgumentException` occurs.
- **S-EVAL-6.** Given the shared example with targeting `country In [UA]`, when a subject from
  `DE` is evaluated, then `VariantKey`, `Payload` and `DeduplicationKey` are null and
  `InExperiment` is false. When `user-42` from `UA` is evaluated, `VariantKey` is `control`,
  `Payload` is `{"color":"blue"}` and `DeduplicationKey` is
  `checkout-button-color:1:control:user-42`.
- **S-EVAL-7 (limit).** Given a subject ID of 256 characters, when it is evaluated, then the
  evaluation succeeds. Given 257 characters, `ArgumentException` occurs.

### 5.7 Exposures

- **S-EXP-1.** Given the shared example and a registered sink, when `user-42` is evaluated with
  the default options, then the sink gets one exposure with key `checkout-button-color`, epoch 1,
  variant `control`, reason `Assigned`, `OccurredAt` from the fake `TimeProvider`, and
  deduplication key `checkout-button-color:1:control:user-42`.
- **S-EXP-1a.** Given no registered sink, when `user-42` is evaluated with the default options,
  then the evaluation succeeds and no exposure leaves the server.
- **S-EXP-2.** Given `TrackExposure = false`, when the subject is evaluated, then the sink gets no
  exposure. When the caller then calls `TrackExposureAsync`, the sink gets one exposure.
- **S-EXP-3.** Given a subject that is not targeted, when it is evaluated, then the sink gets no
  exposure.
- **S-EXP-4.** Given a sink that throws, when a subject is evaluated, then the call gives the
  assignment and a Warning with event 7001 is logged.
- **S-EXP-5.** Given `AddExposureDeduplication(1 h, 100000)`, when the same subject is evaluated
  three times in 10 minutes, then the sink gets one exposure. After 61 minutes (fake
  `TimeProvider`), the sink gets a second exposure.
- **S-EXP-6.** Given deduplication with capacity 2, when three different subjects are exposed and
  then the first subject again, then the sink gets four exposures (the first key was removed).
- **S-EXP-7 (reshuffle).** Given deduplication on and an exposure of `user-42` in epoch 1, when
  the experiment is reshuffled and resumed, and `user-42` is evaluated again, then the
  deduplication key has epoch 2 and the sink gets the exposure, also if the variant is the same.

### 5.8 Cache, change propagation and observability

- **S-CACHE-1.** Given a loaded snapshot, when 1000 evaluations run in the check interval, then
  the store is read once (the first load).
- **S-CACHE-2.** Given a snapshot older than the interval and a changed token, when a subject is
  evaluated, then the evaluation uses the old snapshot, and an evaluation after the background
  load uses the new snapshot.
- **S-CACHE-3.** Given a snapshot older than the interval and the same token, when the check
  runs, then the store does not load the experiments again.
- **S-CACHE-4.** Given a failing store and a snapshot, when the check runs, then the old snapshot
  stays and a Warning with event 7002 is logged. When the token check succeeds and the load
  fails, a Warning with event 7003 is logged.
- **S-CACHE-5.** Given 50 parallel evaluations when the snapshot is old, then one check runs.
- **S-CACHE-6.** Given a change through `IExperimentManager`, when the same process evaluates at
  once, then the evaluation uses the new definition.
- **S-CACHE-7.** Given two service providers (two simulated processes) on one shared store
  instance, when the first changes the weights through its manager, then the second uses the new
  weights after the change check interval (fake `TimeProvider`) and not before.
- **S-CACHE-8.** Given `ChangeCheckInterval` of 999 ms, when the host starts, then
  `OptionsValidationException` occurs. 1 s is accepted.
- **S-CACHE-9 (apply now, same process).** Given a loaded snapshot, `ChangeCheckInterval` of 10 s
  and a fake `TimeProvider` that does not move, when the manager sets `user-42 → green` (or calls
  `ApplyNowAsync`), then the evaluation of `user-42` right after the call returns `green` with
  `Forced`, and the snapshot was refreshed once (one token read and one load), not on each
  evaluation.
- **S-CACHE-10 (other process, maximum delay).** Given two service providers on one
  shared store, a loaded snapshot in both, and an interval of 10 s, when the first sets
  `user-42 → green`, then an evaluation in the second at 9 s still gives the old result. An
  evaluation at 10 s starts the check and still gives the old result, and the next evaluation
  after the load gives `green` with `Forced`. The delay is not longer than `ChangeCheckInterval`
  + `g1` + `L` + `g2` (R-52b), where the test sets `g1` and `g2` and the load time with the fake
  `TimeProvider`. The same test with an interval of 1 s gives the new result after 1 s.
- **S-CACHE-11 (refresh on demand).** Given the setup of S-CACHE-10, when the host calls
  `RefreshAsync` on the second provider at 1 s, then it gives `true` and the next evaluation gives
  `green` at once. Given a failing store, `RefreshAsync` gives `false`, the old snapshot stays and
  a Warning with event 7002 is logged. When the token read succeeds and the load fails, event 7003
  is logged.
- **S-CACHE-12 (changed hook).** Given a registered notifier, when the manager sets a forced
  variant, then the notifier gets one event with `Kind` `ForcedVariantChanged`, the experiment
  key, the new `Version` and the subject ID, and an evaluation inside the hook already gives the
  new result (the hook runs after the refresh). A start, a stop and `ApplyNowAsync` give the kinds
  `StatusChanged`, `StatusChanged` and `AppliedNow`. A write that fails (concurrency, validation)
  gives no call. A notifier that throws does not change the write: the write succeeds and a
  Warning with event 7006 is logged. Without a registered notifier the writes work.
- **S-CACHE-13 (refresh during a check).** Given a check that is running, when `RefreshAsync` is
  called and the store changes after the check started, then the call waits for the running check
  and then runs one more check, and the new data is in the snapshot when it returns. 50 parallel
  `RefreshAsync` calls cause at most two runs: the running one and one more.
- **S-CACHE-14 (refresh failure after a write).** Given a manager write whose refresh fails
  (the store fails after the commit), then the write succeeds, and the next evaluation starts a check at once, before the interval ends. After the
  check, the evaluation has the new data. When the token read failed, a Warning with event 7002 is
  logged; when the load failed, a Warning with event 7003.
- **S-OBS-1.** Given a `MeterListener` and a registered sink, when `user-42` is evaluated, then
  `experimentkit.evaluations` gets 1 with tags `experiment=checkout-button-color` and
  `reason=assigned`, and `experimentkit.exposures` gets 1 with `variant=control`. A `NotFound`
  evaluation adds 1 with `reason=notFound` and no exposure.

### 5.9 Storage

- **S-STORE-1.** Given the shared store test suite (create, get, list with filter, update with
  version check, lifecycle, forced variants, reshuffle, delete draft, change token after each
  write, remove subject), when it runs on the in-memory store, then all tests pass.
- **S-PRIV-1.** Given experiments in `Draft`, `Stopped` and another one without the subject, when
  the store removes a subject, then the first two lose its forced variant, get the next version
  and the given update time, and the third does not change. The change token differs afterwards.
  The shared store suite runs this on the in-memory store, SQLite, PostgreSQL and SQL Server.
- **S-PRIV-2.** Given a subject without data, or a second call for the same subject, when the
  manager or the store removes it, then the result is empty and no version changes. An empty
  subject ID gives an argument error. The ID is compared byte for byte.
- **S-PRIV-3.** Given a forced subject in two experiments and a registered notifier, when the
  manager removes the subject, then the evaluator no longer gives `Forced`, the snapshot is
  refreshed, and the hook gets one event for each experiment. A hook that throws does not undo it.
- **S-PRIV-4.** Given a custom store that does not override the member, when the default runs, it
  changes each experiment with a version check, retries a conflict up to five times, skips a draft
  that was deleted during the call, and gives up with `ExperimentConcurrencyException` after five conflicts.
- **S-EF-1.** Given each provider (SQLite, PostgreSQL, SQL Server), when the migrations are
  applied to an empty database, then the store passes the shared store test suite.
- **S-EF-2.** Given each provider and two contexts that load version 3, when both save, then the
  second save gives `ExperimentConcurrencyException` and the stored row has the first change.
- **S-EF-3.** Given any write, when the change token is read again, then it is different.
- **S-EF-4.** Given the migrations of a provider package, when `dotnet ef migrations
  has-pending-model-changes` runs, then it reports no change (a CI check).
- **S-EF-5.** Given an empty database for each provider, when the host calls
  `MigrateExperimentKitAsync()`, then the tables `experimentkit_experiments`,
  `experimentkit_variants` and `experimentkit_migrations_history` exist, and the table
  `__EFMigrationsHistory` does not exist. A second call applies no migration.
- **S-EF-6.** Given a database of each provider with the schema of 0.1.0 (the script of the tag
  `v0.1.0`) and 0.1.0 data, when the host calls `MigrateExperimentKitAsync()`, then it ends with no
  error and the history has no new run of an old migration. The rows and variants are read back with
  the same values, and a fixed list of subjects gets the same variants as before (the hash does not
  change). Writes work on the old rows.

### 5.10 Endpoints and subject trust

- **S-API-1.** Given an authenticated user `user-42` in the shared example, when the client calls
  `GET /experiments/assignments`, then the response is `200` with one assignment `control`, the
  deduplication key `checkout-button-color:1:control:user-42` and `Cache-Control: no-store`, and
  no exposure is sent.
- **S-API-2.** Given no authentication and no `AllowAnonymous()`, when the client calls an
  endpoint, then the response is `401`.
- **S-API-3.** Given `GET /experiments/assignments/checkout-button-color` and a registered sink,
  when it runs, then the sink gets one exposure. With `?track=false`, it gets none.
- **S-API-4.** Given `POST /experiments/exposures` with variant `control` for `user-42`, then the
  response is `204` and the sink gets one exposure. With variant `green`, the response is `409`
  and the sink gets none.
- **S-API-5.** Given a request with the query `?plan=premium`, the body attribute
  `"plan": "premium"` and the header `X-Plan: premium`, when the subject is resolved, then the
  subject has no `plan` attribute.
- **S-API-6.** Given a resolver that gives no subject, when the client calls an endpoint, then the
  response is `400` with problem details.
- **S-API-7 (golden JSON).** Given the shared example and `user-42`, when the client calls
  `GET /experiments/assignments`, then the body is byte for byte:

  ```json
  {"assignments":[{"experiment":"checkout-button-color","variant":"control","payload":{"color":"blue"},"reason":"assigned","deduplicationKey":"checkout-button-color:1:control:user-42"}]}
  ```

  Given the same experiment with targeting `country In [UA]` and a subject without a country,
  when the client calls `GET /experiments/assignments/checkout-button-color`, then the body is:

  ```json
  {"experiment":"checkout-button-color","variant":null,"payload":null,"reason":"notTargeted","inExperiment":false,"deduplicationKey":null}
  ```

  A test checks that each `AssignmentReason` value has the string of R-60.
- **S-API-8 (anonymous, default resolver).** Given `AllowAnonymous()` and the default resolver,
  when an anonymous client calls `GET /experiments/assignments` with any header, then the response
  is `400`.
- **S-API-9 (anonymous, host resolver).** Given `AllowAnonymous()` and a host resolver that
  verifies a device token and gives the subject `device-7`, when an anonymous client calls
  `GET /experiments/assignments` with that token, then the assignments are for `device-7`. With
  an invalid token, the response is `400`.
- **S-API-10 (client-reported attributes).** Given the options `PlatformHeader = "X-Os"` and the
  default `AppVersionHeader`, when the request has `X-Os: ios` and `X-Client-Version: 2.3.0`,
  then the subject has `platform=ios` and `appVersion=2.3.0`. The header `X-Client-Platform` is
  then ignored.
- **S-API-11 (trusted country).** Given no `TrustedCountryHeader`, when the request has
  `X-Country: UA`, then the subject has no country. Given `TrustedCountryHeader = "X-Geo-Country"`,
  when the request has `X-Geo-Country: UA`, then the subject has `country=UA`.
- **S-API-12 (enrich callback).** Given an `EnrichSubject` callback that awaits a lookup and adds
  `plan=premium` for `user-42`, when `user-42` calls `GET /experiments/assignments`, then an
  experiment with the rule `plan In [premium]` is in the result.
- **S-API-13 (tag).** Given the shared example and `user-42`, when the client calls
  `GET /experiments/assignments` two times, then both `200` responses have the same `ETag`, a
  quoted string of 22 base64url characters (the first 16 bytes of the SHA-256 of the body). The
  body of S-API-7 is unchanged. A `400` response has no `ETag`.
- **S-API-14 (conditional, not changed).** Given the `ETag` of S-API-13, when the client calls
  again with `If-None-Match` set to that value, then the response is `304`, has no body, and has
  the headers `ETag` (the same value) and `Cache-Control: no-store`. No exposure is sent.
- **S-API-15 (conditional, changed).** Given the `ETag` of S-API-13, when the operator sets the
  forced variant `user-42 → green` through the manager and the client calls with the old tag,
  then the response is `200` with a body that has `green` and `forced`, and a new `ETag`. A change
  of the payload of a variant that the subject has changes the tag. A change of another
  experiment that the subject is not in does not change the tag, and the response is `304`.
- **S-API-16 (tag forms).** Given the current `ETag` `"x"`, then `If-None-Match` with `"x"`,
  `W/"x"`, `"y", "x"` and `*` gives `304`. A value with another tag, an empty value and a value
  that is not a valid tag (`x` without quotes) gives `200`.
- **S-API-17 (immediate apply).** Given a client with the current `ETag`, in one process, when the
  operator sets or removes a forced variant for the subject and the client calls at once with the
  old tag, then the response is `200` with the new assignment and a different `ETag`. No wait for
  `ChangeCheckInterval` is needed (R-45).

### 5.11 AdminKit module

- **S-ADM-1.** Given an admin with `experiments.read` only, when the admin opens the list, then
  the list shows and the create and status actions do not show.
- **S-ADM-2.** Given an admin with `experiments.lifecycle`, when the admin stops an experiment with
  a reason, then the status is `Stopped` and the audit log has an attempted entry and a succeeded
  entry with the reason. An admin without `experiments.lifecycle` gets `AdminForbiddenException`
  from the service and sees no status action.
- **S-ADM-3.** Given a `Running` experiment with weights 3334/3333/3333, when the admin changes
  the weights to 2000/4000/4000, then the page shows a moved share of 20.01 % before the save.
  When the admin also changes the traffic from 5000 to 1000, the page shows a leaving share of
  80 %.
- **S-ADM-4.** Given the preview tool, when the admin enters `user-42` and country `UA`, then the
  page shows the variant, the reason and both buckets, and no exposure is sent.
- **S-ADM-5.** Given an admin with `experiments.read`, when the admin opens each page of R-61, then
  each page renders. An admin without `experiments.read` gets the AdminKit access-denied page.
- **S-ADM-6.** Given an admin with `experiments.lifecycle`, when the admin stops or reshuffles an
  experiment with an empty reason, then the action does not run, the status does not change and
  no audit entry is written.
- **S-ADM-7 (user tab).** Given a user `user-42` in the AdminKit test host, an admin with
  `experiments.read`, a `Running` experiment where `user-42` is `Assigned`, a `Draft` experiment
  with `user-42 → green`, an experiment with targeting `country In [UA]` that the user does not
  match, and a `Stopped` experiment, when the admin opens the tab "Experiments", then the table
  has two rows: `Assigned` with the variant and `Forced` with `green`. With "Show all
  experiments" it also has the targeted experiment with `NotTargeted`, and never the stopped one.
  An admin without `experiments.read` does not see the tab. With `UserType` set to another type
  the tab does not show.
- **S-ADM-8 (set variant).** Given an admin with `experiments.forced`, when the admin sets
  `green` for `user-42` in the `Running` experiment with the reason "support case 17", then
  the manager is called once with the `Version` of the row, the row shows `green` and `Forced`,
  an evaluation in the same process gives `green` at once, and the audit log has an attempted
  entry and a succeeded entry with the reason, the experiment key, the user ID, the forced
  variant before (none) and `green` after.
- **S-ADM-9 (remove variant).** Given a `Forced` row, when the admin removes the forced variant
  with a reason, then the row shows the variant of the normal rules and the reason `Assigned` (or
  the reason of the rules), and the audit log has the entries with the reason, the forced variant
  before and none after.
- **S-ADM-10 (reason required).** Given an admin with `experiments.forced`, when the admin sets or
  removes a forced variant with an empty reason, a reason of spaces only, or a reason of 1001
  characters, then the action does not run, the experiment does not change, and no audit entry is
  written.
- **S-ADM-11 (permission).** Given an admin with `experiments.read` and without
  `experiments.forced`, when the admin opens the tab, then the table shows and the set and
  remove controls do not show. When the module service is called directly, it throws
  `AdminForbiddenException`, the experiment does not change and no succeeded audit entry is
  written.
- **S-ADM-12 (errors).** Given an experiment with 1000 forced variants, when the admin adds one
  more, then the tab shows the validation error and the audit log has a failed entry. Given a row
  that shows `Version` 3 while the experiment is at `Version` 4, when the admin sets a variant,
  then the tab shows the conflict message and reloads the table, and nothing changes.
- **S-ADM-13 (apply now).** Given a registered notifier, an admin with `experiments.edit` and a
  `Running` experiment at `Version` 3, when the admin runs "Apply now" with a reason, then the
  `Version` is 4, the notifier gets one `AppliedNow` event, the audit log has an attempted entry
  and a succeeded entry with the reason, and the page text says that other processes update in
  about the configured interval unless the host broadcasts. With an empty reason the action does
  not run, the notifier is not called and no audit entry is written. An admin without
  `experiments.edit` does not see the action. Given no registered notifier, the action does not
  show for any admin.
- **S-ADM-14 (subject callback).** Given an experiment with targeting `country In [UA]`, when
  `ResolveSubjectAsync` gives `country=UA` for `user-42`, then the tab shows `Assigned` (or the
  reason by the buckets, not `NotTargeted`). Without a callback the row shows `NotTargeted` and the
  tab shows the note of R-61c. For a `Forced` row the tab shows `Forced` in both cases. When the
  callback gives the subject ID `device-9` for the user, the tab and the set action use `device-9`.
- **S-ADM-15 (forced-variants page).** Given an admin with `experiments.forced` on the
  forced-variants page of a `Running` experiment, when the admin adds `qa-user-1 → green` with the
  reason "release check", then the manager is called once with the `Version` that the page
  showed, the list has the new row, and the audit log has an attempted entry and a succeeded entry
  with the reason, the experiment key, the user ID `qa-user-1` and the variant before (none) and
  after. When the admin removes the row with a reason, the row is gone and the audit log has the
  entries with the variant before and none after. The page uses the same service as the user tab
  (S-ADM-8): the entries have the same action names.
- **S-ADM-16 (forced-variants page, permission and reason).** Given an admin with
  `experiments.read` and `experiments.edit` and without `experiments.forced`, when the admin
  opens the page, then the list shows and the add and remove controls do not show. When the
  service is called directly, it throws `AdminForbiddenException`, nothing changes and no
  succeeded audit entry is written. Given an admin with `experiments.forced`, an empty reason, a
  reason of spaces only or a reason of 1001 characters does not run the action, changes nothing
  and writes no audit entry. A variant key that the experiment does not have and the 1001st
  forced variant show the validation error (R-29), and the audit log has a failed entry.

- **S-ADM-17 (catalog).** Given the default options, when the module starts, then the catalog has
  `country`, `platform` (`ios`, `android`, `web`) and `appVersion`. Given a host that adds
  `plan` (`String`, values `free` and `pro`) and `beta` (`Boolean`), then the catalog has both.
  Given two attributes with the same name, a name of 65 characters, an empty name, values on a
  `Number`, `Version` or `Boolean` attribute, a duplicate or empty value, or a value with a
  comma, when the host registers the module, then it throws `InvalidOperationException` that
  names the attribute.
- **S-ADM-18 (editor).** Given the catalog of S-ADM-17, when an admin adds a condition, then the
  attribute drop-down lists the catalog attributes and "Custom...". When the admin picks `plan`,
  the operators are `In`, `NotIn`, `Exists` and `NotExists`, and the values are a list of `free`
  and `pro`. When the admin picks `appVersion`, the operators are `VersionAtLeast`,
  `VersionBelow`, `Exists` and `NotExists`, and the value is a text field. After the admin
  picks `plan`, `In`, `pro` and saves, the stored rule is `plan In [pro]`. With `MultiValue`
  `false`, the list takes one choice. With `Exists`, no value shows.
- **S-ADM-19 (existing rules).** Given an experiment with the rule `legacy-flag In [x, y]` (not in
  the catalog) and `platform In [ios, tv]` (`tv` not allowed), when the admin opens the edit
  page, then the drop-down shows "Custom..." with the text `legacy-flag` and the values `x, y`,
  a warning shows for `legacy-flag`, the platform list shows `ios` and `tv` selected, and a save
  without a change keeps both rules as they were. A rule with an operator that is not valid for
  its kind keeps that operator in the list.
- **S-ADM-20 (preview).** Given the catalog of S-ADM-17 and an experiment with the targeting
  `plan In [pro]`, when the admin picks `pro` in the list of `plan` and runs the preview for
  `user-42`, then the subject has the attribute `plan=pro` and the reason is not `NotTargeted`.
  The platform field is a list of `ios`, `android` and `web`.
- **S-ADM-21 (browser).** Given the packed module in an AdminKit host with a catalog, when the
  admin opens the edit page, then the stylesheet loads, the selects have a border or a
  background, and the page has no horizontal scroll at 360 and 1280 pixels.
- **S-ADM-22 (editor layout).** Given a draft experiment, when the admin opens the edit page,
  then the sections show, the weights show in percent, and the total chip reads "Total 100 %".
  When the admin types weights that add up to 90 %, then the total reads "Total 90 %", a message
  says the weights do not add up to 100 %, and Save is disabled with that reason. When the admin
  picks "Split evenly", the weights add up to 100 % again. When the admin changes a field and
  follows a link, a confirm dialog asks to stay or leave. A new rule shows as a card "Rule 1" and
  the second rule has an "or" divider before it.

- **S-ADM-23 (pages on the kit).** Given the list, when an experiment is Running, then its status
  shows as a chip with an icon and the text "Running". Given a filter with no match, then the page
  says "No experiments with this status." Given an admin who may edit and an empty store, then the
  empty state links to the create page. Given the details page, when the admin picks Stop, then a
  confirm dialog with a required reason opens, and Cancel changes nothing; Pause takes an optional reason.
  Given a forced variant row, then its remove button is labelled "Remove forced variant for
  {subject}". Given the preview page with no subject, then Preview is disabled and the text
  "Enter a subject ID to preview." shows. The packed-host browser test checks every page and
  dialog at 360 and 1280 pixels (borders, no native select, icon buttons of at least 40 pixels,
  no horizontal scroll).

## 6. Requirement to scenario map

Each requirement has one or more scenarios. A pull request that adds a requirement adds a row.

| Requirement | Scenarios |
|---|---|
| R-1 | S-DEF-1, S-LIFE-1 |
| R-2 | S-DEF-3, S-DEF-6, S-LIFE-9 |
| R-3 | S-DEF-7 |
| R-4 | S-DEF-3, S-DEF-4, S-DEF-7 |
| R-5 | S-DEF-2 |
| R-6 | S-DEF-5, S-DEF-7 |
| R-7 | S-DEF-3 |
| R-8 | S-DEF-1, S-DEF-7 |
| R-9 | S-DEF-3 |
| R-10, R-11 | S-LIFE-1, S-LIFE-2, S-LIFE-3, S-LIFE-10 |
| R-12 | S-LIFE-4, S-LIFE-10 |
| R-13 | S-LIFE-5, S-LIFE-6 |
| R-14 | S-LIFE-7, S-ASN-11 |
| R-15 | S-LIFE-8, S-EF-2 |
| R-16 | S-ASN-2 |
| R-17, R-20 | S-ASN-1, S-ASN-10 |
| R-17a | S-ASN-1a |
| R-18 | S-ASN-7, S-ASN-8, S-ASN-9 |
| R-19 | S-ASN-3, S-ASN-4, S-ASN-5, S-ASN-6, S-ASN-12 |
| R-21 | S-TGT-1, S-TGT-5 |
| R-22, R-24 | S-TGT-2, S-TGT-3, S-TGT-4, S-TGT-7, S-TGT-9 |
| R-23 | S-TGT-2, S-TGT-3 |
| R-25 | S-TGT-3, S-TGT-4, S-TGT-8 |
| R-26 | S-TGT-5, S-TGT-9 |
| R-27 | S-TGT-6, S-TGT-7, S-TGT-8, S-TGT-9 |
| R-28 | S-TGT-10, S-TGT-11 |
| R-29 | S-FRC-5, S-FRC-6 |
| R-30 | S-FRC-1, S-FRC-2, S-FRC-3, S-FRC-7 |
| R-31 | S-FRC-4 |
| R-31a | S-FRC-8, S-ADM-8, S-ADM-9, S-ADM-15, S-ADM-16 |
| R-32 | S-EVAL-1, S-EVAL-2, S-FRC-2, S-TGT-2, S-ASN-9 |
| R-33 | S-EVAL-6 |
| R-34 | S-EVAL-3 |
| R-35 | S-EVAL-4, S-EVAL-5, S-EVAL-7, S-TGT-8 |
| R-36 | S-CACHE-1 |
| R-36a | S-API-1, S-API-7 |
| R-36b | S-EXP-1a |
| R-37, R-38 | S-EXP-1, S-EXP-1a |
| R-39 | S-EXP-1, S-EVAL-6, S-EXP-7 |
| R-40 | S-EXP-2, S-EXP-3, S-EVAL-3 |
| R-41 | S-EXP-4 |
| R-42 | S-EXP-5, S-EXP-6, S-EXP-7 |
| R-43 | S-LIFE-1 to S-LIFE-15, S-FRC-8 |
| R-44 | S-DEF-2, S-DEF-6, S-LIFE-3, S-LIFE-8, S-LIFE-12 |
| R-45 | S-CACHE-6, S-CACHE-9, S-CACHE-14 |
| R-46 | S-LIFE-13, S-ADM-4 |
| R-46a | S-ASN-13, S-ASN-14, S-ASN-15 |
| R-46b | S-LIFE-15, S-ADM-7 |
| R-31b | S-PRIV-1 to S-PRIV-4 |
| R-47, R-48 | S-STORE-1, S-EF-1, S-EF-3 |
| R-49 | S-CACHE-1 |
| R-50 | S-CACHE-2, S-CACHE-3, S-CACHE-5, S-CACHE-8 |
| R-51 | S-CACHE-4 |
| R-52 | S-CACHE-6, S-CACHE-7 |
| R-52a | S-LIFE-14, S-CACHE-9, S-CACHE-10, S-ADM-13 |
| R-52b | S-CACHE-10, S-API-17 |
| R-52c | S-CACHE-11, S-CACHE-13 |
| R-52d | S-CACHE-12, S-ADM-13 |
| R-53 | S-EF-1, S-EF-4, S-EF-5, S-EF-6 |
| R-54 | S-EF-2 |
| R-55 | S-API-1, S-API-3, S-API-4 |
| R-55a | S-API-13, S-API-15 |
| R-55b | S-API-14, S-API-15, S-API-16, S-API-17 |
| R-56 | S-API-2, S-API-8 |
| R-57 | S-API-10, S-API-11, S-API-12 |
| R-57a | S-API-8, S-API-9 |
| R-58 | S-API-5, S-API-10, S-API-11 |
| R-59 | S-API-1, S-API-6, S-API-8 |
| R-60 | S-API-7 |
| R-61 | S-ADM-5, S-ADM-15 |
| R-61h | S-ADM-22 |
| R-61i | S-ADM-23 |
| R-61a | S-ADM-7 |
| R-61b | S-ADM-8, S-ADM-9, S-ADM-12, S-ADM-15 |
| R-61c | S-ADM-14 |
| R-61d | S-ADM-13 |
| R-61e | S-ADM-17 |
| R-61f | S-ADM-18, S-ADM-19, S-ADM-21 |
| R-61g | S-ADM-20 |
| R-62 | S-ADM-1, S-ADM-5, S-ADM-11, S-ADM-16 |
| R-63 | S-ADM-2, S-ADM-6, S-ADM-8, S-ADM-10, S-ADM-13, S-ADM-15, S-ADM-16 |
| R-64 | S-ADM-3 |
| R-65 | S-EXP-4, S-CACHE-4, S-CACHE-12, S-EVAL-4 |
| R-66 | S-OBS-1 |

## 7. Out of scope for v1

See [ADR-0006](adr/0006-v1-scope.md): statistics engine, mutual exclusion layers, holdouts,
stored (sticky) assignments, multi-armed bandits, scheduled start and stop, feature flags,
client SDKs, and a winner rollout after the stop.

Also out of scope: a push to devices when assignments change. The library gives the building
blocks: the assignments tag (R-55a), the refresh on demand (R-52c) and the changed hook (R-52d).
The host sends the push.
