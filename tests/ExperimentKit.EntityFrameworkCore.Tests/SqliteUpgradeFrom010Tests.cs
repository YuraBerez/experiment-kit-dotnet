using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.EntityFrameworkCore.Tests;

/// <summary>S-EF-6 on SQLite: a database with the schema and the data of 0.1.0 upgrades to the current migrations.</summary>
public sealed class SqliteUpgradeFrom010Tests : UpgradeFrom010Tests
{
    protected override string Provider => "Sqlite";

    internal override Task<ProviderDatabase> CreateEmptyDatabaseAsync(Action<IServiceCollection> configure)
    {
        var path = Path.Combine(Path.GetTempPath(), $"experimentkit-upgrade-{Guid.NewGuid():N}.db");
        var connectionString = $"Data Source={path};Default Timeout=30";
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddExperimentKit().UseSqlite(connectionString);
        configure(services);
        return Task.FromResult<ProviderDatabase>(new SqliteUpgradeDatabase(services.BuildServiceProvider(), connectionString, path));
    }
}

internal sealed class SqliteUpgradeDatabase(ServiceProvider services, string connectionString, string path) : ProviderDatabase(services)
{
    public override async Task<IReadOnlyList<string>> TablesAsync() =>
        await ReadColumnAsync("SELECT name FROM sqlite_master WHERE type = 'table'");

    public override async Task<IReadOnlyList<string>> HistoryAsync() =>
        await ReadColumnAsync("SELECT \"MigrationId\" FROM experimentkit_migrations_history ORDER BY \"MigrationId\"");

    public override async Task<long> ScalarAsync(string sql)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqliteCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    public override async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqliteCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>SQLite has the time as an integer: the microseconds since 1970-01-01 UTC.</summary>
    public override string TimeLiteral(string utc) =>
        ((DateTime.Parse(utc, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal) - DateTime.UnixEpoch).Ticks / 10)
        .ToString(System.Globalization.CultureInfo.InvariantCulture);

    public override void Dispose()
    {
        base.Dispose();
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { path, path + "-wal", path + "-shm", path + "-journal" })
        {
            File.Delete(file);
        }
    }

    private async Task<IReadOnlyList<string>> ReadColumnAsync(string sql)
    {
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqliteCommand(sql, connection);
        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
