using ExperimentKit.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ExperimentKit;

/// <summary>, for example <c>Host=localhost;Database=app;Username=app</c> registration for <see cref="ExperimentKitBuilder"/>.</summary>
public static class ExperimentKitPostgreSqlExtensions
{
    /// <summary>
    /// Uses the EF Core store on , for example <c>Host=localhost;Database=app;Username=app</c>. The migrations are in this package. Call
    /// <see cref="ExperimentKitEntityFrameworkExtensions.MigrateExperimentKitAsync"/> at start to
    /// apply them. The tables have the prefix <c>experimentkit_</c> and use the default schema of the connection.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="connectionString">The PostgreSQL connection string, for example <c>Host=localhost;Database=app;Username=app</c>.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="connectionString"/> is empty.</exception>
    public static ExperimentKitBuilder UsePostgreSql(this ExperimentKitBuilder builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        return builder.UseEntityFrameworkCore(options => Configure(options, connectionString));
    }

    internal static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(
            connectionString,
            provider => provider
                .MigrationsAssembly(typeof(ExperimentKitPostgreSqlExtensions).Assembly.GetName().Name)
                .MigrationsHistoryTable(ExperimentKitDbContext.MigrationsHistoryTableName)
                // Retries a transient error, such as a deadlock victim (ADR-0009). The store runs each write as one unit.
                .EnableRetryOnFailure(maxRetryCount: 5, maxRetryDelay: TimeSpan.FromSeconds(2), errorCodesToAdd: null));
}
