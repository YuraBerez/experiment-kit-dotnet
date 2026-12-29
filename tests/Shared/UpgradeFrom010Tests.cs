using ExperimentKit.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.EntityFrameworkCore.Tests;

/// <summary>
/// S-EF-6: a database that has the schema and the data of ExperimentKit 0.1.0 upgrades to the current
/// migrations. The schema is the script of the tag <c>v0.1.0</c> (<c>Upgrade/v0.1.0-{provider}.sql</c>).
/// The data is written with SQL, as 0.1.0 wrote it. A provider test project derives one class.
/// </summary>
public abstract class UpgradeFrom010Tests
{
    private const string FirstMigration = "InitialCreate";
    private static readonly CancellationToken ct = CancellationToken.None;

    /// <summary>The file name part of the schema script: <c>Sqlite</c>, <c>PostgreSql</c> or <c>SqlServer</c>.</summary>
    protected abstract string Provider { get; }

    /// <summary>Creates an own empty database (no tables). <paramref name="configure"/> adds services after the registration of the kit.</summary>
    internal abstract Task<ProviderDatabase> CreateEmptyDatabaseAsync(Action<IServiceCollection> configure);

    [Fact]
    public async Task The_current_migrations_run_clean_on_a_0_1_0_database_and_a_second_run_changes_nothing()
    {
        using var database = await CreateSeededAsync(_ => { });
        var before = await database.HistoryAsync();

        await database.Services.MigrateExperimentKitAsync(ct);
        await database.Services.MigrateExperimentKitAsync(ct);

        Assert.Single(before);
        Assert.EndsWith(FirstMigration, before[0], StringComparison.Ordinal);
        Assert.Equal(before, await database.HistoryAsync());
        Assert.Contains("experimentkit_experiments", await database.TablesAsync());
        Assert.DoesNotContain("__EFMigrationsHistory", await database.TablesAsync());
    }

    [Fact]
    public async Task The_data_of_0_1_0_survives_the_upgrade()
    {
        using var database = await CreateSeededAsync(_ => { });
        await database.Services.MigrateExperimentKitAsync(ct);

        Assert.Equal(4, await database.ScalarAsync("SELECT COUNT(*) FROM experimentkit_experiments"));
        Assert.Equal(8, await database.ScalarAsync("SELECT COUNT(*) FROM experimentkit_variants"));
        Assert.Equal(4, await database.ScalarAsync("SELECT counter FROM experimentkit_changes"));

        var running = (await database.Store.GetAsync("checkout-button-color", ct))!;
        Assert.Equal("Checkout button color", running.Name);
        Assert.Equal("Tests the color of the checkout button.", running.Description);
        Assert.Equal(ExperimentStatus.Running, running.Status);
        Assert.Equal("a1b2c3d4e5f60708", running.Salt);
        Assert.Equal(2, running.Epoch);
        Assert.Equal(7500, running.TrafficBasisPoints);
        Assert.Equal(4, running.Version);
        Assert.Equal(["control", "green", "red"], running.Variants.Select(v => v.Key));
        Assert.Equal([5000, 3000, 2000], running.Variants.Select(v => v.WeightBasisPoints));
        Assert.Equal("""{"color":"green"}""", running.Variants[1].Payload);
        Assert.Null(running.Variants[2].Payload);
        Assert.Equal("green", running.ForcedVariants["qa-user-1"]);
        var condition = Assert.Single(Assert.Single(running.Targeting).Conditions);
        Assert.Equal("country", condition.Attribute);
        Assert.Equal(TargetingOperator.In, condition.Operator);
        Assert.Equal(["UA", "PL"], condition.Values);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero), running.CreatedAt);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 11, 0, 0, TimeSpan.Zero), running.StartedAt);
        Assert.Null(running.StoppedAt);

        var onboarding = (await database.Store.GetAsync("onboarding-flow", ct))!;
        Assert.Equal(ExperimentStatus.Running, onboarding.Status);
        Assert.Equal(3, onboarding.Epoch);
        Assert.Equal(10000, onboarding.TrafficBasisPoints);
        Assert.Empty(onboarding.Targeting);

        var stopped = (await database.Store.GetAsync("legacy-promo", ct))!;
        Assert.Equal(ExperimentStatus.Stopped, stopped.Status);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero), stopped.StoppedAt);

        var draft = (await database.Store.GetAsync("draft-banner", ct))!;
        Assert.Equal(ExperimentStatus.Draft, draft.Status);
        Assert.Null(draft.Description);
        Assert.Null(draft.StartedAt);
        Assert.Empty(draft.ForcedVariants);

        Assert.Equal(4, (await database.Store.ListAsync(null, ct)).Count);
        Assert.Equal(2, (await database.Store.ListAsync(ExperimentStatus.Running, ct)).Count);
    }

    [Fact]
    public async Task Assignments_resolve_to_the_same_variants_after_the_upgrade_and_the_exposures_are_sent()
    {
        var sink = new RecordingSink();
        using var database = await CreateSeededAsync(services => services.AddSingleton<IExposureSink>(sink));
        await database.Services.MigrateExperimentKitAsync(ct);
        var evaluator = database.Services.GetRequiredService<IExperimentEvaluator>();

        var actual = new List<string>();
        foreach (var (id, country) in Subjects())
        {
            var subject = new ExperimentSubject(id) { Country = country, AppVersion = "2.3.0" };
            actual.Add($"{id}={Short(await evaluator.EvaluateAsync("checkout-button-color", subject, ct: ct))}," +
                $"{Short(await evaluator.EvaluateAsync("onboarding-flow", subject, ct: ct))}");
        }

        Assert.Equal(ExpectedAssignments, actual);

        var forced = await evaluator.EvaluateAsync("checkout-button-color", new ExperimentSubject("qa-user-1") { Country = "DE", AppVersion = "1.0.0" }, ct: ct);
        Assert.Equal("green", forced.VariantKey);
        Assert.Equal(AssignmentReason.Forced, forced.Reason);

        var assigned = sink.Events.Where(e => e.Reason == AssignmentReason.Assigned).ToList();
        Assert.NotEmpty(assigned);
        Assert.All(assigned, e => Assert.Equal($"{e.ExperimentKey}:{e.Epoch}:{e.VariantKey}:{e.SubjectId}", e.DeduplicationKey));
        Assert.Contains(sink.Events, e => e is { ExperimentKey: "onboarding-flow", Epoch: 3 });
        Assert.Contains(sink.Events, e => e is { ExperimentKey: "checkout-button-color", Reason: AssignmentReason.Forced, SubjectId: "qa-user-1" });
        var inExperiment = actual.Sum(line => line[(line.IndexOf('=', StringComparison.Ordinal) + 1)..].Split(',').Count(v => v != "none"));
        Assert.Equal(inExperiment + 1, sink.Events.Count);
    }

    [Fact]
    public async Task A_write_after_the_upgrade_works_on_the_old_rows()
    {
        using var database = await CreateSeededAsync(_ => { });
        await database.Services.MigrateExperimentKitAsync(ct);
        var draft = (await database.Store.GetAsync("draft-banner", ct))!;

        await database.Store.UpdateAsync(draft with { Name = "Banner v2", Version = draft.Version + 1 }, draft.Version, ct);
        await database.Store.InsertAsync(StoreSamples.Create("new-experiment"), ct);

        Assert.Equal("Banner v2", (await database.Store.GetAsync("draft-banner", ct))!.Name);
        Assert.Equal(5, (await database.Store.ListAsync(null, ct)).Count);
        Assert.Equal(6, await database.ScalarAsync("SELECT counter FROM experimentkit_changes"));
    }

    private static string Short(ExperimentAssignment assignment) => assignment.VariantKey ?? "none";

    private static IEnumerable<(string Id, string Country)> Subjects()
    {
        string[] countries = ["UA", "PL", "DE", "UA"];
        for (var i = 1; i <= 30; i++)
        {
            yield return ($"user-{i}", countries[i % countries.Length]);
        }
    }

    private async Task<ProviderDatabase> CreateSeededAsync(Action<IServiceCollection> configure)
    {
        var database = await CreateEmptyDatabaseAsync(configure);
        try
        {
            await database.ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Upgrade", $"v0.1.0-{Provider}.sql"), ct));
            await database.ExecuteAsync(SeedSql(database));
            return database;
        }
        catch
        {
            database.Dispose();
            throw;
        }
    }

    /// <summary>The rows that a 0.1.0 host has after four writes: two running experiments, one stopped, one draft, and the change counter.</summary>
    private static string SeedSql(ProviderDatabase db)
    {
        var created = db.TimeLiteral("2026-12-10 10:00:00");
        var started = db.TimeLiteral("2026-12-10 11:00:00");
        var updated = db.TimeLiteral("2026-12-11 09:30:00");
        var stoppedAt = db.TimeLiteral("2026-12-12 10:00:00");
        const string columns = "\"key\", name, description, status, salt, epoch, traffic_bp, targeting, forced_variants, version, write_id, created_at, updated_at, started_at, stopped_at";
        const string rule = """'[{"conditions":[{"attribute":"country","operator":0,"values":["UA","PL"]}]}]'""";
        return $$"""
            INSERT INTO experimentkit_experiments ({{columns}}) VALUES
              ('checkout-button-color', 'Checkout button color', 'Tests the color of the checkout button.', 1, 'a1b2c3d4e5f60708', 2, 7500,
               {{rule}}, '{"qa-user-1":"green"}', 4, '3f2504e0-4f89-41d3-9a0c-0305e82c3301', {{created}}, {{updated}}, {{started}}, NULL);
            INSERT INTO experimentkit_experiments ({{columns}}) VALUES
              ('onboarding-flow', 'Onboarding flow', 'Short or long onboarding.', 1, '0f1e2d3c4b5a6978', 3, 10000,
               '[]', '{}', 2, '3f2504e0-4f89-41d3-9a0c-0305e82c3302', {{created}}, {{updated}}, {{started}}, NULL);
            INSERT INTO experimentkit_experiments ({{columns}}) VALUES
              ('legacy-promo', 'Legacy promo', 'Ended in the first week.', 3, '1122334455667788', 1, 5000,
               '[]', '{}', 3, '3f2504e0-4f89-41d3-9a0c-0305e82c3304', {{created}}, {{stoppedAt}}, {{started}}, {{stoppedAt}});
            INSERT INTO experimentkit_experiments ({{columns}}) VALUES
              ('draft-banner', 'Draft banner', NULL, 0, 'ffeeddccbbaa9988', 1, 0,
               '[]', '{}', 1, '3f2504e0-4f89-41d3-9a0c-0305e82c3303', {{created}}, {{created}}, NULL, NULL);

            INSERT INTO experimentkit_variants (experiment_id, position, "key", weight_bp, payload) VALUES
              ((SELECT id FROM experimentkit_experiments WHERE "key" = 'checkout-button-color'), 0, 'control', 5000, '{"color":"blue"}'),
              ((SELECT id FROM experimentkit_experiments WHERE "key" = 'checkout-button-color'), 1, 'green', 3000, '{"color":"green"}'),
              ((SELECT id FROM experimentkit_experiments WHERE "key" = 'checkout-button-color'), 2, 'red', 2000, NULL),
              ((SELECT id FROM experimentkit_experiments WHERE "key" = 'onboarding-flow'), 0, 'short', 5000, NULL),
              ((SELECT id FROM experimentkit_experiments WHERE "key" = 'onboarding-flow'), 1, 'long', 5000, NULL),
              ((SELECT id FROM experimentkit_experiments WHERE "key" = 'legacy-promo'), 0, 'control', 5000, NULL),
              ((SELECT id FROM experimentkit_experiments WHERE "key" = 'legacy-promo'), 1, 'treatment', 5000, NULL),
              ((SELECT id FROM experimentkit_experiments WHERE "key" = 'draft-banner'), 0, 'off', 10000, NULL);

            UPDATE experimentkit_changes SET counter = 4 WHERE id = 1;
            """;
    }

    // The variants of each subject for "checkout-button-color" and "onboarding-flow". They come from
    // the hash of ADR-0003, which does not change: a different value here moves a real user.
    private static readonly string[] ExpectedAssignments =
    [
        "user-1=control,short",
        "user-2=none,short",
        "user-3=red,long",
        "user-4=green,short",
        "user-5=control,long",
        "user-6=none,short",
        "user-7=control,long",
        "user-8=green,short",
        "user-9=red,long",
        "user-10=none,short",
        "user-11=green,short",
        "user-12=red,long",
        "user-13=green,long",
        "user-14=none,long",
        "user-15=red,long",
        "user-16=none,short",
        "user-17=control,long",
        "user-18=none,short",
        "user-19=control,long",
        "user-20=control,long",
        "user-21=none,short",
        "user-22=none,short",
        "user-23=red,long",
        "user-24=none,short",
        "user-25=red,long",
        "user-26=none,long",
        "user-27=none,short",
        "user-28=green,long",
        "user-29=green,short",
        "user-30=none,short",
    ];

    private sealed class RecordingSink : IExposureSink
    {
        private readonly List<ExposureEvent> events = [];

        public IReadOnlyList<ExposureEvent> Events
        {
            get
            {
                lock (events)
                {
                    return [.. events];
                }
            }
        }

        public Task OnExposureAsync(ExposureEvent exposure, CancellationToken ct)
        {
            lock (events)
            {
                events.Add(exposure);
            }

            return Task.CompletedTask;
        }
    }
}
