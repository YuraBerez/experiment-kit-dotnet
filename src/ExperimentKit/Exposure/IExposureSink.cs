namespace ExperimentKit;

/// <summary>
/// The optional server path for exposures (spec R-36b, R-37). The host implements it and sends
/// each exposure to its analytics tool. Register it with
/// <see cref="ExperimentKitBuilderExtensions.AddExposureSink{TSink}"/>. Without a registered sink,
/// no exposure leaves the server.
/// </summary>
/// <remarks>
/// The sink is a singleton. It must return quickly: a sink that sends over the network puts the
/// event in a queue and sends it in the background. The library logs an exception from the sink
/// and does not retry (spec R-41).
/// </remarks>
public interface IExposureSink
{
    /// <summary>Receives one exposure.</summary>
    /// <param name="exposure">The exposure.</param>
    /// <param name="ct">The cancellation token of the caller.</param>
    /// <returns>A task that completes when the sink accepted the exposure.</returns>
    Task OnExposureAsync(ExposureEvent exposure, CancellationToken ct);
}
