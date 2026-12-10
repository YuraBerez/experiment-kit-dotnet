namespace ExperimentKit.Tests.Fixtures;

/// <summary>An exposure sink that keeps each exposure. It can throw on each call.</summary>
internal sealed class RecordingSink : IExposureSink
{
    private readonly List<ExposureEvent> events = [];

    public bool Throw { get; set; }

    public IReadOnlyList<ExposureEvent> Events
    {
        get
        {
            lock (events)
            {
                return [.. events];
            }
        }
    }

    public Task OnExposureAsync(ExposureEvent exposure, CancellationToken ct)
    {
        if (Throw)
        {
            throw new InvalidOperationException("The sink failed.");
        }

        lock (events)
        {
            events.Add(exposure);
        }

        return Task.CompletedTask;
    }
}
