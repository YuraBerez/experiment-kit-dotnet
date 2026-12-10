using ExperimentKit.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ExperimentKit;

/// <summary>, for example <c>Server=localhost;Database=app;Integrated Security=true</c> registration for <see cref="ExperimentKitBuilder"/>.</summary>
public static class ExperimentKitSqlServerExtensions
{
    /// <summary>
    /// Uses the EF Core store on , for example <c>Server=localhost;Database=app;Integrated Security=true</c>. The migrations are in this package. Call
    /// <see cref="ExperimentKitEntityFrameworkExtensions.MigrateExperimentKitAsync"/> at start to
    /// apply them. The tables have the prefix <c>experimentkit_</c> and use the default schema of the connection.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="connectionString">The SQL Server connection string, for example <c>Server=localhost;Database=app;Integrated Security=true</c>.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="connectionString"/> is empty.</exception>
    public static ExperimentKitBuilder UseSqlServer(this ExperimentKitBuilder builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        return builder.UseEntityFrameworkCore(options => Configure(options, connectionString));
    }

    internal static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseSqlServer(
            connectionString,
            provider => provider
                .MigrationsAssembly(typeof(ExperimentKitSqlServerExtensions).Assembly.GetName().Name)
                .MigrationsHistoryTable(ExperimentKitDbContext.MigrationsHistoryTableName)
                // Retries a transient error, such as a deadlock victim (ADR-0009). The store runs each write as one unit.
                .EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(2), errorNumbersToAdd: null));
}
