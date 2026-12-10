using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.MsSql;

namespace ExperimentKit.EntityFrameworkCore.Tests;

/// <summary>
/// One SQL Server container for the test run; each test gets its own new database. The image is
/// <c>mcr.microsoft.com/mssql/server:2019-latest</c> (linux/amd64 only). Set the environment variable
/// <c>EXPERIMENTKIT_TEST_MSSQL_IMAGE</c> to use another image, for example on an arm64 computer.
/// A database has <c>READ_COMMITTED_SNAPSHOT</c> off (the default of SQL Server, where readers wait for
/// writers) or on (the default of Azure SQL Database).
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    public const string DefaultImage = "mcr.microsoft.com/mssql/server:2019-latest";

    private readonly MsSqlContainer container = new MsSqlBuilder(
        Environment.GetEnvironmentVariable("EXPERIMENTKIT_TEST_MSSQL_IMAGE") is { Length: > 0 } image ? image : DefaultImage).Build();

    private int databases;

    public Task InitializeAsync() => container.StartAsync();

    public Task DisposeAsync() => container.DisposeAsync().AsTask();

    internal async Task<ProviderDatabase> CreateDatabaseAsync(bool migrate, bool readCommittedSnapshot = false)
    {
        var name = $"test_{Interlocked.Increment(ref databases):D4}_{Guid.NewGuid():N}"[..40];
        await using (var admin = new SqlConnection(container.GetConnectionString()))
        {
            await admin.OpenAsync();
            await using var command = admin.CreateCommand();
            command.CommandText = $"CREATE DATABASE [{name}]; ALTER DATABASE [{name}] SET READ_COMMITTED_SNAPSHOT {(readCommittedSnapshot ? "ON" : "OFF")};";
            await command.ExecuteNonQueryAsync();
        }

        var connectionString = new SqlConnectionStringBuilder(container.GetConnectionString()) { InitialCatalog = name, Pooling = false }.ConnectionString;
        var services = new ServiceCollection();
        services.AddExperimentKit().UseSqlServer(connectionString);
        var database = new SqlServerDatabase(services.BuildServiceProvider(), connectionString);
        if (migrate)
        {
            await database.Services.MigrateExperimentKitAsync();
        }

        return database;
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerDocker : ICollectionFixture<SqlServerFixture>
{
    public const string Name = "sqlserver";
}

internal sealed class SqlServerDatabase : ProviderDatabase
{
    private readonly string connectionString;

    public SqlServerDatabase(ServiceProvider services, string connectionString)
        : base(services)
    {
        this.connectionString = connectionString;
    }

    public override async Task<IReadOnlyList<string>> TablesAsync() =>
        await ReadColumnAsync("SELECT name FROM sys.tables");

    public override async Task<IReadOnlyList<string>> HistoryAsync() =>
        await ReadColumnAsync("SELECT MigrationId FROM experimentkit_migrations_history ORDER BY MigrationId");

    public override async Task<long> ScalarAsync(string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The SQL Server data type of a column.</summary>
    public async Task<string> ColumnTypeAsync(string table, string column)
    {
        var types = await ReadColumnAsync(
            $"SELECT TYPE_NAME(user_type_id) FROM sys.columns WHERE object_id = OBJECT_ID('{table}') AND name = '{column}'");
        return types.Single();
    }

    private async Task<IReadOnlyList<string>> ReadColumnAsync(string sql)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
