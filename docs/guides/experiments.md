# Experiments

This guide tells you how an experiment works, how to define one, and how to change it safely
while it runs. The examples use `IExperimentManager`. The [AdminKit module](adminkit-module.md)
calls the same methods.

## The model

| Field | Meaning | Rules |
|---|---|---|
| `Key` | The ID that your code and your client use, for example `checkout-button-color` | `^[a-z0-9][a-z0-9._-]{0,63}$`, unique. It cannot change. |
| `Name`, `Description` | Text for operators | Name 1 to 200 characters, description 2000 or fewer |
| `Variants` | The options, in definition order | 2 to 20. Each `Variant(Key, WeightBasisPoints, Payload)`. |
| `Variant.WeightBasisPoints` | The share of the participants | 0 to 10000. The weights add up to exactly 10000. Weight 0 gets no subject. |
| `Variant.Payload` | Optional JSON that the client gets, for example `{"color":"green"}` | Valid JSON, 8192 UTF-8 bytes or fewer. ExperimentKit does not read it. |
| `TrafficBasisPoints` | The share of the targeted subjects that enter the experiment | 0 to 10000. 10000 is 100%. |
| `Targeting` | Rules that select the subjects | 50 rules or fewer. An empty list selects all subjects. |
| `ForcedVariants` | Subject ID to variant key, for QA | 1000 or fewer |
| `Salt` | A part of the hash input | `^[A-Za-z0-9]{8,32}$`. If you do not give one, the create operation makes 16 random hexadecimal characters. |
| `Epoch` | Starts at 1. A reshuffle adds 1. | Set by the library |
| `Version` | Starts at 1. Each change adds 1. | Set by the library |
| `Status` | `Draft`, `Running`, `Paused` or `Stopped` | Set by the lifecycle methods |

A basis point is 1/100 of a percent: 2500 is 25%.

`ExperimentDefinition` is the input of `CreateAsync` and `UpdateAsync`. It has the fields of the
table above, without the state fields (`Status`, `Epoch`, `Version` and the times). The library
checks all rules and gives all errors in one `ExperimentValidationException`. Each
`ExperimentValidationError` has the path of the field (for example `Variants[1].Key`) and a
message.

## How a subject gets a variant

A subject is a user or a device: `ExperimentSubject(Id)` with optional `Country`, `Platform`,
`AppVersion` and custom `Attributes`. The evaluation does these steps in this order. The first
step that gives a result stops it.

| Step | Result reason |
|---|---|
| 1. No experiment has the key, or it is `Stopped` | `NotFound` |
| 2. The subject ID has a forced variant | `Forced` |
| 3. The status is not `Running` | `NotRunning` |
| 4. The subject does not match the targeting | `NotTargeted` |
| 5. The allocation bucket of the subject is not less than `TrafficBasisPoints` | `NotInTraffic` |
| 6. Else, the variant bucket selects the variant | `Assigned` |

The two buckets come from a hash of the salt, the experiment key, a purpose (`allocation` or
`variant`) and the subject ID. They are independent: a traffic change does not move a subject to
another variant. The library stores no assignment. The same input always gives the same variant,
on all servers. See [Bucketing outside .NET](bucketing-outside-dotnet.md) for the formula.

The variant is the first variant, in definition order, for which the variant bucket is less than
the sum of its weight and the weights before it. For weights 5000 and 5000, buckets 0 to 4999 get
the first variant and buckets 5000 to 9999 get the second.

## Create and start an experiment

`IExperimentManager` is a scoped service. In a request handler, inject it. Outside a request,
make a scope.

```csharp
public sealed class ExperimentSetup(IExperimentManager manager)
{
    public async Task CreateCheckoutExperimentAsync(CancellationToken ct)
    {
        var experiment = await manager.CreateAsync(new ExperimentDefinition
        {
            Key = "checkout-button-color",
            Name = "Checkout button color",
            Description = "Does a green button increase checkouts?",
            TrafficBasisPoints = 2000,                      // 20% of the targeted users
            Variants =
            [
                new Variant("control", 5000, """{"color":"blue"}"""),
                new Variant("green", 5000, """{"color":"green"}"""),
            ],
            Targeting =
            [
                new TargetingRule(
                [
                    new TargetingCondition("platform", TargetingOperator.In, ["ios", "android"]),
                    new TargetingCondition("appVersion", TargetingOperator.VersionAtLeast, ["2.3.0"]),
                ]),
            ],
        }, ct);

        // The experiment is a Draft. Only forced variants apply now. Start it when you are ready.
        await manager.StartAsync(experiment.Key, experiment.Version, ct);
    }
}
```

## Status lifecycle

| From | Method | To |
|---|---|---|
| `Draft` | `StartAsync` | `Running` |
| `Running` | `PauseAsync` | `Paused` |
| `Paused` | `ResumeAsync` | `Running` |
| `Running` or `Paused` | `StopAsync` | `Stopped` (final) |
| `Draft` | `DeleteDraftAsync` | deleted |

| Status | Who gets a variant | What you can do |
|---|---|---|
| `Draft` | Forced subjects only (`NotRunning` for the others) | Update, start, reshuffle, delete, Apply now |
| `Running` | Targeted subjects in the traffic, and forced subjects | Update (see below), pause, stop, Apply now |
| `Paused` | Forced subjects only | Update, resume, stop, reshuffle, Apply now |
| `Stopped` | Nobody (`NotFound`). Forced variants do not apply. | Nothing. The status is final. |

A transition that the table does not permit throws `InvalidExperimentStateException`. Only a
draft can be deleted. The key of a deleted draft can be used again. The key of a stopped
experiment cannot.

## Targeting

`Targeting` is a list of rules. A subject matches when one or more rules match (OR). A rule
matches when all of its conditions match (AND). An empty list matches all subjects.

| Operator | Values | Matches when |
|---|---|---|
| `In` | 1 to 500 | the value is equal to one of the values (no case difference) |
| `NotIn` | 1 to 500 | the value is not equal to any of the values |
| `VersionAtLeast` | 1 | the version is greater than or equal to the value |
| `VersionBelow` | 1 | the version is less than the value |
| `NumberAtLeast` | 1 | the number is greater than or equal to the value |
| `NumberBelow` | 1 | the number is less than the value |
| `Exists` | 0 | the subject has the attribute |
| `NotExists` | 0 | the subject does not have the attribute |

Rules for the values:

- The built-in attributes are `country` (ISO 3166-1 alpha-2), `platform` and `appVersion`. Any
  other name reads `ExperimentSubject.Attributes`.
- A version has 1 to 4 numeric parts (`2`, `2.1`, `2.1.0`, `2.1.0.7`). Missing parts are 0. A
  suffix that starts with `-` or `+` is ignored, so `2.1.0-beta` is `2.1.0`. A range is two
  conditions in one rule: `VersionAtLeast 2.0` and `VersionBelow 3.0`.
- A number uses the invariant culture: `40`, `12.5`.
- A missing attribute, an empty value, or a value that cannot be parsed does not match. This is
  also true for `NotIn`. Only `NotExists` matches a missing attribute.
- The rules use only the attributes of the subject. They do not read a database.

### Which attributes can you trust

The client endpoints build the subject from the request. Some attributes come from the client, so
a client can change them to select its own variant.

| Attribute | Source | Can the client set it? |
|---|---|---|
| Subject ID of a signed-in user | The `sub` (or `NameIdentifier`) claim | No |
| `platform`, `appVersion` | The headers `X-Client-Platform`, `X-Client-Version` | Yes |
| `country` | Only the header in `TrustedCountryHeader`, or `EnrichSubject` | No, if your proxy writes the header and removes it from client requests |
| Custom attributes, for example `plan` | Only `EnrichSubject` | No |
| Subject ID of an anonymous client | Your own `ISubjectResolver` | It depends on your resolver ([Anonymous users](anonymous-users.md)) |

Use `platform` and `appVersion` only for targeting that a client may select, for example "the
app version that has the new screen". Use `country` and custom attributes for a rule that a client
must not bypass, for example `plan In premium`. The endpoints never read a custom attribute from
the query, the body or a header that you did not name.

To add a trusted attribute, set `EnrichSubject`:

```csharp
builder.Services.AddExperimentKit()
    .UsePostgreSql(connectionString)
    .AddEndpoints(options =>
    {
        options.TrustedCountryHeader = "X-Geo-Country";     // written by your proxy only
        options.EnrichSubject = async (http, subject, ct) =>
        {
            var plans = http.RequestServices.GetRequiredService<IPlanLookup>();
            subject.SetAttribute("plan", await plans.GetPlanAsync(subject.Id, ct));
        };
    });
```

`IPlanLookup` is a service of your app. `SetAttribute` with a `null` value removes the attribute.

## Forced variants

A forced variant gives one subject ID a fixed variant, for QA or for a demo. It ignores the
targeting and the traffic, and it applies in `Draft`, `Running` and `Paused`.

```csharp
await manager.SetForcedVariantAsync("checkout-button-color", "user-42", "green");
await manager.RemoveForcedVariantAsync("checkout-button-color", "user-42");
```

- The reason of a forced assignment is `Forced`, and its deduplication key is the same format as
  for `Assigned`. Remove the events with the reason `forced` from your analysis.
- An experiment has 1000 forced variants or fewer.
- To erase a subject from all experiments, call `RemoveSubjectAsync`
  ([Privacy and erasure](privacy.md)).
- A forced variant is a change of the experiment: the version increases, and other servers see it
  after the change check (see [Server evaluation](server-evaluation.md#cache-and-delay)).
- `UpdateAsync` replaces the forced variants with the ones in the definition. Build the
  definition with `ExperimentDefinition.From(current)`: it copies the forced variants, so an
  update keeps them. A definition that you build by hand without `ForcedVariants` removes them.
  To remove them on purpose, set `ForcedVariants` to an empty dictionary.

## Change a running experiment

After the first start, the experiment key, the variant keys and the variant order cannot change.
You can change the weights, the traffic, the targeting, the payloads, the name, the description
and the forced variants in `Running` and `Paused`.

### What a change does to the participants

| Change | Effect |
|---|---|
| Traffic increase | New subjects enter. Nobody moves to another variant. |
| Traffic decrease | Some subjects leave. Nobody moves to another variant. |
| Weight change | The subjects in the part of a bucket range that changes owner move to another variant. With three or more variants, a change of an early weight can move subjects of later variants too. |
| Targeting change | Subjects enter or leave. The effect depends on your users, so the estimate does not give a number. |
| Payload change | Nobody moves. The participants of the variant get the new payload. |
| Reshuffle | All subjects get new buckets. See below. |

Subjects that move between variants make the results harder to read. Before you save a weight or
traffic change, read the estimate:

```csharp
var current = await manager.GetAsync("checkout-button-color", ct)
    ?? throw new InvalidOperationException("The experiment does not exist.");

// From copies every field, the forced variants too, so the update keeps them.
var proposed = ExperimentDefinition.From(current) with
{
    TrafficBasisPoints = 5000,
    Variants = [current.Variants[0] with { WeightBasisPoints = 2000 }, current.Variants[1] with { WeightBasisPoints = 8000 }],
};

var estimate = manager.EstimateReassignment(current, proposed);
// MovedShare:    the part of the participants before and after the change that get another variant
// LeavingShare:  the part of the current participants that leave (a traffic decrease)
// EnteringShare: the part of the new participants that are new (a traffic increase)
// TargetingChanged: true when the rules changed (no share for it)
if (estimate.MovedShare <= 0.05m)
{
    await manager.UpdateAsync(proposed, current.Version, ct);
}
```

For two variants that go from 5000/5000 to 2000/8000, `MovedShare` is 0.3: the buckets 2000 to
4999 move from `control` to `green`. For a traffic change from 2000 to 5000, `EnteringShare` is
0.6.

### Reshuffle

`ReshuffleAsync` gives the experiment a new salt and adds 1 to `Epoch`. All subjects get new
buckets, and the deduplication keys change (they contain the epoch). Use it when you want a new
random split, for example after a bug made the old participants unusable.

- It works only in `Draft` and `Paused`. Pause the experiment, reshuffle, then resume.
- Start a new analysis period after a reshuffle: use the exposures with the new epoch only.
- A weight change is not a reshuffle. It keeps the salt and moves only the subjects in the
  changed part of the ranges.

## Stop and finish an experiment

`StopAsync` is final. After the stop, the clients get no assignment for the experiment
(`NotFound`) and show their default experience. The forced variants stop too.

To finish an experiment:

1. Read the results in your analytics tool.
2. Ship the winning experience in your code as the default.
3. Stop the experiment.
4. Remove the code that reads the experiment.

ExperimentKit has no "roll out the winner to all users" action in v1. If you need all users on
the winner before a release, set the traffic to 10000, the weight of the winner to 10000 and the
other weights to 0. That is a weight change, so it moves the other participants to the winner.
Subjects that do not match the targeting still get no variant.

Use `PauseAsync` instead of `StopAsync` when you want to stop the assignments for a short time.
A paused experiment keeps its salt, so the subjects get the same variants after the resume.

## Concurrency

Each method that changes one experiment takes an optional `expectedVersion`. Give the version
that you read. If another write changed the experiment, the method throws
`ExperimentConcurrencyException` and changes nothing. Read the experiment again and repeat. With
`null`, the method uses the version that it reads itself.

## Preview an assignment

`PreviewAsync` gives the assignment that a subject would get, with its two buckets. It reads the
store, not the cache, and sends no exposure. Use it to answer "why does this user see this
variant?".

```csharp
var preview = await manager.PreviewAsync("checkout-button-color", new ExperimentSubject("user-42") { Platform = "ios" }, ct);
Console.WriteLine($"{preview.Assignment.Reason} {preview.Assignment.VariantKey} allocation={preview.AllocationBucket} variant={preview.VariantBucket}");
```

`PreviewAllAsync(subject)` gives the previews of all experiments that are not stopped, also
the ones that the subject is not in. It is for operators only. Do not return it to a client.

## Errors

| Exception | When |
|---|---|
| `ExperimentValidationException` | The definition breaks a rule. `Errors` has all errors. |
| `DuplicateExperimentKeyException` | `CreateAsync` with a key that exists (also a stopped experiment) |
| `ExperimentNotFoundException` | No experiment has the key |
| `InvalidExperimentStateException` | The status does not permit the operation |
| `ExperimentConcurrencyException` | The version is not the expected version |

All of them derive from `ExperimentKitException`. The evaluation never throws them: it gives a
reason instead.
