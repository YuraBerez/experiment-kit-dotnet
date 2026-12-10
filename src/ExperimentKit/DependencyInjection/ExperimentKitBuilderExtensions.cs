using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ExperimentKit;

/// <summary>Store registration for <see cref="ExperimentKitBuilder"/>.</summary>
public static class ExperimentKitBuilderExtensions
{
    /// <summary>
    /// Uses <see cref="InMemoryExperimentStore"/> as the store. Use it for tests and for a single
    /// process. The store is one instance for the whole host, so its data lives as long as the host.
    /// It replaces a store that was registered before.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="seed">Experiments that the store starts with, or <see langword="null"/> for none. The store does not validate them.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="DuplicateExperimentKeyException">Two seed experiments have the same key.</exception>
    public static ExperimentKitBuilder UseInMemoryStore(this ExperimentKitBuilder builder, IEnumerable<Experiment>? seed = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var store = seed is null ? new InMemoryExperimentStore() : new InMemoryExperimentStore(seed);
        builder.Services.RemoveAll<IExperimentStore>();
        builder.Services.AddSingleton<IExperimentStore>(store);
        return builder;
    }
}
