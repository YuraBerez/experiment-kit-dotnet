using ExperimentKit.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ExperimentKit.MigrationsHost;

/// <summary>
/// Makes the context for <c>dotnet ef</c>. The first argument after <c>--</c> picks the provider:
/// <c>sqlite</c> (the default), <c>postgresql</c> or <c>sqlserver</c>. Each provider uses the migrations
/// assembly of its provider package. <c>migrations add</c> and <c>has-pending-model-changes</c> never
/// open the connection.
/// </summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<ExperimentKitDbContext>
{
    private const string history = ExperimentKitDbContext.MigrationsHistoryTableName;

    public ExperimentKitDbContext CreateDbContext(string[] args)
    {
        var provider = args is [var first, ..] ? first.ToLowerInvariant() : "sqlite";
        var options = new DbContextOptionsBuilder<ExperimentKitDbContext>();
        switch (provider)
        {
            case "sqlite":
                options.UseSqlite(
                    "Data Source=experimentkit-design.db",
                    o => o.MigrationsAssembly("ExperimentKit.EntityFrameworkCore.Sqlite").MigrationsHistoryTable(history));
                break;
            case "postgresql":
                options.UseNpgsql(
                    "Host=localhost;Database=experimentkit-design",
                    o => o.MigrationsAssembly("ExperimentKit.EntityFrameworkCore.PostgreSql").MigrationsHistoryTable(history));
                break;
            case "sqlserver":
                options.UseSqlServer(
                    "Server=localhost;Database=experimentkit-design",
                    o => o.MigrationsAssembly("ExperimentKit.EntityFrameworkCore.SqlServer").MigrationsHistoryTable(history));
                break;
            default:
                throw new ArgumentException($"Unknown provider '{provider}'. Use sqlite, postgresql or sqlserver.", nameof(args));
        }

        return new ExperimentKitDbContext(options.Options);
    }
}
