# Assignment and exposure contract

This guide states what ExperimentKit promises about two things: which variant a subject gets, and
what an exposure looks like. Your analysis, your data warehouse and your clients can depend on
these rules. [ADR-0010](../adr/0010-1x-compatibility-policy.md) says that 1.x does not break
them. Before 1.0, a minor release can break them, and the [CHANGELOG](../../CHANGELOG.md) lists
each break.

## Assignment stability

A subject gets the same variant for the same experiment definition, salt, epoch and subject ID.
This holds on each request, on each server, in each process and in each 1.x version. No stored
assignment is needed: the variant is a function of its inputs.

These inputs are the contract. A change to any of them can move a subject:

| Input | Who changes it |
|---|---|
| Salt (and so the epoch) | An operator, with a reshuffle. All subjects get new buckets. |
| Traffic | An operator. A raise adds subjects and moves none. A cut removes subjects and moves none to another variant. |
| Variant weights and order | An operator. A weight change moves only the subjects in the part of the range that changes owner. The editor shows the moved part before the save. |
| Subject ID | Your host. A user that gets a new ID is a new subject. |
| Forced variant | An operator. It wins over the hash for one subject ID. |

ExperimentKit itself does not change the variant of a subject in a minor or patch release.

## The hash contract

The bucket is a public formula ([ADR-0003](../adr/0003-assignment-algorithm.md)). You can
calculate it outside .NET ([Bucketing outside .NET](bucketing-outside-dotnet.md)).

```text
bucket = MurmurHash3_x86_32( UTF8(salt + ":" + key + ":" + purpose + ":" + subjectId), seed = 0 ) mod 10000
```

- The hash is MurmurHash3, x86 variant, 32-bit unsigned result, seed 0. Blocks are little-endian.
- There are two purposes with independent buckets. `allocation` decides if the subject is in the
  traffic: the subject is in when `bucket < TrafficBasisPoints`. `variant` decides the variant:
  the first variant, in definition order, for which the bucket is less than the sum of its
  weight and the weights before it.
- The subject ID is used byte for byte as UTF-8: no trim, no case change, no normalization. It is
  not empty and it is 256 UTF-16 characters or fewer.
- The salt and the key cannot contain `:`.
- The test vectors of the hash are in ADR-0003 and in the spec (R-20).

You can check the bucket of one subject in .NET:

```csharp
using ExperimentKit;

int bucket = BucketHasher.GetBucket("a1b2c3d4e5f60708", "checkout-button-color",
    BucketHasher.VariantPurpose, "user-42");   // 1106
```

A change to the hash input, the seed, the modulus, the cumulative ranges, the two purposes or
the test vectors is a breaking change. It needs a new major version.

## Why a variant can be missing

The evaluator checks these steps in order. The first one that applies gives the `reason`:

| Reason | Meaning | `variant` |
|---|---|---|
| `notFound` | No experiment with the key, or it is `Stopped` | `null` |
| `forced` | The subject ID has a forced variant | the forced variant |
| `notRunning` | The status is not `Running` | `null` |
| `notTargeted` | The subject does not match the targeting | `null` |
| `notInTraffic` | The subject is not in the traffic | `null` |
| `assigned` | The subject is in, with the variant of the hash | the variant |
| `unavailable` | The store is not available and the cache has no snapshot | `null` |

A client shows the default experience when `variant` is `null`.

## The assignment on the wire

`GET {prefix}/assignments` gives only the experiments in which the subject has a variant
(`assigned` or `forced`). The body is an envelope object with the array in `assignments`, not a
bare array:

```json
{"assignments":[{"experiment":"checkout-button-color","variant":"control","payload":{"color":"blue"},"reason":"assigned","deduplicationKey":"checkout-button-color:1:control:user-42"}]}
```

`GET {prefix}/assignments/{key}` gives one result for any reason. The body is one object, not an
envelope. It has the same fields and also `inExperiment`. This endpoint sends an exposure to the
server sink by default, when the subject is in the experiment. Add `?track=false` to send none.
The list endpoint never sends an exposure.

The field names, types and meaning are a contract. A new field can be added in a minor release.
The golden files in `tests/ExperimentKit.AspNetCore.Tests/Golden/` pin the JSON.

| Field | Type | Meaning |
|---|---|---|
| `experiment` | string | The experiment key |
| `variant` | string or `null` | The variant key |
| `payload` | JSON or `null` | The payload of the variant, as JSON (not as a string) |
| `reason` | string | One of the reasons above, in camel case |
| `inExperiment` | boolean | `true` when `variant` is not `null` (single result only) |
| `deduplicationKey` | string or `null` | The key of the exposure. `null` when the subject is not in the experiment. |

## The exposure event

An exposure says that a subject saw a variant. On the client path the client builds the event
from the assignment. On the server path ExperimentKit gives an `ExposureEvent` to your
`IExposureSink`:

| Member | Type | Meaning |
|---|---|---|
| `ExperimentKey` | `string` | The experiment key |
| `Epoch` | `int` | The epoch of the experiment. It starts at 1 and grows with each reshuffle. |
| `VariantKey` | `string` | The variant that the subject saw |
| `SubjectId` | `string` | The subject ID |
| `Reason` | `AssignmentReason` | `Assigned` or `Forced` |
| `OccurredAt` | `DateTimeOffset` | UTC, from `TimeProvider` |
| `DeduplicationKey` | `string` | The key below |

`EvaluateAsync` sends an exposure when the subject is in the experiment, unless
`EvaluationOptions.TrackExposure` is `false`. `EvaluateAllAsync` sends none. Call
`TrackExposureAsync(assignment, subject)` when the subject really sees the variant. An exception
in the sink is logged (event 7001) and does not reach the caller. The library does not retry.

Remove the exposures with the reason `forced` from your analysis: they are QA subjects.

## The deduplication key

```text
deduplicationKey = key + ":" + epoch + ":" + variantKey + ":" + subjectId
```

Example: `checkout-button-color:1:control:user-42`.

- The key is the same for all exposures of one subject to one variant in one epoch. Send it to
  your analytics tool as the idempotency key of the event (for example `insert_id`).
- A reshuffle adds 1 to the epoch, so the keys change. A tool that deduplicates on the key keeps
  the first exposure after the reshuffle, also if the variant is the same.
- The key does not contain the salt. A subject that moves to another variant (after a weight
  change) gets a new key, and the analysis sees both exposures.
- `AddExposureDeduplication` drops a repeated key in the sink path, in one process only. It
  limits cost. It does not guarantee one event for each key.
- The format is a contract. A change moves your analytics data. Do not parse the key. Read the
  fields of the event when you need them.

## Where the rules come from

The spec: R-17 to R-23 (assignment), R-33 to R-42 (evaluation and exposure). The decisions:
[ADR-0003](../adr/0003-assignment-algorithm.md) (hash),
[ADR-0010](../adr/0010-1x-compatibility-policy.md) (what 1.x keeps).
