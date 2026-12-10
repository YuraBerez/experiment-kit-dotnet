using ExperimentKit.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.EntityFrameworkCore.Tests;

/// <summary>A migrated SQLite database in a temporary file, and the service provider that uses it.</summary>
internal sealed class SqliteDatabase : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), $"experimentkit-{Guid.NewGuid():N}.db");

    private SqliteDatabase()
    {
        var services = new ServiceCollection();
        services.AddExperimentKit().UseSqlite(ConnectionString);
        Services = services.BuildServiceProvider();
    }

    public ServiceProvider Services { get; }

    public string ConnectionString => $"Data Source={path};Default Timeout=30";

    public IExperimentStore Store => Services.GetRequiredService<IExperimentStore>();

    public static async Task<SqliteDatabase> CreateMigratedAsync()
    {
        var database = new SqliteDatabase();
        await database.Services.MigrateExperimentKitAsync();
        return database;
    }

    public static SqliteDatabase CreateEmpty() => new();

    public void Dispose()
    {
        Services.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var file in new[] { path, path + "-wal", path + "-shm", path + "-journal" })
        {
            File.Delete(file);
        }
    }
}
