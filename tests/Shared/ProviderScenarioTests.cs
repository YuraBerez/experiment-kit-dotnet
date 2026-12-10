using ExperimentKit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.EntityFrameworkCore.Tests;

/// <summary>
/// Scenarios S-EF-2, S-EF-3 and S-EF-5 on a real provider, and the storage details that the shared
/// store suite does not cover. A provider test project derives one class and creates the databases.
/// </summary>
public abstract class ProviderScenarioTests
{
    private static readonly CancellationToken ct = CancellationToken.None;

    /// <summary>Creates an own database.</summary>
    /// <param name="migrate"><see langword="true"/> to apply the migrations of the provider package.</param>
    /// <returns>The database.</returns>
    internal abstract Task<ProviderDatabase> CreateDatabaseAsync(bool migrate);

    [Fact]
    public async Task S_EF_2_two_contexts_that_load_the_same_version_cannot_both_save()
    {
        using var database = await CreateDatabaseAsync(migrate: true);
        await database.Store.InsertAsync(Sample("exp-a", version: 3), ct);
        var factory = database.Services.GetRequiredService<IDbContextFactory<ExperimentKitDbContext>>();
        await using var first = await factory.CreateDbContextAsync(ct);
        await using var second = await factory.CreateDbContextAsync(ct);
        var firstRow = await first.Experiments.SingleAsync(ct);
        var secondRow = await second.Experiments.SingleAsync(ct);

        firstRow.Name = "First";
        firstRow.Version = 4;
        await first.SaveChangesAsync(ct);
        secondRow.Name = "Second";
        secondRow.Version = 4;

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(ct));
        Assert.Equal("First", (await database.Store.GetAsync("exp-a", ct))!.Name);
    }

    [Fact]
    public async Task S_EF_2_the_store_maps_a_stale_version_to_a_concurrency_error()
    {
        using var database = await CreateDatabaseAsync(migrate: true);
        await database.Store.InsertAsync(Sample("exp-a", version: 3), ct);
        await database.Store.UpdateAsync(Sample("exp-a", version: 4) with { Name = "First" }, 3, ct);

        var error = await Assert.ThrowsAsync<ExperimentConcurrencyException>(
            () => database.Store.UpdateAsync(Sample("exp-a", version: 4) with { Name = "Second" }, 3, ct));

        Assert.Equal("exp-a", error.Key);
        Assert.Equal("First", (await database.Store.GetAsync("exp-a", ct))!.Name);
    }

    [Fact]
    public async Task S_EF_3_the_change_token_differs_when_one_experiment_is_replaced_by_another()
    {
        using var database = await CreateDatabaseAsync(migrate: true);
        await database.Store.InsertAsync(Sample("exp-a"), ct);
        var before = await database.Store.GetChangeTokenAsync(ct);

        await database.Store.DeleteAsync("exp-a", 1, ct);
        await database.Store.InsertAsync(Sample("exp-b"), ct);

        Assert.NotEqual(before, await database.Store.GetChangeTokenAsync(ct));
    }

    [Fact]
    public async Task S_EF_5_migrate_makes_the_tables_and_the_own_history_table_and_a_second_call_changes_nothing()
    {
        using var database = await CreateDatabaseAsync(migrate: false);

        await database.Services.MigrateExperimentKitAsync(ct);
        var tables = await database.TablesAsync();
        var history = await database.HistoryAsync();
        await database.Services.MigrateExperimentKitAsync(ct);

        Assert.Contains("experimentkit_experiments", tables);
        Assert.Contains("experimentkit_variants", tables);
        Assert.Contains("experimentkit_changes", tables);
        Assert.Contains("experimentkit_migrations_history", tables);
        Assert.DoesNotContain("__EFMigrationsHistory", tables);
        Assert.NotEmpty(history);
        Assert.Equal(history, await database.HistoryAsync());
    }

    [Fact]
    public async Task Times_keep_the_instant_when_the_input_has_another_offset()
    {
        using var database = await CreateDatabaseAsync(migrate: true);
        var experiment = Sample("exp-a") with { StartedAt = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.FromHours(2)) };

        await database.Store.InsertAsync(experiment, ct);

        var loaded = (await database.Store.GetAsync("exp-a", ct))!;
        Assert.Equal(experiment.StartedAt, loaded.StartedAt);
        Assert.Equal(experiment.CreatedAt, loaded.CreatedAt);
    }

    [Fact]
    public async Task Update_replaces_the_variants_and_keeps_their_order()
    {
        using var database = await CreateDatabaseAsync(migrate: true);
        await database.Store.InsertAsync(Sample("exp-a"), ct);

        await database.Store.UpdateAsync(
            Sample("exp-a", version: 2) with { Variants = [new Variant("z", 100), new Variant("a", 9900)] },
            1,
            ct);

        Assert.Equal(["z", "a"], (await database.Store.GetAsync("exp-a", ct))!.Variants.Select(v => v.Key));
        Assert.Equal(2, await database.ScalarAsync("SELECT COUNT(*) FROM experimentkit_variants"));
    }

    [Fact]
    public async Task Delete_removes_the_variants()
    {
        using var database = await CreateDatabaseAsync(migrate: true);
        await database.Store.InsertAsync(Sample("exp-a"), ct);

        await database.Store.DeleteAsync("exp-a", 1, ct);

        Assert.Equal(0, await database.ScalarAsync("SELECT COUNT(*) FROM experimentkit_variants"));
    }

    [Fact]
    public async Task Each_write_increments_the_change_counter_and_a_failed_write_does_not()
    {
        using var database = await CreateDatabaseAsync(migrate: true);
        await database.Store.InsertAsync(Sample("exp-a"), ct);
        await database.Store.UpdateAsync(Sample("exp-a", version: 2), 1, ct);
        await Assert.ThrowsAsync<ExperimentConcurrencyException>(() => database.Store.UpdateAsync(Sample("exp-a", version: 2), 1, ct));
        await Assert.ThrowsAsync<DuplicateExperimentKeyException>(() => database.Store.InsertAsync(Sample("exp-a"), ct));
        await database.Store.DeleteAsync("exp-a", 2, ct);

        Assert.Equal(3, await database.ScalarAsync("SELECT counter FROM experimentkit_changes"));
    }

    [Fact]
    public async Task A_canceled_token_stops_the_call()
    {
        using var database = await CreateDatabaseAsync(migrate: true);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => database.Store.GetAsync("a", cts.Token));
    }

    [Fact]
    public async Task Migrate_without_a_registered_store_gives_an_error()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();

        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.MigrateExperimentKitAsync(ct));
    }

    private static Experiment Sample(string key, int version = 1) => StoreSamples.Create(key, version: version);
}
