using ExperimentKit.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ExperimentKit;

/// <summary>SQLite registration for <see cref="ExperimentKitBuilder"/>.</summary>
public static class ExperimentKitSqliteExtensions
{
    /// <summary>
    /// Uses the EF Core store on SQLite. The migrations are in this package. Call
    /// <see cref="ExperimentKitEntityFrameworkExtensions.MigrateExperimentKitAsync"/> at start to
    /// apply them.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="connectionString">The SQLite connection string, for example <c>Data Source=experiments.db</c>.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="connectionString"/> is empty.</exception>
    public static ExperimentKitBuilder UseSqlite(this ExperimentKitBuilder builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        return builder.UseEntityFrameworkCore(options => Configure(options, connectionString));
    }

    internal static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlite(
            connectionString,
            sqlite => sqlite
                .MigrationsAssembly(typeof(ExperimentKitSqliteExtensions).Assembly.GetName().Name)
                .MigrationsHistoryTable(ExperimentKitDbContext.MigrationsHistoryTableName));
}
