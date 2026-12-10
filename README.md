# ExperimentKit

A/B experiments for ASP.NET Core.

> **Status: in development.** No package is released yet. The v1 design is in
> [docs/spec.md](docs/spec.md) and [docs/architecture.md](docs/architecture.md). The public API
> can change until 1.0.

## What it does

- Keeps experiments with weighted variants, traffic allocation and a status
  (`Draft`, `Running`, `Paused`, `Stopped`).
- Gives each subject (a user or a device) a variant with a deterministic hash. The same subject
  gets the same variant on each request, with no stored assignment.
- Targets subjects by country, platform, app version range and custom attributes.
- Lets QA force a variant for a subject ID.
- Gives each client all of its assignments with a deduplication key. The client sends the
  exposure to your analytics tool when it shows a variant, and the tool calculates the metrics.
  An optional server-side `IExposureSink` covers variants that the server shows.
- Gives client endpoints for ASP.NET Core, EF Core storage (PostgreSQL, SQL Server, SQLite) and
  an AdminKit module to manage experiments without a deploy.

ExperimentKit does not calculate statistics. See
[ADR-0006](docs/adr/0006-v1-scope.md) for the items that are not in v1.

## Packages (planned)

| Package | Purpose |
|---|---|
| `ExperimentKit` | Model, assignment, targeting, evaluator, management, in-memory store |
| `ExperimentKit.AspNetCore` | Client endpoints for assignments and exposures |
| `ExperimentKit.EntityFrameworkCore` | EF Core store |
| `ExperimentKit.EntityFrameworkCore.PostgreSql` | PostgreSQL provider and migrations |
| `ExperimentKit.EntityFrameworkCore.SqlServer` | SQL Server provider and migrations |
| `ExperimentKit.EntityFrameworkCore.Sqlite` | SQLite provider and migrations |
| `ExperimentKit.AdminKit` | AdminKit module to manage experiments |

The packages target `net8.0` and `net10.0`. `ExperimentKit.AdminKit` targets `net10.0`.

## Planned usage

```csharp
builder.Services.AddExperimentKit()
    .UsePostgreSql(builder.Configuration.GetConnectionString("Experiments")!);

// Clients call GET /experiments/assignments and send the exposure to the analytics tool.
app.MapExperimentKit("/experiments");

// Optional, for a variant that the server shows: register a sink, then evaluate in a handler.
var assignment = await evaluator.EvaluateAsync("checkout-button-color", subject, ct);
var color = assignment.VariantKey == "green" ? "green" : "blue";
```

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Report a security problem as described in
[SECURITY.md](SECURITY.md).

## License

[MIT](LICENSE)
