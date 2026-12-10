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
| `ExperimentKit.AdminKit` | `net10.0` | An AdminKit module to manage experiments (AdminKit 0.4.0 or later, which targets `net10.0` only) |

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
| Forced variant | A variant that an operator sets for one subject ID, for QA. |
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
  `ReshuffleAsync` (new salt), `PreviewAsync` and `EstimateReassignment`.
- R-44. Errors are exceptions that derive from `ExperimentKitException`:
  `ExperimentValidationException` (with the list of errors; each error has the path of the field,
  for example `Variants[1].Key`, and a message), `ExperimentNotFoundException`,
  `ExperimentConcurrencyException`, `InvalidExperimentStateException`,
  `DuplicateExperimentKeyException`.
- R-45. Every management write that succeeds invalidates the cache of the process.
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
    sink unless the query has `track=false`.
  - `POST {prefix}/exposures` (optional path, R-36b) with
    `{ "experiment": "<key>", "variant": "<key>" }`: the server evaluates the experiment again.
    It sends the exposure only if the variant is the same. Result: `204` when the exposure is
    sent; `409` with problem details when the variant is not the same.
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

### 4.11 AdminKit module

- R-61. `ExperimentKit.AdminKit` registers one AdminKit module with these pages: list (filter by
  status), create, edit, details with status actions, forced variants, and a preview tool
  (R-46).
- R-62. Permissions: `experiments.read`, `experiments.edit`, `experiments.lifecycle` (start,
  pause, resume, stop, reshuffle, delete draft; sensitive).
- R-63. Every write goes through `IExperimentManager` and the AdminKit action runner, so it has a
  confirmation, an audit entry and a permission check. Stop and reshuffle require a reason. An
  action without a reason is not run.
- R-64. The edit page of a `Running` or `Paused` experiment shows the estimate of R-46a before a
  weight, traffic or targeting change is saved: the moved share, the leaving or entering share,
  and a note when the targeting changed.

### 4.12 Observability

- R-65. Log event IDs are in the range 7000 to 7099. The list is in
  [architecture.md](architecture.md#logging).
- R-66. The meter `ExperimentKit` has the counter `experimentkit.evaluations` (tags
  `experiment`, `reason`) and the counter `experimentkit.exposures` (tags `experiment`,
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
- **S-OBS-1.** Given a `MeterListener` and a registered sink, when `user-42` is evaluated, then
  `experimentkit.evaluations` gets 1 with tags `experiment=checkout-button-color` and
  `reason=assigned`, and `experimentkit.exposures` gets 1 with `variant=control`. A `NotFound`
  evaluation adds 1 with `reason=notFound` and no exposure.

### 5.9 Storage

- **S-STORE-1.** Given the shared store test suite (create, get, list with filter, update with
  version check, lifecycle, forced variants, reshuffle, delete draft, change token after each
  write), when it runs on the in-memory store, then all tests pass.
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

### 5.11 AdminKit module

- **S-ADM-1.** Given an admin with `experiments.read` only, when the admin opens the list, then
  the list shows and the create and status actions do not show.
- **S-ADM-2.** Given an admin with `experiments.lifecycle`, when the admin stops an experiment with
  a reason, then the status is `Stopped` and the audit log has one entry with the reason.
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
| R-43 | S-LIFE-1 to S-LIFE-13 |
| R-44 | S-DEF-2, S-DEF-6, S-LIFE-3, S-LIFE-8, S-LIFE-12 |
| R-45 | S-CACHE-6 |
| R-46 | S-LIFE-13, S-ADM-4 |
| R-46a | S-ASN-13, S-ASN-14, S-ASN-15 |
| R-47, R-48 | S-STORE-1, S-EF-1, S-EF-3 |
| R-49 | S-CACHE-1 |
| R-50 | S-CACHE-2, S-CACHE-3, S-CACHE-5, S-CACHE-8 |
| R-51 | S-CACHE-4 |
| R-52 | S-CACHE-6, S-CACHE-7 |
| R-53 | S-EF-1, S-EF-4, S-EF-5 |
| R-54 | S-EF-2 |
| R-55 | S-API-1, S-API-3, S-API-4 |
| R-56 | S-API-2, S-API-8 |
| R-57 | S-API-10, S-API-11, S-API-12 |
| R-57a | S-API-8, S-API-9 |
| R-58 | S-API-5, S-API-10, S-API-11 |
| R-59 | S-API-1, S-API-6, S-API-8 |
| R-60 | S-API-7 |
| R-61 | S-ADM-5 |
| R-62 | S-ADM-1, S-ADM-5 |
| R-63 | S-ADM-2, S-ADM-6 |
| R-64 | S-ADM-3 |
| R-65 | S-EXP-4, S-CACHE-4, S-EVAL-4 |
| R-66 | S-OBS-1 |

## 7. Out of scope for v1

See [ADR-0006](adr/0006-v1-scope.md): statistics engine, mutual exclusion layers, holdouts,
stored (sticky) assignments, multi-armed bandits, scheduled start and stop, feature flags,
client SDKs, and a winner rollout after the stop.
