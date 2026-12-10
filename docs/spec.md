# ExperimentKit v1 specification

Status: ACCEPTED (owner decisions of 2026-12-10)

This document gives the requirements of ExperimentKit v1 and the scenarios that the tests must
prove. Each scenario has a number (`S-<area>-<n>`). A test that proves a scenario has the
scenario number in its name or in a comment, so a reviewer can find it.

Architecture: [architecture.md](architecture.md). Decisions: [adr/](adr/README.md). Work split:
[plans/v1.md](plans/v1.md).

## 1. Purpose

ExperimentKit runs A/B experiments in an ASP.NET Core host. It does these things:

- It keeps experiment definitions: variants, weights, traffic, targeting and status.
- It gives each subject (a user or a device) a variant. The same subject gets the same variant
  each time, with no stored assignment.
- It tells the host when a subject sees a variant (an exposure). The host sends the exposure to
  its analytics tool.
- It lets an operator change experiments at run time, without a deploy.

ExperimentKit does not calculate results. The analytics tool of the host joins exposures with
its own events and calculates the metrics.

## 2. Packages

| Package | Targets | Contents |
|---|---|---|
| `ExperimentKit` | `net8.0`, `net10.0` | Model, validation, assignment, targeting, evaluator, management service, cache, store and exposure abstractions, in-memory store, DI registration |
| `ExperimentKit.AspNetCore` | `net8.0`, `net10.0` | Client endpoints (assignments, exposures) and the subject resolver |
| `ExperimentKit.EntityFrameworkCore` | `net8.0`, `net10.0` | `ExperimentKitDbContext` and the EF Core store (provider-neutral) |
| `ExperimentKit.EntityFrameworkCore.PostgreSql` | `net8.0`, `net10.0` | PostgreSQL registration and migrations |
| `ExperimentKit.EntityFrameworkCore.SqlServer` | `net8.0`, `net10.0` | SQL Server registration and migrations |
| `ExperimentKit.EntityFrameworkCore.Sqlite` | `net8.0`, `net10.0` | SQLite registration and migrations |
| `ExperimentKit.AdminKit` | `net10.0` | An AdminKit module to manage experiments (AdminKit targets `net10.0` only) |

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
| Targeting | Rules on subject attributes. Only a subject that matches the rules can enter the experiment. |
| Forced variant | A variant that an operator sets for one subject ID, for QA. |
| Exposure | The event "subject X saw variant Y of experiment Z". |
| Assignment | The result of an evaluation: the variant (or none) and the reason. |

## 4. Requirements

### 4.1 Experiment definition

- R-1. An experiment has: `Key`, `Name`, `Description` (optional), `Status`, `Salt`,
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
  hexadecimal characters when the caller does not give one.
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
- R-14. The salt can change only in `Draft` and `Paused`. A salt change gives all subjects new
  buckets (a reshuffle).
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
  attribute name is a custom attribute and comes from `ExperimentSubject.Attributes`.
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
  missing attribute.
- R-28. The validation of a definition rejects an unknown operator, a wrong number of values, and
  a version or number value that cannot be parsed. An experiment has 50 rules or fewer, and a
  rule has 20 conditions or fewer.

### 4.5 Forced variants

- R-29. `ForcedVariants` maps a subject ID to a variant key of the experiment. An experiment has
  1000 forced variants or fewer.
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
  is not null) and `DeduplicationKey` (R-39).
- R-34. `EvaluateAllAsync(subject)` gives the assignments of all experiments for which the
  subject has a variant (`Assigned` or `Forced`). It does not give the experiments that the
  subject is not in, so a client cannot see the keys of other experiments.
- R-35. Evaluation never throws for a problem with the data or the store. If the store is not
  available and the cache has no snapshot, the reason is `Unavailable` and the variant is null.
  The host then shows its default experience. Evaluation throws only for a null argument or a
  subject ID that is empty or longer than 256 characters (`ArgumentException`).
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
- R-38. `ExposureEvent` has `ExperimentKey`, `VariantKey`, `SubjectId`, `Reason` (`Assigned` or
  `Forced`), `OccurredAt` (UTC, from `TimeProvider`) and `DeduplicationKey`.
- R-39. `DeduplicationKey` is `key + ":" + variantKey + ":" + subjectId`. It is the same for all
  exposures of one subject to one variant. `ExperimentAssignment` has it too (null when the
  subject is not in the experiment), so a client gets it with the assignment. The client or the
  sink gives it to the analytics tool as the idempotency key of the event, when the tool supports
  one.
- R-40. `EvaluateAsync` sends an exposure when the subject is in the experiment, unless the
  caller sets `EvaluationOptions.TrackExposure = false`. `EvaluateAllAsync` sends no exposure. A
  caller uses `TrackExposureAsync(assignment, subject)` when the subject sees the variant.
- R-41. An exception from the sink is logged (Warning) and does not go to the caller. The library
  does not retry. The sink must return quickly; a sink that sends over the network puts the event
  in a queue and sends it in the background.
- R-42. The optional decorator `AddExposureDeduplication(window, capacity)` drops an exposure
  when the same `DeduplicationKey` went to the sink less than `window` ago in the same process.
  It keeps `capacity` keys or fewer and removes the oldest key first. Defaults: 1 hour, 100000
  keys. It is off by default. It is a cost control, not a guarantee: other processes and a
  restart send the exposure again.

### 4.8 Management

- R-43. `IExperimentManager` has: `CreateAsync`, `GetAsync`, `ListAsync` (filter by status),
  `UpdateAsync` (with the expected version), `StartAsync`, `PauseAsync`, `ResumeAsync`,
  `StopAsync`, `DeleteDraftAsync`, `SetForcedVariantAsync`, `RemoveForcedVariantAsync`,
  `ReshuffleAsync` (new salt).
- R-44. Errors are exceptions that derive from `ExperimentKitException`:
  `ExperimentValidationException` (with the list of errors), `ExperimentNotFoundException`,
  `ExperimentConcurrencyException`, `InvalidExperimentStateException`,
  `DuplicateExperimentKeyException`.
- R-45. Every management write that succeeds invalidates the cache of the process.
- R-46. `IExperimentManager.PreviewAsync(key, subject)` gives the assignment that the subject
  would get, with the buckets, and sends no exposure. It reads the store, not the cache, so an
  operator sees the effect of a change at once.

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
  in one step.
- R-51. If the check or the load fails, the old snapshot stays, the error is logged (Warning) and
  the next check is after the interval.
- R-52. A change in one process is visible in all other processes after the change check
  interval plus the load time, or sooner. A change through `IExperimentManager` is visible in its
  own process at once (R-45).
- R-53. The EF Core store keeps the data in its own `ExperimentKitDbContext` with tables that
  start with `experimentkit_`. Each provider package ships the migrations for its provider
  (ADR-0005). The host applies them with `MigrateExperimentKitAsync()` or with an SQL script.
- R-54. The EF Core store uses optimistic concurrency on `Version` (R-15). Each management
  operation is one `SaveChanges` call. Reads use `AsNoTracking`.

### 4.10 ASP.NET Core endpoints

- R-55. `app.MapExperimentKit(prefix)` maps these endpoints and returns the route group:
  - `GET {prefix}/assignments`: the result of `EvaluateAllAsync`, with the deduplication key of
    each assignment. No exposure. This is the primary client endpoint (R-36a).
  - `GET {prefix}/assignments/{key}`: the result of `EvaluateAsync`. It sends an exposure unless
    the query has `track=false`.
  - `POST {prefix}/exposures` (optional path, R-36b) with `{ "experiment": "<key>", "variant": "<key>" }`: the server
    evaluates the experiment again. It sends the exposure only if the variant is the same.
    Result: `204` when the exposure is sent; `409` with problem details when the variant is not
    the same.
- R-56. The endpoints require authorization by default (`RequireAuthorization()` with the default
  policy). The host must call `AllowAnonymous()` on the group to permit anonymous subjects.
- R-57. `ISubjectResolver` makes the `ExperimentSubject` from the request. The default resolver
  takes the subject ID from the `sub` or `NameIdentifier` claim, and `platform`, `appVersion`
  and `country` from headers (names in `ExperimentKitEndpointOptions`). The host can add
  attributes (for example `plan=premium`) with an async callback, or replace the resolver.
- R-58. The endpoints never read custom attributes from the request body or the query. Only the
  host resolver sets custom attributes, so a client cannot target itself.
- R-59. When the resolver gives no subject, the result is `400` with problem details. Responses
  have `Cache-Control: no-store`.
- R-60. JSON names are camelCase. Reasons are camelCase strings (`assigned`, `forced`,
  `notFound`, …).

### 4.11 AdminKit module

- R-61. `ExperimentKit.AdminKit` registers one AdminKit module with these pages: list (filter by
  status), create, edit, details with status actions, forced variants, and a preview tool
  (R-46).
- R-62. Permissions: `experiments.read`, `experiments.edit`, `experiments.lifecycle` (start,
  pause, resume, stop, reshuffle, delete draft; sensitive).
- R-63. Every write goes through `IExperimentManager` and the AdminKit action runner, so it has a
  confirmation, an audit entry and a permission check. Stop and reshuffle require a reason.
- R-64. The edit page of a `Running` experiment shows a warning before a weight or traffic
  change. The warning gives the part of the subjects that get a new variant or leave the
  experiment (section 5.3).

### 4.12 Observability

- R-65. Log event IDs are in the range 7000 to 7099. The list is in
  [architecture.md](architecture.md#logging).
- R-66. The meter `ExperimentKit` has the counter `experimentkit.evaluations` (tags
  `experiment`, `reason`) and the counter `experimentkit.exposures` (tags `experiment`,
  `variant`). They use `System.Diagnostics.Metrics` and add no package dependency.

## 5. Scenarios

Shared example: experiment `checkout-button-color`, salt `a1b2c3d4e5f60708`, variants
`control` (5000) and `green` (5000), traffic 10000, no targeting, status `Running`.

### 5.1 Definition and validation

- **S-DEF-1.** Given a definition with key `checkout-button-color`, two variants with weights 5000
  and 5000, and no salt, when the operator creates it, then the experiment has status `Draft`,
  `Version` 1 and a salt of 16 hexadecimal characters.
- **S-DEF-2.** Given a definition with weights 5000 and 4000, when the operator creates it, then
  `ExperimentValidationException` lists the weight sum error.
- **S-DEF-3.** Given a definition with the key `Checkout Button`, one variant and traffic 10001,
  when the operator creates it, then one exception lists three errors: key, variant count and
  traffic.
- **S-DEF-4.** Given a definition with two variants that have the key `control`, when the
  operator creates it, then the validation rejects the duplicate variant key.
- **S-DEF-5.** Given a variant payload `{"color":` (not valid JSON), when the operator creates the
  experiment, then the validation rejects the payload.
- **S-DEF-6.** Given an experiment `checkout-button-color` exists, when the operator creates
  another experiment with the same key, then `DuplicateExperimentKeyException` occurs.

### 5.2 Lifecycle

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
- **S-LIFE-7.** Given a `Running` experiment, when the operator changes the salt, then
  `InvalidExperimentStateException` occurs. Given the same experiment `Paused`, the reshuffle is
  saved.
- **S-LIFE-8.** Given an experiment with `Version` 3, when two operators update it with expected
  version 3, then the first update is saved and the second gives
  `ExperimentConcurrencyException`.
- **S-LIFE-9.** Given a deleted draft with the key `onboarding-flow`, when the operator creates a
  new experiment with that key, then the create succeeds. Given a stopped experiment with that
  key instead, the create gives `DuplicateExperimentKeyException`.

### 5.3 Assignment and stability

- **S-ASN-1.** Given the hash inputs of R-20, when the library calculates the buckets, then they
  are the hashes and buckets of the table.
- **S-ASN-1a.** Given the published MurmurHash3 x86 32-bit reference vectors (ADR-0003), when the
  library hashes each input with its seed, then each result is the reference value.
- **S-ASN-2.** Given the shared example and subject `user-42` (variant bucket 1106), when the
  subject is evaluated 1000 times, in new processes and on all target frameworks, then the
  variant is `control` each time.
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
- **S-ASN-11.** Given a reshuffle (new salt), when the subjects are evaluated again, then about
  half of the subjects of a 50/50 experiment get the other variant.
- **S-ASN-12.** Given a variant with weight 0, when 100000 subjects are evaluated, then no subject
  gets it.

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
  `DE` has `plan=premium`, then it matches (OR between rules).
- **S-TGT-6.** Given a rule `country NotIn [DE]`, when a subject has no country, then it does not
  match (R-27).
- **S-TGT-7.** Given a rule `beta NotExists`, when a subject has no `beta` attribute, then it
  matches.
- **S-TGT-8.** Given a rule `appVersion VersionAtLeast 2.0`, when the subject has the version
  `latest`, then it does not match and evaluation does not throw.
- **S-TGT-9.** Given a rule `sessions NumberAtLeast 3`, when a subject has `sessions=3`, then it
  matches. When it has `sessions=abc`, it does not match.
- **S-TGT-10.** Given a definition with a condition `appVersion VersionAtLeast x.y`, when the
  operator saves it, then the validation rejects it.

### 5.5 Forced variants

- **S-FRC-1.** Given a `Draft` experiment with `qa-user-1 → green`, when `qa-user-1` is
  evaluated, then the variant is `green` and the reason is `Forced`.
- **S-FRC-2.** Given a `Running` experiment with targeting `country In [UA]`, traffic 0 and
  `qa-user-1 → control`, when `qa-user-1` from `DE` is evaluated, then the variant is `control`
  and the reason is `Forced`.
- **S-FRC-3.** Given a `Stopped` experiment with a forced variant, when the subject is evaluated,
  then the reason is `NotFound`.
- **S-FRC-4.** Given a forced variant for `qa-user-1`, when the exposure is sent, then the
  exposure reason is `Forced`.
- **S-FRC-5.** Given a forced variant with a variant key that the experiment does not have, when
  the operator saves it, then the validation rejects it.

### 5.6 Evaluation

- **S-EVAL-1.** Given no experiment with the key `unknown`, when it is evaluated, then the reason
  is `NotFound`, the variant is null and no exposure is sent.
- **S-EVAL-2.** Given a `Paused` experiment, when a subject without a forced variant is
  evaluated, then the reason is `NotRunning`.
- **S-EVAL-3.** Given three running experiments and a subject that is in two of them, when
  `EvaluateAllAsync` runs, then it gives two assignments and sends no exposure.
- **S-EVAL-4.** Given a store that throws on each call and no snapshot, when a subject is
  evaluated, then the reason is `Unavailable` and the call does not throw.
- **S-EVAL-5.** Given a subject ID that is empty, when it is evaluated, then `ArgumentException`
  occurs.

### 5.7 Exposures

- **S-EXP-1.** Given the shared example, when `user-42` is evaluated with the default options,
  then the sink gets one exposure with key `checkout-button-color`, variant `control`, reason
  `Assigned` and deduplication key `checkout-button-color:control:user-42`.
- **S-EXP-1a.** Given no registered sink, when `user-42` is evaluated with the default options,
  then the evaluation succeeds and no exposure leaves the server.
- **S-EXP-2.** Given `TrackExposure = false`, when the subject is evaluated, then the sink gets no
  exposure.
- **S-EXP-3.** Given a subject that is not targeted, when it is evaluated, then the sink gets no
  exposure.
- **S-EXP-4.** Given a sink that throws, when a subject is evaluated, then the call gives the
  assignment and a Warning is logged.
- **S-EXP-5.** Given `AddExposureDeduplication(1 h, 100000)`, when the same subject is evaluated
  three times in 10 minutes, then the sink gets one exposure. After 61 minutes (fake
  `TimeProvider`), the sink gets a second exposure.
- **S-EXP-6.** Given deduplication with capacity 2, when three different subjects are exposed and
  then the first subject again, then the sink gets four exposures (the first key was removed).

### 5.8 Cache and change propagation

- **S-CACHE-1.** Given a loaded snapshot, when 1000 evaluations run in the check interval, then
  the store is read once (the first load).
- **S-CACHE-2.** Given a snapshot older than the interval and a changed token, when a subject is
  evaluated, then the evaluation uses the old snapshot, and an evaluation after the background
  load uses the new snapshot.
- **S-CACHE-3.** Given a snapshot older than the interval and the same token, when the check
  runs, then the store does not load the experiments again.
- **S-CACHE-4.** Given a failing store and a snapshot, when the check runs, then the old snapshot
  stays and a Warning is logged.
- **S-CACHE-5.** Given 50 parallel evaluations when the snapshot is old, then one check runs.
- **S-CACHE-6.** Given a change through `IExperimentManager`, when the same process evaluates at
  once, then the evaluation uses the new definition.
- **S-CACHE-7.** Given two evaluator instances on one database (two processes), when the first
  changes the weights, then the second uses the new weights after the change check interval.

### 5.9 EF Core storage

- **S-EF-1.** Given each provider (PostgreSQL, SQL Server, SQLite), when the migrations are
  applied to an empty database, then the store passes the shared store test suite (create, get,
  list, update, lifecycle, forced variants, delete draft, change token).
- **S-EF-2.** Given two contexts that load version 3, when both save, then the second save gives
  `ExperimentConcurrencyException`.
- **S-EF-3.** Given any write, when the change token is read again, then it is different.
- **S-EF-4.** Given the migrations of a provider package, when `dotnet ef migrations
  has-pending-model-changes` runs, then it reports no change (a CI check).

### 5.10 Endpoints

- **S-API-1.** Given an authenticated user `user-42` in the shared example, when the client calls
  `GET /experiments/assignments`, then the response is `200` with one assignment `control`, the
  deduplication key `checkout-button-color:control:user-42` and `Cache-Control: no-store`, and no
  exposure is sent.
- **S-API-2.** Given no authentication and no `AllowAnonymous()`, when the client calls an
  endpoint, then the response is `401`.
- **S-API-3.** Given `GET /experiments/assignments/checkout-button-color`, when it runs, then the
  sink gets one exposure. With `?track=false`, it gets none.
- **S-API-4.** Given `POST /experiments/exposures` with variant `control` for `user-42`, then the
  response is `204` and the sink gets one exposure. With variant `green`, the response is `409`
  and the sink gets none.
- **S-API-5.** Given a request with the query `?plan=premium` and a body attribute, when the
  subject is resolved, then the subject has no `plan` attribute.
- **S-API-6.** Given a resolver that gives no subject, when the client calls an endpoint, then the
  response is `400` with problem details.

### 5.11 AdminKit module

- **S-ADM-1.** Given an admin with `experiments.read` only, when the admin opens the list, then
  the list shows and the create and status actions do not show.
- **S-ADM-2.** Given an admin with `experiments.lifecycle`, when the admin stops an experiment with
  a reason, then the status is `Stopped` and the audit log has one entry with the reason.
- **S-ADM-3.** Given a `Running` 50/50 experiment, when the admin changes the weights to
  2000/8000, then the page shows that about 30 % of the subjects get a new variant, before the
  save.
- **S-ADM-4.** Given the preview tool, when the admin enters `user-42` and country `UA`, then the
  page shows the variant, the reason and both buckets, and no exposure is sent.

## 6. Out of scope for v1

See [ADR-0006](adr/0006-v1-scope.md): statistics engine, mutual exclusion layers, holdouts,
stored (sticky) assignments, multi-armed bandits, scheduled start and stop, feature flags,
client SDKs, and a winner rollout after the stop.
