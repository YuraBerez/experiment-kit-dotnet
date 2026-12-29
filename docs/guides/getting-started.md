# Getting started

This guide takes about 10 minutes. You register ExperimentKit, define an experiment, read the
variant and log the exposure. It uses ExperimentKit 0.3.0 and SQLite. The sections after the first
five steps are the reference: stores, migrations, endpoints and options.

The code in this guide was built and run in a scratch host against the 0.3.0 source.

## Requirements

- .NET 8 or .NET 10. The AdminKit module needs .NET 10.
- An ASP.NET Core host. If client apps call the endpoints, the host needs authentication.
- For production, one of these databases: SQLite, PostgreSQL, or SQL Server 2019 and later
  (Azure SQL Database too).

## 1. Install the packages

All ExperimentKit packages must have the same version.

```bash
dotnet add package ExperimentKit.AspNetCore --version 0.3.0
dotnet add package ExperimentKit.EntityFrameworkCore.Sqlite --version 0.3.0
```

`ExperimentKit.AspNetCore` also installs the core package `ExperimentKit`. For PostgreSQL or SQL
Server, install `ExperimentKit.EntityFrameworkCore.PostgreSql` or
`ExperimentKit.EntityFrameworkCore.SqlServer` instead of the SQLite package. For the admin panel,
add `ExperimentKit.AdminKit` (see [AdminKit module](adminkit-module.md)). A host that only
evaluates experiments in server code, with no client endpoints, needs only `ExperimentKit` and a
store.

## 2. Register ExperimentKit

`AddExperimentKit` adds the evaluator, the manager and the snapshot cache. It returns a builder.
Choose a store on the builder, then add the other parts. `AddExposureSink` is optional: step 5
explains it.

```csharp
using ExperimentKit;
using ExperimentKit.AspNetCore;
using ExperimentKit.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Your authentication (for example JWT bearer) goes here.
builder.Services.AddAuthorization();

builder.Services.AddExperimentKit()
    .UseSqlite("Data Source=experiments.db")
    .AddExposureSink<LogExposureSink>()
    .AddEndpoints();

var app = builder.Build();

// Quick start only. In production, apply the migrations in a deploy step (see below).
await app.Services.MigrateExperimentKitAsync();

app.UseAuthentication();
app.UseAuthorization();
app.MapExperimentKit("/experiments");
```

`MapExperimentKit` maps `GET /experiments/assignments` and `GET /experiments/assignments/{key}`.
The endpoints need an authenticated user. They read the subject ID from the `sub` claim.

If you do not choose a store, evaluations give the reason `Unavailable` (log event 7004), and the
resolution of `IExperimentManager` throws `InvalidOperationException` with the message "No
experiment store is registered".

## 3. Define an experiment

Create the experiment one time and start it. An operator can do this in the
[AdminKit module](adminkit-module.md) instead.

```csharp
using (var scope = app.Services.CreateScope())
{
    var manager = scope.ServiceProvider.GetRequiredService<IExperimentManager>();
    if (await manager.GetAsync("checkout-button-color") is null)
    {
        await manager.CreateAsync(new ExperimentDefinition
        {
            Key = "checkout-button-color",
            Name = "Checkout button color",
            TrafficBasisPoints = 10000,             // 100% of the subjects
            Variants =
            [
                new Variant("control", 5000, """{"color":"blue"}"""),
                new Variant("green", 5000, """{"color":"green"}"""),
            ],
        });
        await manager.StartAsync("checkout-button-color");
    }
}
```

Weights and traffic are in basis points: 10000 is 100%. The weights must add up to 10000.
[Experiments](experiments.md) tells you how to set weights, targeting and forced variants.

## 4. Read the variant

You can read the variant in server code, or on the client. Both give the same variant for the
same subject.

In server code, call the evaluator. The subject ID is a stable ID of your user or device:

```csharp
app.MapGet("/checkout", async (IExperimentEvaluator evaluator) =>
{
    var subject = new ExperimentSubject("user-42");
    var assignment = await evaluator.EvaluateAsync("checkout-button-color", subject);
    return assignment.VariantKey == "green" ? "green button" : "blue button";
});
```

`VariantKey` is `null` when the subject is not in the experiment. Show the default experience
then. `assignment.Reason` tells you why ([Experiments](experiments.md#how-a-subject-gets-a-variant)).

On the client, call the endpoint with the token of the user:

```http
GET /experiments/assignments
Authorization: Bearer <token of user-42>
```

```json
{"assignments":[{"experiment":"checkout-button-color","variant":"green","payload":{"color":"green"},"reason":"assigned","deduplicationKey":"checkout-button-color:1:green:user-42"}]}
```

The variant of `user-42` depends on the random salt of your experiment. The response has an
`ETag` header. Send it back in `If-None-Match` on the next poll: if nothing changed, the response
is `304`. An experiment that is not in the list means "show the default experience". See
[Client integration](client-integration.md).

## 5. Log the exposure

An exposure tells your analytics tool "this subject saw this variant". There are two paths.

- **Client path (recommended).** The client sends one exposure event to your analytics tool when
  the user sees the variant. It uses the `deduplicationKey` of the assignment as the idempotency
  key. The list endpoint (`GET /experiments/assignments`) sends nothing. See [Client integration](client-integration.md#when-to-send-an-exposure).
- **Server path.** `EvaluateAsync` sends an exposure to the `IExposureSink` that you registered,
  when the subject is in the experiment. Use it when the server shows the variant. The sink in
  step 2 writes a log line:

```csharp
sealed class LogExposureSink(ILogger<LogExposureSink> logger) : IExposureSink
{
    public Task OnExposureAsync(ExposureEvent exposure, CancellationToken ct)
    {
        logger.LogInformation("Exposure {Key} {Variant} {Subject} {Dedup}",
            exposure.ExperimentKey, exposure.VariantKey, exposure.SubjectId, exposure.DeduplicationKey);
        return Task.CompletedTask;
    }
}
```

The sink must return quickly. A sink that sends over the network puts the event in a queue and
sends it in the background. The shape of the event and the deduplication key are in
[Assignment and exposure contract](assignment-contract.md). To read the variant with no exposure,
set `EvaluationOptions.TrackExposure = false`. See [Server evaluation](server-evaluation.md).

Next, read the reference sections below, or go to [Experiments](experiments.md).

## Choose a store

| Store | Method | Package | Use it for |
|---|---|---|---|
| In memory | `UseInMemoryStore(seed)` | `ExperimentKit` | Tests, demos, one process. The data is lost when the process stops. |
| SQLite | `UseSqlite(connectionString)` | `ExperimentKit.EntityFrameworkCore.Sqlite` | Tests, small hosts, one server |
| PostgreSQL | `UsePostgreSql(connectionString)` | `ExperimentKit.EntityFrameworkCore.PostgreSql` | Production |
| SQL Server | `UseSqlServer(connectionString)` | `ExperimentKit.EntityFrameworkCore.SqlServer` | Production (SQL Server 2019 and later, Azure SQL Database) |

The last call wins: each store method replaces the store that was registered before.

### In-memory store

```csharp
builder.Services.AddExperimentKit()
    .UseInMemoryStore(
    [
        new Experiment
        {
            Key = "checkout-button-color",
            Name = "Checkout button color",
            Status = ExperimentStatus.Running,
            Salt = "a1b2c3d4e5f60708",
            TrafficBasisPoints = 10000,
            Variants = [new Variant("control", 5000), new Variant("green", 5000)],
        },
    ]);
```

The store does not validate the seed. Use `IExperimentManager.CreateAsync` if you want the
validation.

### Database stores

The database stores keep the data in their own EF Core context, `ExperimentKitDbContext`. It is
not your `DbContext`:

- The tables have the prefix `experimentkit_` and use the default schema of the connection. They
  can be in the same database as the tables of your app.
- The migration history is in the table `experimentkit_migrations_history`, not in the history
  table of your app. Your migrations and the ExperimentKit migrations do not touch each other.
- Each provider package ships its migrations. You do not make a migration for ExperimentKit.

To put the experiment tables in your own `DbContext` is not supported in v1
([ADR-0005](../adr/0005-package-layout-and-storage.md)). A custom schema name is not supported
either.

The PostgreSQL and SQL Server providers retry a transient error (for example a deadlock) up to 5
times, with a delay of 2 seconds or less. You cannot change these values with the provider method.

### Advanced: your own provider options

`UseSqlite`, `UsePostgreSql` and `UseSqlServer` call `UseEntityFrameworkCore`. Call it yourself
only when you must set more provider options, for example a command timeout. Keep the
migrations assembly and the history table, or the migrations are not found:

```csharp
using ExperimentKit.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

builder.Services.AddExperimentKit()
    .UseEntityFrameworkCore(options => options.UseNpgsql(
        builder.Configuration.GetConnectionString("Experiments")!,
        npgsql => npgsql
            .MigrationsAssembly("ExperimentKit.EntityFrameworkCore.PostgreSql")
            .MigrationsHistoryTable(ExperimentKitDbContext.MigrationsHistoryTableName)
            .CommandTimeout(15)));
```

This call does not enable the retry on a transient error. Add `EnableRetryOnFailure` if you need
it.

## Apply the migrations

Apply the migrations before the new version of your app starts. Use one of these methods.

### Method A: a deploy step that calls `MigrateExperimentKitAsync`

`MigrateExperimentKitAsync` applies the migrations that are not applied yet. A second call
applies nothing. Run it from a command of your app in the deploy pipeline, not at each start of
each replica:

```csharp
using ExperimentKit.EntityFrameworkCore;

var app = builder.Build();

if (args.Contains("--migrate-experiments"))
{
    await app.Services.MigrateExperimentKitAsync();
    return;
}
```

```bash
dotnet MyApp.dll --migrate-experiments
```

For a test host or one server, you can call `await app.Services.MigrateExperimentKitAsync();`
at the start, as the quick start does.

### Method B: an SQL script

Your DBA can apply an SQL script. To make the script:

1. Add the package `Microsoft.EntityFrameworkCore.Design` to the startup project of your app,
   with `PrivateAssets="all"`.
2. Install the tool: `dotnet tool install dotnet-ef`.
3. Make the script:

   ```bash
   dotnet ef migrations script --context ExperimentKitDbContext --idempotent -o experimentkit.sql
   ```

   The tool starts your app to find the context, so your app must register the store. SQLite does
   not support `--idempotent`; remove the option for SQLite.

### Check for pending migrations

To see the migrations that are not applied, run
`dotnet ef migrations list --context ExperimentKitDbContext`, or check in code, for example in a
health check:

```csharp
using ExperimentKit.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

var factory = app.Services.GetRequiredService<IDbContextFactory<ExperimentKitDbContext>>();
await using var db = await factory.CreateDbContextAsync();
var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
if (pending.Count > 0)
{
    app.Logger.LogWarning("ExperimentKit has {Count} pending migrations.", pending.Count);
}
```

You do not run `dotnet ef migrations has-pending-model-changes` in your app. That command checks
that a model change has a migration. The ExperimentKit CI runs it for each provider before a
release.

## Map the endpoints

```csharp
app.UseAuthentication();
app.UseAuthorization();

app.MapExperimentKit("/experiments");
```

`MapExperimentKit` needs `AddEndpoints()` on the builder. Without it, the call throws
`InvalidOperationException`. The endpoints require an authenticated user (the default
authorization policy). See [Client integration](client-integration.md) for the contract and
[Anonymous users](anonymous-users.md) for calls before sign-in.

## Configuration reference

### Registration methods

| Method | Package | What it does |
|---|---|---|
| `AddExperimentKit(configure)` | `ExperimentKit` | Adds the evaluator, the manager, the snapshot cache and the options. You can call it again. |
| `UseInMemoryStore(seed)` | `ExperimentKit` | In-memory store |
| `UseSqlite(cs)`, `UsePostgreSql(cs)`, `UseSqlServer(cs)` | provider packages | Database store |
| `UseEntityFrameworkCore(configure)` | `ExperimentKit.EntityFrameworkCore` | Database store with your own provider options |
| `AddExposureSink<TSink>()` | `ExperimentKit` | Server path for exposures ([Server evaluation](server-evaluation.md)) |
| `AddExposureDeduplication()` | `ExperimentKit` | Drops a repeated exposure in the sink path. Off by default. |
| `AddAssignmentsChangedNotifier<TNotifier>()` | `ExperimentKit` | A hook after each management write |
| `AddEndpoints(configure)` | `ExperimentKit.AspNetCore` | Endpoint options and the default subject resolver |
| `AddSubjectResolver<TResolver>()` | `ExperimentKit.AspNetCore` | Replaces the subject resolver ([Anonymous users](anonymous-users.md)) |
| `MapExperimentKit(prefix)` | `ExperimentKit.AspNetCore` | Maps the endpoints under `prefix` and returns the route group |
| `AddExperimentKitAdmin(configure)` | `ExperimentKit.AdminKit` | The AdminKit module ([AdminKit module](adminkit-module.md)) |
| `MigrateExperimentKitAsync()` | `ExperimentKit.EntityFrameworkCore` | Applies the migrations |

### Options

| Option | Default | Meaning |
|---|---|---|
| `ExperimentKitOptions.ChangeCheckInterval` | 10 seconds | How old the in-memory snapshot can be before the next evaluation starts a background check for changes. Minimum 1 second; a lower value stops the start with `OptionsValidationException`. |
| `AddExposureDeduplication(window, capacity)` | 1 hour, 100000 keys | Drops an exposure when the same deduplication key went to the sink less than `window` ago in this process. |
| `ExperimentKitEndpointOptions.PlatformHeader` | `X-Client-Platform` | The header with the client-reported `platform` |
| `ExperimentKitEndpointOptions.AppVersionHeader` | `X-Client-Version` | The header with the client-reported `appVersion` |
| `ExperimentKitEndpointOptions.TrustedCountryHeader` | `null` (no header) | The header with `country`. Set it only for a header that your proxy writes and removes from client requests. |
| `ExperimentKitEndpointOptions.EnrichSubject` | `null` | A callback that adds trusted attributes to the subject |
| `ExperimentKitEndpointOptions.MapExposureEndpoint` | `false` | Maps `POST {prefix}/exposures` |
| `MapExperimentKit(prefix)` | `/experiments` | The path prefix of the endpoints |
| `ExperimentKitAdminOptions.UserType` | `null` (all user types) | The AdminKit user type that gets the "Experiments" tab |
| `ExperimentKitAdminOptions.ResolveSubjectAsync` | `null` (subject ID = AdminKit user ID, no attributes) | Builds the subject of an AdminKit user |
| `ExperimentKitAdminOptions.Attributes` | `country`, `platform`, `appVersion` | The targeting attributes that the rule editor and the preview page offer |

You can bind `ExperimentKitOptions` from the configuration, because `AddExperimentKit` uses the
options pattern:

```csharp
builder.Services.Configure<ExperimentKitOptions>(builder.Configuration.GetSection("ExperimentKit"));
```

```json
{
  "ExperimentKit": {
    "ChangeCheckInterval": "00:00:05"
  }
}
```

### Fixed values

These values are part of the contract. You cannot change them.

| Value | |
|---|---|
| Table names | `experimentkit_experiments`, `experimentkit_variants`, `experimentkit_changes`, `experimentkit_migrations_history` |
| Meter name | `ExperimentKit`, with the counters `experimentkit.evaluations` (tags `experiment`, `reason`) and `experimentkit.exposures` (tags `experiment`, `variant`) |
| Log event IDs | 7001 to 7006, 7010, 7011 ([architecture](../architecture.md#logging)) |
| Buckets | 10000, MurmurHash3 x86 32-bit ([Bucketing outside .NET](bucketing-outside-dotnet.md)) |

### Service lifetimes

| Service | Lifetime |
|---|---|
| `IExperimentEvaluator`, `IExperimentSnapshotRefresher` | Singleton |
| `IExperimentManager` | Scoped. Use a scope outside a request. |
| `IExperimentStore` | Singleton (in-memory and EF Core stores) |
| `IExposureSink` | Singleton |
| `IAssignmentsChangedNotifier`, `ISubjectResolver` | Scoped |

## Next steps

- [Experiments](experiments.md): define and change experiments.
- [Client integration](client-integration.md): read the assignments in your app.
- [Troubleshooting](troubleshooting.md): fix common problems.
