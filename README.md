# ExperimentKit

A/B experiments for ASP.NET Core.

ExperimentKit gives each user (or device) a variant of an experiment. The same user gets the same
variant on each request, on each server, with no stored assignment. Your client app reads its
variants from one endpoint and sends the exposure to your analytics tool. An operator manages the
experiments in code or in an [AdminKit](https://www.nuget.org/packages/AdminKit) module, without a
deploy.

> **Status: 1.0.0, stable.** The public API follows Semantic Versioning, with the rules of the
> [1.x compatibility policy](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/adr/0010-1x-compatibility-policy.md).
> Coming from 0.x? Read the
> [upgrade guide](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/guides/upgrade-to-1.0.md) and the
> [CHANGELOG](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/CHANGELOG.md).

## When to use it

Use ExperimentKit when:

- your backend is ASP.NET Core (.NET 8 or .NET 10);
- you want to keep the experiments in your own database (SQLite, PostgreSQL or SQL Server);
- your analytics tool (for example Amplitude, Mixpanel or a data warehouse) calculates the
  results.

ExperimentKit does not calculate statistics, and it is not a feature flag service. It has no
holdouts, no mutual exclusion layers and no scheduled start. See
[ADR-0006](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/adr/0006-v1-scope.md)
for the full list of the items that are not in v1.

## What it does

- Keeps experiments with weighted variants, traffic allocation, targeting rules and a status
  (`Draft`, `Running`, `Paused`, `Stopped`).
- Gives each subject a variant with a deterministic hash (MurmurHash3). You can calculate the same
  bucket in SQL, Python, JavaScript or Java.
- Targets subjects by country, platform, app version range and custom attributes. The client can
  set only the attributes that you let it set.
- Lets QA force a variant for one subject ID.
- Gives the client all of its assignments with an `ETag`, so a poll that finds no change costs a
  `304`.
- Gives a deduplication key for each exposure. The client (or an optional server sink) sends the
  exposure to your analytics tool.

## Packages

| Package | Install it when |
|---|---|
| `ExperimentKit` | Always. Model, assignment, targeting, evaluator, management, in-memory store. |
| `ExperimentKit.AspNetCore` | Client apps read their assignments over HTTP. Adds `GET /experiments/assignments`. |
| `ExperimentKit.EntityFrameworkCore.Sqlite` | You keep the experiments in SQLite: tests, small hosts, one server. |
| `ExperimentKit.EntityFrameworkCore.PostgreSql` | You keep the experiments in PostgreSQL. |
| `ExperimentKit.EntityFrameworkCore.SqlServer` | You keep the experiments in SQL Server 2019 or later, or Azure SQL Database. |
| `ExperimentKit.EntityFrameworkCore` | Comes with a provider package. You do not install it yourself. |
| `ExperimentKit.AdminKit` | Operators manage experiments in an AdminKit admin panel (`net10.0`, AdminKit 1.2 or later, 1.x and 2.x). |

The packages target `net8.0` and `net10.0`. `ExperimentKit.AdminKit` targets `net10.0` only.
Install all ExperimentKit packages at the same version: the add-on packages require the exact
version of the core package.

## Quick start (5 minutes)

This example uses SQLite and the client endpoints. Your app must already have authentication:
the endpoints read the subject ID from the `sub` claim of the signed-in user.

### 1. Install

```bash
dotnet add package ExperimentKit.AspNetCore --version 1.0.0
dotnet add package ExperimentKit.EntityFrameworkCore.Sqlite --version 1.0.0
```

### 2. Register ExperimentKit, a store and the endpoints

```csharp
using ExperimentKit;
using ExperimentKit.AspNetCore;
using ExperimentKit.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Your authentication, for example JWT bearer, goes here.
builder.Services.AddAuthorization();

builder.Services.AddExperimentKit()
    .UseSqlite("Data Source=experiments.db")
    .AddEndpoints();

var app = builder.Build();

// Quick start only. In production, apply the migrations in a deploy step (see the guide).
await app.Services.MigrateExperimentKitAsync();

app.UseAuthentication();
app.UseAuthorization();

app.MapExperimentKit("/experiments");

app.Run();
```

`MapExperimentKit` maps `GET /experiments/assignments` and `GET /experiments/assignments/{key}`.
The endpoints require an authenticated user.

### 3. Create the first experiment

Add this code after `var app = builder.Build();` and before `app.Run();`. It creates the
experiment one time and starts it. You can also use the AdminKit module.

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
            TrafficBasisPoints = 10000,             // 100% of the users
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

### 4. Read the assignment on the client

```http
GET /experiments/assignments
Authorization: Bearer <token of user-42>
```

The response is similar to this one. The variant of `user-42` depends on the random salt of your
experiment.

```json
{"assignments":[{"experiment":"checkout-button-color","variant":"green","payload":{"color":"green"},"reason":"assigned","deduplicationKey":"checkout-button-color:1:green:user-42"}]}
```

The response has an `ETag` header. Send it back in `If-None-Match` on the next poll: if nothing
changed, the response is `304`.

When the user sees the green button, the client sends one exposure event to your analytics tool,
with the `deduplicationKey` as the idempotency key. An experiment that is not in the list means
"show the default experience".

### 5. Declare the targeting attributes in the AdminKit editor (optional)

With the AdminKit module, an operator picks the attribute and the values of a targeting rule from
drop-down lists, so a typo cannot make a rule that never matches. Declare the attributes that your
app sets in `ExperimentSubject.Attributes`:

```csharp
builder.Services.AddAdminKit(options => options.UsePostgreSql(adminConnectionString))
    .AddExperimentKitAdmin(options =>
    {
        options.Attributes.Add(new TargetingAttributeDefinition("plan")
        {
            Label = "Plan",
            Values = { new TargetingAttributeValue("free", "Free"), new TargetingAttributeValue("pro", "Pro") },
        });
        options.Attributes.Add(new TargetingAttributeDefinition("seats", TargetingAttributeKind.Number));
    });
```

`country`, `platform` and `appVersion` are in the catalog by default. A rule can still name an
attribute that is not in the catalog ("Custom...").

## Guides

| Guide | Read it to |
|---|---|
| [Getting started](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/guides/getting-started.md) | Register, define an experiment, read the variant, log the exposure (10 minutes); stores, migrations, options |
| [Assignment and exposure contract](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/guides/assignment-contract.md) | Know what is stable: the hash, the assignment JSON, the exposure event |
| [Experiments](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/guides/experiments.md) | Define variants, weights, targeting, forced variants; change a running experiment |
| [Client integration](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/guides/client-integration.md) | Call the endpoints, cache, send exposures to an analytics tool |
| [Server evaluation](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/guides/server-evaluation.md) | Evaluate in server code, use a server sink, push changes to other servers |
| [Anonymous users](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/guides/anonymous-users.md) | Run experiments before sign-in, safely |
| [AdminKit module](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/guides/adminkit-module.md) | Manage experiments in the admin panel |
| [Bucketing outside .NET](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/guides/bucketing-outside-dotnet.md) | Calculate a bucket in SQL, Python, JavaScript or Java |
| [Upgrade to 1.0](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/guides/upgrade-to-1.0.md) | Move from 0.x to 1.0: the breaking change and a checklist |
| [Troubleshooting](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/guides/troubleshooting.md) | Fix common problems |

The design is in [docs/spec.md](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/spec.md),
[docs/architecture.md](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/architecture.md),
the [ADRs](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/adr/README.md) and the
[1.x compatibility policy](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/docs/adr/0010-1x-compatibility-policy.md).

## Contributing

See [CONTRIBUTING.md](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/CONTRIBUTING.md).
Report a security problem as described in
[SECURITY.md](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/SECURITY.md).

## License

[MIT](https://github.com/YuraBerez/experiment-kit-dotnet/blob/main/LICENSE)
