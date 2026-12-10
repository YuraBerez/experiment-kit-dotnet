namespace ExperimentKit;

/// <summary>The default sink: it does nothing, so no exposure leaves the server (spec R-36b).</summary>
public sealed class NullExposureSink : IExposureSink
{
    /// <inheritdoc/>
    public Task OnExposureAsync(ExposureEvent exposure, CancellationToken ct) => Task.CompletedTask;
}
