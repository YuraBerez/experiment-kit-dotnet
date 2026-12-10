using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ExperimentKit.EntityFrameworkCore;

/// <summary>Registration and migration of the EF Core store.</summary>
public static class ExperimentKitEntityFrameworkExtensions
{
    /// <summary>
    /// Uses <see cref="EntityFrameworkExperimentStore"/> as the store. A provider package calls this
    /// method from its own method (for example <c>UseSqlite</c>); a host calls the provider method.
    /// It registers the factory of <see cref="ExperimentKitDbContext"/> and the store as singletons,
    /// and replaces a store that was registered before.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="configureProvider">Sets the provider, the migrations assembly and the history table on the options.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static ExperimentKitBuilder UseEntityFrameworkCore(this ExperimentKitBuilder builder, Action<DbContextOptionsBuilder> configureProvider)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configureProvider);

        builder.Services.AddDbContextFactory<ExperimentKitDbContext>(configureProvider);
        builder.Services.RemoveAll<IExperimentStore>();
        builder.Services.AddSingleton<IExperimentStore, EntityFrameworkExperimentStore>();
        return builder;
    }

    /// <summary>
    /// Applies the migrations of the experiment tables that are not applied yet. The history is in
    /// the table <see cref="ExperimentKitDbContext.MigrationsHistoryTableName"/>, not in the history
    /// table of the host. A second call applies nothing.
    /// </summary>
    /// <param name="services">The service provider of the host.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the database is up to date.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No EF Core store is registered.</exception>
    public static async Task MigrateExperimentKitAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        var factory = services.GetRequiredService<IDbContextFactory<ExperimentKitDbContext>>();
        await using var db = await factory.CreateDbContextAsync(ct).ConfigureAwait(false);
        await db.Database.MigrateAsync(ct).ConfigureAwait(false);
    }
}
