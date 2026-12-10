using ExperimentKit;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers ExperimentKit in the service collection.</summary>
public static class ExperimentKitServiceCollectionExtensions
{
    /// <summary>
    /// Adds ExperimentKit: the options (validated at start), <see cref="IExperimentManager"/>,
    /// <see cref="IExperimentEvaluator"/> with its snapshot cache, and
    /// <see cref="IExperimentSnapshotRefresher"/>.
    /// Choose a store on the returned builder, for example
    /// <see cref="ExperimentKitBuilderExtensions.UseInMemoryStore"/>. The call can be repeated.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">An optional action that sets the options.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public static ExperimentKitBuilder AddExperimentKit(
        this IServiceCollection services, Action<ExperimentKitOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = services.AddOptions<ExperimentKitOptions>().ValidateOnStart();
        if (configure is not null)
        {
            options.Configure(configure);
        }

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ExperimentKitOptions>, ExperimentKitOptionsValidator>());
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IExperimentStore>(static _ => throw new InvalidOperationException(
            "No experiment store is registered. Call UseInMemoryStore() or a database store method on the builder that AddExperimentKit returns."));
        services.TryAddScoped<IExperimentManager, ExperimentManager>();
        services.TryAddSingleton<ExperimentSnapshotCache>();
        services.TryAddSingleton<IExperimentSnapshotRefresher>(static sp => sp.GetRequiredService<ExperimentSnapshotCache>());
        services.TryAddSingleton<ExperimentKitMetrics>();
        services.TryAddSingleton<IExposureSink, NullExposureSink>();
        services.TryAddSingleton<IExperimentEvaluator, ExperimentEvaluator>();
        return new ExperimentKitBuilder(services);
    }
}
