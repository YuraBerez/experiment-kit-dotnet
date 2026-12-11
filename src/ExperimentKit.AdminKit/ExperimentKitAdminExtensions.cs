using AdminKit;
using ExperimentKit.AdminKit.Internal;

namespace ExperimentKit.AdminKit;

/// <summary>Registration of the ExperimentKit AdminKit module.</summary>
public static class ExperimentKitAdminExtensions
{
    /// <summary>
    /// Adds the ExperimentKit module to AdminKit: module ID <c>experiments</c>, the routes under
    /// <c>/experiments</c> and the permissions <c>experiments.read</c>, <c>experiments.edit</c>,
    /// <c>experiments.forced</c> and <c>experiments.lifecycle</c> (spec R-61, R-62). The host must also
    /// call <c>AddExperimentKit</c> and register a store.
    /// </summary>
    /// <param name="builder">The AdminKit builder.</param>
    /// <param name="configure">An optional action that sets the options.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The attribute catalog of the options is not valid (spec R-61e).</exception>
    public static AdminKitBuilder AddExperimentKitAdmin(this AdminKitBuilder builder, Action<ExperimentKitAdminOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new ExperimentKitAdminOptions();
        configure?.Invoke(options);
        AttributeCatalog.Validate(options.Attributes);
        return builder.AddModule(new ExperimentsModule(options));
    }
}
