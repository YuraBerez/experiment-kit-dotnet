using ExperimentKit.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.EntityFrameworkCore.Tests;

/// <summary>S-EF-1: the shared store test suite on SQL Server (default database settings) with the shipped migrations. It has the parallel same-version update, the parallel duplicate insert and the mixed parallel writes.</summary>
[Collection(SqlServerDocker.Name)]
[Trait("Category", "Docker")]
public sealed class SqlServerExperimentStoreTests(SqlServerFixture fixture) : SqlServerStoreSuite(fixture, readCommittedSnapshot: false);

/// <summary>S-EF-1: the same suite on a database with <c>READ_COMMITTED_SNAPSHOT ON</c> (the default of Azure SQL Database).</summary>
[Collection(SqlServerDocker.Name)]
[Trait("Category", "Docker")]
public sealed class SqlServerSnapshotExperimentStoreTests(SqlServerFixture fixture) : SqlServerStoreSuite(fixture, readCommittedSnapshot: true);

public abstract class SqlServerStoreSuite(SqlServerFixture fixture, bool readCommittedSnapshot) : ExperimentStoreTests, IAsyncLifetime, IDisposable
{
    private readonly List<ProviderDatabase> databases = [];
    private long deadlocksBefore;

    public async Task InitializeAsync() => deadlocksBefore = await fixture.DeadlockCountAsync();

    /// <summary>Every test fails when the server reports a deadlock: the retry of the store must not hide one.</summary>
    public async Task DisposeAsync()
    {
        var deadlocks = await fixture.DeadlockCountAsync() - deadlocksBefore;
        if (deadlocks != 0)
        {
            await File.WriteAllLinesAsync(Path.Combine(Path.GetTempPath(), "experimentkit-deadlock.log"), await fixture.ErrorLogAsync());
        }

        Assert.Equal(0, deadlocks);
    }

    protected override IExperimentStore CreateStore()
    {
        var database = fixture.CreateDatabaseAsync(migrate: true, readCommittedSnapshot).GetAwaiter().GetResult();
        databases.Add(database);
        return database.Store;
    }

    public void Dispose()
    {
        foreach (var database in databases)
        {
            database.Dispose();
        }

        GC.SuppressFinalize(this);
    }
}

/// <summary>Scenarios S-EF-2, S-EF-3 and S-EF-5 on SQL Server.</summary>
[Collection(SqlServerDocker.Name)]
[Trait("Category", "Docker")]
public sealed class SqlServerScenarioTests(SqlServerFixture fixture) : ProviderScenarioTests
{
    internal override Task<ProviderDatabase> CreateDatabaseAsync(bool migrate) => fixture.CreateDatabaseAsync(migrate);

    [Fact]
    public async Task Times_are_stored_as_datetimeoffset_and_the_version_as_an_int()
    {
        using var database = (SqlServerDatabase)await CreateDatabaseAsync(migrate: true);

        Assert.Equal("datetimeoffset", await database.ColumnTypeAsync("experimentkit_experiments", "created_at"));
        Assert.Equal("datetimeoffset", await database.ColumnTypeAsync("experimentkit_experiments", "started_at"));
        Assert.Equal("int", await database.ColumnTypeAsync("experimentkit_experiments", "version"));
    }
}

/// <summary>S-EF-6 on SqlServer: a database with the schema and the data of 0.1.0 upgrades to the current migrations.</summary>
[Collection(SqlServerDocker.Name)]
[Trait("Category", "Docker")]
public sealed class SqlServerUpgradeFrom010Tests(SqlServerFixture fixture) : UpgradeFrom010Tests
{
    protected override string Provider => "SqlServer";

    internal override async Task<ProviderDatabase> CreateEmptyDatabaseAsync(Action<IServiceCollection> configure) =>
        await fixture.CreateDatabaseAsync(migrate: false, configure: configure);
}

/// <summary>The registration checks. They need no Docker.</summary>
public sealed class SqlServerRegistrationTests
{
    [Fact]
    public void Registration_rejects_an_empty_connection_string()
    {
        var builder = new ServiceCollection().AddExperimentKit();

        Assert.Throws<ArgumentException>(() => builder.UseSqlServer(" "));
        Assert.Throws<ArgumentNullException>(() => ExperimentKitSqlServerExtensions.UseSqlServer(null!, "Server=localhost"));
    }
}
