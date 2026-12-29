using ExperimentKit.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.EntityFrameworkCore.Tests;

/// <summary>S-EF-1: the shared store test suite on PostgreSQL with the shipped migrations. It has the parallel same-version update, the parallel duplicate insert and the mixed parallel writes.</summary>
[Collection(PostgreSqlDocker.Name)]
[Trait("Category", "Docker")]
public sealed class PostgreSqlExperimentStoreTests(PostgreSqlFixture fixture) : ExperimentStoreTests, IDisposable
{
    private readonly List<ProviderDatabase> databases = [];

    protected override IExperimentStore CreateStore()
    {
        var database = fixture.CreateDatabaseAsync(migrate: true).GetAwaiter().GetResult();
        databases.Add(database);
        return database.Store;
    }

    public void Dispose()
    {
        foreach (var database in databases)
        {
            database.Dispose();
        }
    }
}

/// <summary>Scenarios S-EF-2, S-EF-3 and S-EF-5 on PostgreSQL.</summary>
[Collection(PostgreSqlDocker.Name)]
[Trait("Category", "Docker")]
public sealed class PostgreSqlScenarioTests(PostgreSqlFixture fixture) : ProviderScenarioTests
{
    internal override Task<ProviderDatabase> CreateDatabaseAsync(bool migrate) => fixture.CreateDatabaseAsync(migrate);

    [Fact]
    public async Task Times_are_stored_as_timestamptz_and_the_version_as_an_integer()
    {
        using var database = (PostgreSqlDatabase)await CreateDatabaseAsync(migrate: true);

        Assert.Equal("timestamp with time zone", await database.ColumnTypeAsync("experimentkit_experiments", "created_at"));
        Assert.Equal("timestamp with time zone", await database.ColumnTypeAsync("experimentkit_experiments", "started_at"));
        Assert.Equal("integer", await database.ColumnTypeAsync("experimentkit_experiments", "version"));
    }
}

/// <summary>S-EF-6 on PostgreSql: a database with the schema and the data of 0.1.0 upgrades to the current migrations.</summary>
[Collection(PostgreSqlDocker.Name)]
[Trait("Category", "Docker")]
public sealed class PostgreSqlUpgradeFrom010Tests(PostgreSqlFixture fixture) : UpgradeFrom010Tests
{
    protected override string Provider => "PostgreSql";

    internal override async Task<ProviderDatabase> CreateEmptyDatabaseAsync(Action<IServiceCollection> configure) =>
        await fixture.CreateDatabaseAsync(migrate: false, configure: configure);
}

/// <summary>The registration checks. They need no Docker.</summary>
public sealed class PostgreSqlRegistrationTests
{
    [Fact]
    public void Registration_rejects_an_empty_connection_string()
    {
        var builder = new ServiceCollection().AddExperimentKit();

        Assert.Throws<ArgumentException>(() => builder.UsePostgreSql(" "));
        Assert.Throws<ArgumentNullException>(() => ExperimentKitPostgreSqlExtensions.UsePostgreSql(null!, "Host=localhost"));
    }
}
