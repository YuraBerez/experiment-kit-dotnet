# Troubleshooting

Find the symptom, then do the checks in order.

## First: find the reason

The reason tells you which step of the evaluation stopped the assignment. To see it for one
user, use one of these:

- The AdminKit Preview page or the user tab ([AdminKit module](adminkit-module.md)).
- `IExperimentManager.PreviewAsync(key, subject)`. It gives the reason and the two buckets, and
  reads the store, not the cache.
- `GET /experiments/assignments/{key}?track=false` as the user. It gives the reason that the
  server gives now, and sends no exposure.

| Reason | Meaning | Check |
|---|---|---|
| `notFound` | No experiment has the key, or it is stopped | The key (lowercase, exact), the status |
| `notRunning` | The status is `Draft` or `Paused` | Start or resume it |
| `notTargeted` | The subject does not match the rules | The attributes of the subject (see below) |
| `notInTraffic` | The allocation bucket is not less than the traffic | The traffic. With 20%, 80% of the targeted users are out. |
| `unavailable` | The process has no snapshot. The first load failed. | The logs (event 7004), the database, the migrations |

## The client gets no assignment

1. **The list is empty.** `GET /experiments/assignments` lists only the experiments in which the
   user has a variant. Find the reason (above).
2. **`notTargeted`.**
   - The client does not send `X-Client-Platform` or `X-Client-Version`, or you changed the
     header names in the options. A missing attribute never matches, also for `NotIn`.
   - `country` is read only from `TrustedCountryHeader` or `EnrichSubject`. The default is no
     header, so a `country` rule matches nobody until you set one.
   - A custom attribute comes only from `EnrichSubject` or your resolver.
   - A version with more than 4 parts, or with a character that is not a digit or a dot before
     the `-` or `+` suffix, does not parse and does not match. For example `2.3.0 (45)` does not
     parse; send `2.3.0+45`.
3. **The experiment was just created or started on another server.** Wait for the change check
   interval (see "A change is not visible").
4. **`unavailable`.** See "Migrations".

## `400`, `401` or `403` from the endpoints

| Status | Cause | Fix |
|---|---|---|
| `401` | The request is not authenticated, and the group requires authorization | Send the token. For calls before sign-in, see [Anonymous users](anonymous-users.md). |
| `403` | Your default authorization policy rejects the user | Check the policy |
| `400` "No experiment subject" | The resolver gave no subject: no `sub` or `NameIdentifier` claim, an anonymous call with `AllowAnonymous()`, or a subject ID longer than 256 characters | Add the claim, or register a resolver |
| `400` on `POST /exposures` | The body is not JSON, or `experiment` or `variant` is not there | Send `{"experiment":"...","variant":"..."}` with `Content-Type: application/json` |
| `409` on `POST /exposures` | The variant is not the variant of the subject now | Send the variant from the last assignment. Refresh the assignments. |
| `404` on `POST /exposures` | The endpoint is not mapped | Set `MapExposureEndpoint = true` |

## Errors at start

| Error | Fix |
|---|---|
| `InvalidOperationException`: "No ISubjectResolver is registered. Call AddEndpoints()..." | Call `.AddEndpoints()` on the builder before `MapExperimentKit` |
| `InvalidOperationException`: "No experiment store is registered..." | Call `UseInMemoryStore()`, `UseSqlite`, `UsePostgreSql` or `UseSqlServer` on the builder |
| `OptionsValidationException`: "ChangeCheckInterval must be at least 1 second." | Set 1 second or more |
| Warning `ADMINKIT001` | Add `<RequiresAspNetWebAssets>true</RequiresAspNetWebAssets>` to the host project, then restore |

## A change is not visible

1. **Another server.** A write is visible at once only in the process that made it. Other
   processes see it after `ChangeCheckInterval` (default 10 seconds) plus one load. A process
   with no evaluations does not check. To make it faster, lower the interval (minimum 1 second)
   or use `IExperimentSnapshotRefresher.RefreshAsync` from a broadcast
   ([Server evaluation](server-evaluation.md#refresh-other-servers-at-once)).
2. **A change by hand in the database.** The change token is a change counter, the number of
   experiments, the sum of the versions and the last update time. An `UPDATE` that does not
   change `version` or `updated_at` is not seen until the process restarts. Do not edit the
   `experimentkit_` tables. Use `IExperimentManager` or the AdminKit module.
3. **The check fails.** The old snapshot stays. Look for the Warnings 7002 and 7003 in the logs.
4. **The client did not refresh.** The client sees the change at its next
   `GET /experiments/assignments`. A `304` means that the assignments of this user did not
   change.

## A user changed variant

ExperimentKit stores no assignment, so the variant changes only when an input changes:

- **The subject ID changed.** For example a sign-in (anonymous ID to user ID), or another case
  (`User-42` is not `user-42`). See [Anonymous users](anonymous-users.md#sign-in-changes-the-subject).
- **A weight changed.** The subjects in the changed part of the ranges move. Read the estimate
  before a change ([Experiments](experiments.md#change-a-running-experiment)).
- **A reshuffle.** All subjects get new buckets.
- **An attribute changed.** For example an app update moves a user out of a `VersionBelow`
  rule.
- **A forced variant was set or removed.**

## Sample-ratio mismatch

The exposure counts of the variants are not in the ratio of the weights (for example 52/48 for
50/50 with many users). Do not trust the result until you find the cause. Common causes:

1. **The exposure is sent at different moments for each variant.** For example on screen load for
   one variant and on a tap for the other, or a variant that crashes before it sends.
2. **Forced exposures are in the analysis.** Remove `reason = forced`.
3. **The deduplication is different.** Use the `deduplicationKey` as the insert ID for all events.
4. **The weights or the traffic changed during the experiment.** Analyze each period alone.
5. **A reshuffle.** Use the exposures of one epoch only (the epoch is in the deduplication key).
6. **Users with two subject IDs** (sign-in, two devices) are counted in two variants. Remove the
   users who have exposures of two variants.
7. **Client-chosen subject IDs.** A client can try IDs until it gets one variant.
8. **A cache on the client.** An old app version keeps an old assignment for a long time. Refresh
   at start and in the foreground.

The bucket hash has a bias of less than 3 × 10⁻⁶ between buckets, so it does not cause a
visible mismatch.

## Exposures are counted two times

- The client sends the exposure, and the server sink also gets it. The server sink gets an
  exposure from `EvaluateAsync`, from `GET {prefix}/assignments/{key}` (without `?track=false`)
  and from `POST {prefix}/exposures`. Use one path for each experiment.
- The client sends the exposure at each screen view. Send one for each deduplication key.

## Migrations

| Symptom | Fix |
|---|---|
| `relation "experimentkit_experiments" does not exist` (or the same error on SQL Server or SQLite), evaluations give `unavailable` | Apply the migrations: `MigrateExperimentKitAsync()` or an SQL script ([Getting started](getting-started.md#4-apply-the-migrations)) |
| Your migrations and the ExperimentKit migrations conflict | They do not share a history table. ExperimentKit uses `experimentkit_migrations_history`. Do not add the ExperimentKit tables to your `DbContext`. |
| `dotnet ef migrations script` cannot find the context | Add `Microsoft.EntityFrameworkCore.Design` to the startup project, register the store in the app, and use `--context ExperimentKitDbContext` |
| "Generating idempotent scripts for migrations is not currently supported for SQLite" | Remove `--idempotent` for SQLite |
| The tables are in the wrong schema | The tables use the default schema of the connection. For PostgreSQL, set `Search Path` in the connection string. For SQL Server, set the default schema of the database user. |
| Two replicas apply the migrations at the same time | Apply them in one deploy step, not at the start of each replica |

## The AdminKit module

| Symptom | Cause | Fix |
|---|---|---|
| `403` or "access denied" on an Experiments page | The admin does not have the permission of the page | Give `experiments.read` (or `experiments.edit` for create and edit) |
| The status actions or the forced-variant actions do not show, or fail | `experiments.lifecycle` and `experiments.forced` are in no built-in role | Make a custom role with them ([permissions](adminkit-module.md#permissions)) |
| An action asks for MFA | `experiments.forced` and `experiments.lifecycle` are sensitive | Pass the TOTP step in this session |
| "Apply now" does not show | No `IAssignmentsChangedNotifier`, no `experiments.edit`, or the experiment is stopped | Register a notifier |
| The "Experiments" tab does not show on a user | The admin does not have `experiments.read`, or the user type is not `UserType` | Check the permission and the option |
| The tab shows another variant than the app | The tab has no attributes, or another subject ID | Set `ResolveSubjectAsync` (it gets the `IServiceProvider` of the Blazor circuit scope for your own services) |
| A rule never matches, and the editor shows a warning for the attribute | The attribute name is not in the catalog, and the app never sets that name (often a typo) | Pick the attribute from the list, or add it to `ExperimentKitAdminOptions.Attributes` ([attribute catalog](adminkit-module.md#targeting-attributes)) |
| `AddExperimentKitAdmin` throws `InvalidOperationException` about an attribute | The catalog has a duplicate or empty name, a name of more than 64 characters, or wrong allowed values | Fix the entry that the message names |
| An update removed the forced variants | The definition did not copy `ForcedVariants` | Build it with `ExperimentDefinition.From(current)` |
| The pages have no style, or the admin does not start | `RequiresAspNetWebAssets` is not set | Set it, then restore |

## `NU1608` and other version warnings

`ExperimentKit.AdminKit` 0.2.0 and earlier depend on `AdminKit` `[0.4.0, 0.6.0)`. If your host
references AdminKit 0.6.0 or later, restore gives:

```text
warning NU1608: Detected package version outside of dependency constraint:
ExperimentKit.AdminKit 0.2.0 requires AdminKit (>= 0.4.0 && < 0.6.0) but version AdminKit 0.6.0 was resolved.
```

With `TreatWarningsAsErrors`, it is an error. Do not suppress it: the module API of AdminKit can
change in a minor version, and the module can then fail at run time. Update to `ExperimentKit.AdminKit` 0.2.1 or later for AdminKit 0.6, or 0.2.2 or later for AdminKit 1.x, or use AdminKit 0.4 or 0.5.

The other ExperimentKit packages depend on the core packages at the exact version (`[0.1.0]`).
If restore gives `NU1608` or `NU1605` for an `ExperimentKit` package, install all ExperimentKit
packages at the same version.

## The payload is a string on the client

`Variant.Payload` must be a JSON value. `"""{"color":"green"}"""` gives the object
`{"color":"green"}` on the client. The text `green` is not valid JSON, so the validation
rejects it. The text `"green"` (with the quotes) gives the JSON string `"green"`. The library
writes the payload as it is, without a change.
