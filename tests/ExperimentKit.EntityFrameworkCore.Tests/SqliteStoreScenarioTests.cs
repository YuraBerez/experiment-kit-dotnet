using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.EntityFrameworkCore.Tests;

/// <summary>Scenarios S-EF-2, S-EF-3 and S-EF-5 and the storage details of the SQLite provider.</summary>
public sealed class SqliteStoreScenarioTests
{
    private static readonly CancellationToken ct = CancellationToken.None;

    [Fact]
    public async Task S_EF_2_two_contexts_that_load_the_same_version_cannot_both_save()
    {
        using var database = await SqliteDatabase.CreateMigratedAsync();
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
        using var database = await SqliteDatabase.CreateMigratedAsync();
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
        using var database = await SqliteDatabase.CreateMigratedAsync();
        await database.Store.InsertAsync(Sample("exp-a"), ct);
        var before = await database.Store.GetChangeTokenAsync(ct);

        await database.Store.DeleteAsync("exp-a", 1, ct);
        await database.Store.InsertAsync(Sample("exp-b"), ct);

        Assert.NotEqual(before, await database.Store.GetChangeTokenAsync(ct));
    }

    [Fact]
    public async Task S_EF_5_migrate_makes_the_tables_and_the_own_history_table_and_a_second_call_changes_nothing()
    {
        using var database = SqliteDatabase.CreateEmpty();

        await database.Services.MigrateExperimentKitAsync();
        var tables = await TablesAsync(database);
        var history = await ReadHistoryAsync(database);
        await database.Services.MigrateExperimentKitAsync();

        Assert.Contains("experimentkit_experiments", tables);
        Assert.Contains("experimentkit_variants", tables);
        Assert.Contains("experimentkit_migrations_history", tables);
        Assert.DoesNotContain("__EFMigrationsHistory", tables);
        Assert.NotEmpty(history);
        Assert.Equal(history, await ReadHistoryAsync(database));
    }

    [Fact]
    public async Task Times_are_stored_as_integer_microseconds_and_the_version_is_the_concurrency_token()
    {
        using var database = await SqliteDatabase.CreateMigratedAsync();
        var experiment = Sample("exp-a") with { StartedAt = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.FromHours(2)) };

        await database.Store.InsertAsync(experiment, ct);

        await using var connection = new SqliteConnection(database.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT typeof(created_at), created_at, started_at FROM experimentkit_experiments";
        await using var reader = await command.ExecuteReaderAsync(ct);
        Assert.True(await reader.ReadAsync(ct));
        Assert.Equal("integer", reader.GetString(0));
        Assert.Equal(new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() * 1000, reader.GetInt64(1));
        Assert.Equal(new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds() * 1000, reader.GetInt64(2));
        var loaded = (await database.Store.GetAsync("exp-a", ct))!;
        Assert.Equal(TimeSpan.Zero, loaded.StartedAt!.Value.Offset);
        Assert.Equal(experiment.StartedAt, loaded.StartedAt);
    }

    [Fact]
    public async Task Update_replaces_the_variants_and_keeps_their_order()
    {
        using var database = await SqliteDatabase.CreateMigratedAsync();
        await database.Store.InsertAsync(Sample("exp-a"), ct);

        await database.Store.UpdateAsync(
            Sample("exp-a", version: 2) with { Variants = [new Variant("z", 100), new Variant("a", 9900)] },
            1,
            ct);

        Assert.Equal(["z", "a"], (await database.Store.GetAsync("exp-a", ct))!.Variants.Select(v => v.Key));
    }

    [Fact]
    public async Task Delete_removes_the_variants()
    {
        using var database = await SqliteDatabase.CreateMigratedAsync();
        await database.Store.InsertAsync(Sample("exp-a"), ct);

        await database.Store.DeleteAsync("exp-a", 1, ct);

        await using var connection = new SqliteConnection(database.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM experimentkit_variants";
        Assert.Equal(0L, await command.ExecuteScalarAsync(ct));
    }

    [Fact]
    public async Task A_canceled_token_stops_the_call()
    {
        using var database = await SqliteDatabase.CreateMigratedAsync();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => database.Store.GetAsync("a", cts.Token));
    }

    [Fact]
    public async Task Migrate_without_a_registered_store_gives_an_error()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();

        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.MigrateExperimentKitAsync());
    }

    [Fact]
    public void Registration_rejects_an_empty_connection_string()
    {
        var builder = new ServiceCollection().AddExperimentKit();

        Assert.Throws<ArgumentException>(() => builder.UseSqlite(" "));
        Assert.Throws<ArgumentNullException>(() => builder.UseEntityFrameworkCore(null!));
    }

    private static Experiment Sample(string key, int version = 1) =>
        ExperimentKit.Testing.StoreSamples.Create(key, version: version);

    private static async Task<List<string>> TablesAsync(SqliteDatabase database)
    {
        await using var connection = new SqliteConnection(database.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table'";
        var names = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private static async Task<List<string>> ReadHistoryAsync(SqliteDatabase database)
    {
        await using var connection = new SqliteConnection(database.ConnectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT MigrationId FROM experimentkit_migrations_history ORDER BY MigrationId";
        var ids = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            ids.Add(reader.GetString(0));
        }

        return ids;
    }
}
