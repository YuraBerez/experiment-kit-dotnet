using ExperimentKit.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ExperimentKit.MigrationsHost;

/// <summary>Makes the context for <c>dotnet ef</c> with the SQLite provider and the migrations assembly of the provider package.</summary>
internal sealed class SqliteDesignTimeFactory : IDesignTimeDbContextFactory<ExperimentKitDbContext>
{
    public ExperimentKitDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ExperimentKitDbContext>();
        options.UseSqlite(
            "Data Source=experimentkit-design.db",
            sqlite => sqlite
                .MigrationsAssembly("ExperimentKit.EntityFrameworkCore.Sqlite")
                .MigrationsHistoryTable(ExperimentKitDbContext.MigrationsHistoryTableName));
        return new ExperimentKitDbContext(options.Options);
    }
}
