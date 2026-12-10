using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit;

/// <summary>
/// The result of <c>AddExperimentKit</c>. The store, the exposure sink and the optional packages
/// extend it with their own extension methods.
/// </summary>
public sealed class ExperimentKitBuilder
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="services">The service collection of the host.</param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    public ExperimentKitBuilder(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        Services = services;
    }

    /// <summary>Gets the service collection of the host.</summary>
    public IServiceCollection Services { get; }
}
