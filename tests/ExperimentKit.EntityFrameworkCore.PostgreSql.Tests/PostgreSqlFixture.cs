using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace ExperimentKit.EntityFrameworkCore.Tests;

/// <summary>
/// One PostgreSQL container for the test run; each test gets its own new database. The image is
/// <c>postgres:17-alpine</c>. Set the environment variable <c>EXPERIMENTKIT_TEST_POSTGRES_IMAGE</c> to use another image.
/// </summary>
public sealed class PostgreSqlFixture : IAsyncLifetime
{
    public const string DefaultImage = "postgres:17-alpine";

    private readonly PostgreSqlContainer container = new PostgreSqlBuilder(
        Environment.GetEnvironmentVariable("EXPERIMENTKIT_TEST_POSTGRES_IMAGE") is { Length: > 0 } image ? image : DefaultImage).Build();

    private int databases;

    public Task InitializeAsync() => container.StartAsync();

    public Task DisposeAsync() => container.DisposeAsync().AsTask();

    internal async Task<ProviderDatabase> CreateDatabaseAsync(bool migrate, Action<IServiceCollection>? configure = null)
    {
        var name = $"test_{Interlocked.Increment(ref databases):D4}_{Guid.NewGuid():N}";
        await using (var admin = new NpgsqlConnection(container.GetConnectionString()))
        {
            await admin.OpenAsync();
            await using var command = admin.CreateCommand();
            command.CommandText = $"CREATE DATABASE \"{name}\"";
            await command.ExecuteNonQueryAsync();
        }

        var connectionString = new NpgsqlConnectionStringBuilder(container.GetConnectionString()) { Database = name, Pooling = false }.ConnectionString;
        var services = new ServiceCollection();
        services.AddExperimentKit().UsePostgreSql(connectionString);
        services.AddLogging();
        configure?.Invoke(services);
        var database = new PostgreSqlDatabase(services.BuildServiceProvider(), connectionString);
        if (migrate)
        {
            await database.Services.MigrateExperimentKitAsync();
        }

        return database;
    }
}

[CollectionDefinition(Name)]
public sealed class PostgreSqlDocker : ICollectionFixture<PostgreSqlFixture>
{
    public const string Name = "postgresql";
}

internal sealed class PostgreSqlDatabase : ProviderDatabase
{
    private readonly string connectionString;

    public PostgreSqlDatabase(ServiceProvider services, string connectionString)
        : base(services)
    {
        this.connectionString = connectionString;
    }

    public override async Task<IReadOnlyList<string>> TablesAsync() =>
        await ReadColumnAsync("SELECT table_name FROM information_schema.tables WHERE table_schema = current_schema()");

    public override async Task<IReadOnlyList<string>> HistoryAsync() =>
        await ReadColumnAsync("SELECT \"MigrationId\" FROM experimentkit_migrations_history ORDER BY \"MigrationId\"");

    public override async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public override string TimeLiteral(string utc) => $"'{utc}+00'";

    public override async Task<long> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The PostgreSQL data type of a column.</summary>
    public async Task<string> ColumnTypeAsync(string table, string column)
    {
        var types = await ReadColumnAsync(
            $"SELECT data_type FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = '{table}' AND column_name = '{column}'");
        return types.Single();
    }

    private async Task<IReadOnlyList<string>> ReadColumnAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
