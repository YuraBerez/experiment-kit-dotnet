using ExperimentKit.Testing;

namespace ExperimentKit.EntityFrameworkCore.Tests;

/// <summary>S-EF-1: the shared store test suite on SQLite with the shipped migrations. It has the parallel same-version update and the parallel duplicate insert.</summary>
public sealed class SqliteExperimentStoreTests : ExperimentStoreTests, IDisposable
{
    private readonly List<SqliteDatabase> databases = [];

    protected override IExperimentStore CreateStore()
    {
        var database = SqliteDatabase.CreateMigratedAsync().GetAwaiter().GetResult();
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
