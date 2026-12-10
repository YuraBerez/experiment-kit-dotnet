# Server evaluation

This guide tells you how to evaluate an experiment in server code, how to send exposures from the
server, how fast a change reaches each server, and how to push a change to other servers and to
devices.

## Evaluate in server code

Use `IExperimentEvaluator` (a singleton) when the server decides what the user gets, for example
the content of an email, a price display that the server renders, or a server-side
recommendation.

```csharp
app.MapGet("/checkout", async (HttpContext http, ISubjectResolver subjects, IExperimentEvaluator experiments, CancellationToken ct) =>
{
    var color = "blue";                                   // the default experience
    var subject = await subjects.ResolveAsync(http, ct);  // the same subject as the client endpoints
    if (subject is not null)
    {
        var assignment = await experiments.EvaluateAsync("checkout-button-color", subject, ct: ct);
        if (assignment.VariantKey == "green")
        {
            color = "green";
        }
    }

    return Results.Ok(new { buttonColor = color });
}).RequireAuthorization();
```

`ISubjectResolver` comes from `AddEndpoints()`. It builds the subject from the claims, the
headers and `EnrichSubject`, so the server code and the client endpoints get the same variant.
Outside a request (a background job, a message handler), make the subject yourself:

```csharp
var subject = new ExperimentSubject("user-42")
{
    Country = "DE",
    Platform = "web",
    Attributes = new Dictionary<string, string> { ["plan"] = "premium" },
};
var assignment = await experiments.EvaluateAsync("welcome-email-subject", subject, ct: ct);
```

The rules of the evaluation:

- It reads an in-memory snapshot. Only the first evaluation in a process waits for the store.
- It never throws for a problem with the data or the store. It gives a reason. When the store
  is not available and the process has no snapshot, the reason is `Unavailable`. Show the default
  experience for each result without a variant.
- It throws `ArgumentException` only for a null argument, an empty key, or a subject ID that is
  empty or longer than 256 characters.
- The subject ID is used byte for byte: `User-42` and `user-42` are two subjects.

`EvaluateAllAsync(subject)` gives the assignments of all experiments in which the subject has a
variant, ordered by key. It sends no exposure.

## Exposures from the server

The primary path is the client: the client sends the exposure to the analytics tool
([Client integration](client-integration.md)). Use the server path when the server shows the
variant, or when you want a copy of the events on the server.

### Register a sink

The library calls your `IExposureSink` for each exposure. Without a registered sink, no exposure
leaves the server.

The sink is a singleton, and it is called in the request. It must return quickly: put the event
in a queue and send it in the background. The library logs an exception from the sink (Warning,
event 7001) and does not retry.

```csharp
using System.Threading.Channels;
using ExperimentKit;

/// <summary>A bounded in-memory queue of exposures.</summary>
public sealed class ExposureQueue
{
    private readonly Channel<ExposureEvent> channel = Channel.CreateBounded<ExposureEvent>(
        new BoundedChannelOptions(10_000) { FullMode = BoundedChannelFullMode.DropWrite });

    public bool TryAdd(ExposureEvent exposure) => channel.Writer.TryWrite(exposure);

    public IAsyncEnumerable<ExposureEvent> ReadAllAsync(CancellationToken ct) => channel.Reader.ReadAllAsync(ct);
}

/// <summary>The sink: it only puts the event in the queue.</summary>
public sealed class QueuedExposureSink(ExposureQueue queue) : IExposureSink
{
    public Task OnExposureAsync(ExposureEvent exposure, CancellationToken ct)
    {
        queue.TryAdd(exposure);
        return Task.CompletedTask;
    }
}

/// <summary>Sends the queued exposures to the analytics tool.</summary>
public sealed class ExposureSender(ExposureQueue queue, IAnalyticsClient analytics) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var exposure in queue.ReadAllAsync(stoppingToken))
        {
            await analytics.TrackAsync(
                userId: exposure.SubjectId,
                eventType: "Experiment Exposure",
                properties: new Dictionary<string, object>
                {
                    ["experiment"] = exposure.ExperimentKey,
                    ["variant"] = exposure.VariantKey,
                    ["reason"] = exposure.Reason == AssignmentReason.Forced ? "forced" : "assigned",
                    ["deduplication_key"] = exposure.DeduplicationKey,
                },
                insertId: exposure.DeduplicationKey,
                time: exposure.OccurredAt,
                stoppingToken);
        }
    }
}
```

`IAnalyticsClient` is the client of your analytics tool. Register the parts:

```csharp
builder.Services.AddSingleton<ExposureQueue>();
builder.Services.AddHostedService<ExposureSender>();

builder.Services.AddExperimentKit()
    .UsePostgreSql(connectionString)
    .AddExposureSink<QueuedExposureSink>()
    .AddExposureDeduplication();          // optional
```

`ExposureEvent` has `ExperimentKey`, `Epoch`, `VariantKey`, `SubjectId`, `Reason` (`Assigned`
or `Forced`), `OccurredAt` (UTC) and `DeduplicationKey`.

`AddExposureDeduplication()` drops an exposure when the same deduplication key went to the sink
less than 1 hour ago in this process. It keeps 100000 keys or fewer. Use
`AddExposureDeduplication(window, capacity)` for other values. It is a cost control, not a
guarantee: another server or a restart sends the exposure again. Give the deduplication key to
the analytics tool as the idempotency key.

### What sends an exposure to the sink

| Call | Exposure |
|---|---|
| `EvaluateAsync(key, subject)` | Yes, when the subject is in the experiment |
| `EvaluateAsync(key, subject, new EvaluationOptions { TrackExposure = false })` | No |
| `TrackExposureAsync(assignment, subject)` | Yes, when the assignment has a variant |
| `EvaluateAllAsync(subject)` | No |
| `GET {prefix}/assignments` | No |
| `GET {prefix}/assignments/{key}` | Yes, unless the query has `track=false` |
| `POST {prefix}/exposures` | Yes, if the variant is the assigned variant |

When the server decides the variant before the user sees it, send the exposure later:

```csharp
var assignment = await experiments.EvaluateAsync(
    "onboarding-flow", subject, new EvaluationOptions { TrackExposure = false }, ct);

// Later, when the user opens the screen:
await experiments.TrackExposureAsync(assignment, subject, ct);
```

If your client sends exposures to the analytics tool and you also register a sink, do not count
the same exposure two times. The client endpoint `GET {prefix}/assignments` sends nothing to the
sink. `GET {prefix}/assignments/{key}` does, unless the client adds `?track=false`.

### The exposure endpoint

Set `MapExposureEndpoint = true` when the client cannot send to the analytics tool and must send
the exposure through your API:

```csharp
builder.Services.AddExperimentKit()
    .UsePostgreSql(connectionString)
    .AddExposureSink<QueuedExposureSink>()
    .AddEndpoints(options => options.MapExposureEndpoint = true);
```

```http
POST /experiments/exposures
Content-Type: application/json

{"experiment":"checkout-button-color","variant":"green"}
```

The server evaluates the experiment again. It sends the exposure only when the variant is the
variant of the subject.

| Status | When |
|---|---|
| `204` | The exposure went to the sink |
| `409` | The subject has another variant, or none (problem details) |
| `400` | The body is not JSON, or `experiment` or `variant` is not there; or no subject |

## Cache and delay

Each process keeps one in-memory snapshot of all experiments that are not stopped.

- The first evaluation in a process loads the snapshot and waits for it.
- When the snapshot is older than `ChangeCheckInterval` (default 10 seconds), the next evaluation
  starts one background check and uses the current snapshot. The check reads a change token
  from the store. If the token changed, it loads a new snapshot.
- If the check or the load fails, the old snapshot stays and a Warning is logged (event 7002 or
  7003). The next check is after the interval. If the first load fails, the evaluations give
  `Unavailable` (Error, event 7004) until a load succeeds.

### How fast a change is visible

| Where | Delay after a management write |
|---|---|
| The process that made the write | 0. The write refreshes the snapshot of its own process before it returns. |
| Another process | At most `ChangeCheckInterval` + `g1` + `L` + `g2` |
| A process with no evaluations | No bound. Nothing starts a check. |

`L` is the time of one token read and one load. `g1` is the time from the end of the interval to
the next evaluation, and `g2` is the time from the end of the load to the next evaluation. With
steady traffic, `g1` and `g2` are small, so the delay is about 10 seconds with the default
interval, and about 1 second with the minimum interval of 1 second. The evaluation that starts
the check still uses the old snapshot.

A lower interval means more reads of the change token. The token read is one small query.

## Refresh other servers at once

`IExperimentSnapshotRefresher.RefreshAsync()` (a singleton) checks the change token now and loads
a new snapshot when the token changed. It ignores the interval. It returns `true` when the
snapshot is current, and `false` when the check or the load failed (the old snapshot stays).

The library has no message bus. If you have one, connect it in two parts:

1. An `IAssignmentsChangedNotifier` in the process that writes (your admin host). The manager
   calls it after each successful write.
2. A handler of the bus message on each server. It calls `RefreshAsync`.

```csharp
/// <summary>Publishes each experiment change to all servers.</summary>
public sealed class BroadcastNotifier(IClusterBus bus) : IAssignmentsChangedNotifier
{
    public Task OnAssignmentsChangedAsync(AssignmentsChangedEvent change, CancellationToken ct) =>
        bus.PublishAsync("experiments-changed", change.ExperimentKey, ct);
}

/// <summary>Runs on each server when the message arrives.</summary>
public sealed class ExperimentsChangedHandler(IExperimentSnapshotRefresher refresher, ILogger<ExperimentsChangedHandler> logger)
{
    public async Task HandleAsync(CancellationToken ct)
    {
        if (!await refresher.RefreshAsync(ct))
        {
            logger.LogWarning("The experiment snapshot was not refreshed. The next interval check tries again.");
        }
    }
}
```

```csharp
builder.Services.AddExperimentKit()
    .UsePostgreSql(connectionString)
    .AddAssignmentsChangedNotifier<BroadcastNotifier>();
```

`IClusterBus` is the bus of your app (for example Redis pub/sub or a service bus).

Rules of the notifier:

- It is a scoped service. The manager calls it once for each successful write, in the process
  of the writer only, after the snapshot of that process is refreshed.
- `AssignmentsChangedEvent` has `ExperimentKey`, `Version`, `Kind` (`Created`, `Updated`,
  `StatusChanged`, `ForcedVariantChanged`, `Reshuffled`, `Deleted`, `AppliedNow`) and
  `SubjectId` (set only for `ForcedVariantChanged`).
- A failed write does not call it. An exception from it is logged (Warning, event 7006), and the
  write stays successful.
- The manager waits for it, so keep it fast.
- Only one notifier is registered. A second `AddAssignmentsChangedNotifier` call replaces the
  first one. Do the broadcast and the push in one class.

### Apply now

`IExperimentManager.ApplyNowAsync(key)` adds 1 to the version and changes nothing else. Then it
calls the notifier with the kind `AppliedNow`. Use it when an operator wants to send the
broadcast (or the push) without a change of the content, for example after a failed broadcast.

Apply now does not make other processes faster by itself: each write changes the token, and the
other processes load it at their next check. Without a notifier, Apply now only refreshes the
writer process, as each write does. So the AdminKit module shows the action only when a notifier
is registered.

## Push a change to devices

The library sends no push. The client sees a change at its next refresh
([Client integration](client-integration.md#the-etag-and-the-cache-on-the-client)). To make a
device refresh sooner, send a silent push from the notifier:

```csharp
/// <summary>Tells the servers and the devices that the assignments changed.</summary>
public sealed class ExperimentsChangedNotifier(IClusterBus bus, IPushSender push) : IAssignmentsChangedNotifier
{
    public async Task OnAssignmentsChangedAsync(AssignmentsChangedEvent change, CancellationToken ct)
    {
        await bus.PublishAsync("experiments-changed", change.ExperimentKey, ct);

        switch (change.Kind)
        {
            case AssignmentsChangeKind.ForcedVariantChanged when change.SubjectId is { } userId:
                await push.SendSilentAsync(userId, "experiments-changed", ct);   // one user (QA)
                break;
            case AssignmentsChangeKind.AppliedNow:
                await push.SendSilentToTopicAsync("experiments-changed", ct);   // all devices
                break;
        }
    }
}
```

`IPushSender` is the push service of your app. When the device gets the push, it calls
`GET /experiments/assignments` with `If-None-Match`, as in a normal refresh.

The device can call any of your API servers. Only the writer process has the new snapshot at
once. So, with more than one API server, send the push after your broadcast refreshed the
servers, or wait `ChangeCheckInterval` and a few seconds before the push. Else the device can
get a `304` from a server that still has the old snapshot.

A push to all devices for each change costs much. The example sends it only for Apply now, so an
operator decides when it goes out.

## Metrics and logs

The meter `ExperimentKit` has two counters:

| Counter | Tags | Counts |
|---|---|---|
| `experimentkit.evaluations` | `experiment`, `reason` | Each evaluation. An unknown key has `experiment=unknown`. |
| `experimentkit.exposures` | `experiment`, `variant` | Each exposure that goes to the sink |

Add the meter name `ExperimentKit` to your OpenTelemetry metrics, or watch it with
`dotnet-counters monitor --counters ExperimentKit`. The log event IDs are in
[architecture.md](../architecture.md#logging). Logs never contain a payload. A subject ID is
logged only at the Debug level.
