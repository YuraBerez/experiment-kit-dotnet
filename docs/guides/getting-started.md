# Getting started

This guide tells you how to install ExperimentKit, choose a store, apply the database migrations
and set the options. For a short example, see the quick start in the [README](../../README.md).

## Requirements

- .NET 8 or .NET 10. The AdminKit module needs .NET 10.
- An ASP.NET Core host with authentication, if client apps call the endpoints.
- One of these databases for a production store: SQLite, PostgreSQL, or SQL Server 2019 and later
  (Azure SQL Database too).

## 1. Install the packages

Install the packages that you need. All ExperimentKit packages must have the same version.

```bash
# Client endpoints (also installs the core package ExperimentKit)
dotnet add package ExperimentKit.AspNetCore --version 0.1.0

# One store provider (each one also installs ExperimentKit.EntityFrameworkCore)
dotnet add package ExperimentKit.EntityFrameworkCore.PostgreSql --version 0.1.0
# or: dotnet add package ExperimentKit.EntityFrameworkCore.SqlServer --version 0.1.0
# or: dotnet add package ExperimentKit.EntityFrameworkCore.Sqlite --version 0.1.0

# Optional: the AdminKit module (net10.0)
dotnet add package ExperimentKit.AdminKit --version 0.1.0
```

A host that only evaluates experiments in server code, with no client endpoints, needs only
`ExperimentKit` and a store.

## 2. Register ExperimentKit

`AddExperimentKit` adds the evaluator, the manager and the snapshot cache. It returns a builder.
Choose a store on the builder, then add the other parts.

```csharp
using ExperimentKit;
using ExperimentKit.AspNetCore;

builder.Services.AddExperimentKit(options => options.ChangeCheckInterval = TimeSpan.FromSeconds(10))
    .UsePostgreSql(builder.Configuration.GetConnectionString("Experiments")!)
    .AddEndpoints();
```

If you do not choose a store, evaluations give the reason `Unavailable` (log event 7004), and the
resolution of `IExperimentManager` throws `InvalidOperationException` with the message "No
experiment store is registered".

## 3. Choose a store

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

## 4. Apply the migrations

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

## 5. Map the endpoints

```csharp
app.UseAuthentication();
app.UseAuthorization();

app.MapExperimentKit("/experiments");
```

`MapExperimentKit` needs `AddEndpoints()` on the builder. Without it, the call throws
`InvalidOperationException`. The endpoints require an authenticated user (the default
authorization policy). See [Client integration](client-integration.md) for the contract and
[Anonymous users](anonymous-users.md) for calls before sign-in.

## 6. Configuration reference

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
