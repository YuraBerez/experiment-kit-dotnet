using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ExperimentKit;

/// <summary>Store, exposure and changed hook registration for <see cref="ExperimentKitBuilder"/>.</summary>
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

    /// <summary>
    /// Registers the exposure sink of the host as a singleton (spec R-36b, R-37). It replaces a sink
    /// that was registered before. Without a sink, no exposure leaves the server.
    /// </summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static ExperimentKitBuilder AddExposureSink<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TSink>(this ExperimentKitBuilder builder)
        where TSink : class, IExposureSink
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.RemoveAll<IExposureSink>();
        builder.Services.AddSingleton<IExposureSink, TSink>();
        return builder;
    }

    /// <summary>
    /// Drops an exposure when the same deduplication key went to the sink less than one hour ago in
    /// this process, and keeps 100000 keys or fewer (spec R-42). It is a cost control, not a
    /// guarantee: other processes and a restart send the exposure again.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static ExperimentKitBuilder AddExposureDeduplication(this ExperimentKitBuilder builder) =>
        AddExposureDeduplication(builder, TimeSpan.FromHours(1), 100000);

    /// <summary>
    /// Drops an exposure when the same deduplication key went to the sink less than
    /// <paramref name="window"/> ago in this process (spec R-42). It keeps
    /// <paramref name="capacity"/> keys or fewer and removes the oldest key first. It is a cost
    /// control, not a guarantee: other processes and a restart send the exposure again.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="window">How long a key stays. It must be greater than zero.</param>
    /// <param name="capacity">The maximum number of keys. It must be 1 or more.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The window or the capacity is not positive.</exception>
    public static ExperimentKitBuilder AddExposureDeduplication(this ExperimentKitBuilder builder, TimeSpan window, int capacity)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);

        builder.Services.RemoveAll<ExposureDeduplicationSettings>();
        builder.Services.AddSingleton(new ExposureDeduplicationSettings(window, capacity));
        return builder;
    }

    /// <summary>
    /// Registers the changed hook of the host as a scoped service (spec R-52d). The manager calls it
    /// after each successful write, in the process of the writer only. It replaces a notifier that
    /// was registered before.
    /// </summary>
    /// <typeparam name="TNotifier">The notifier type.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static ExperimentKitBuilder AddAssignmentsChangedNotifier<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TNotifier>(this ExperimentKitBuilder builder)
        where TNotifier : class, IAssignmentsChangedNotifier
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.RemoveAll<IAssignmentsChangedNotifier>();
        builder.Services.AddScoped<IAssignmentsChangedNotifier, TNotifier>();
        return builder;
    }
}
