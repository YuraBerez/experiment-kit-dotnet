namespace ExperimentKit.Tests.Fixtures;

/// <summary>The shared state of <see cref="RecordingNotifier"/>: a singleton that the test reads.</summary>
internal sealed class NotifierLog
{
    private readonly List<AssignmentsChangedEvent> events = [];

    public bool Throw { get; set; }

    /// <summary>Gets or sets an action that runs inside the hook, before it records the event.</summary>
    public Func<AssignmentsChangedEvent, Task>? Inside { get; set; }

    public IReadOnlyList<AssignmentsChangedEvent> Events
    {
        get
        {
            lock (events)
            {
                return [.. events];
            }
        }
    }

    public void Add(AssignmentsChangedEvent change)
    {
        lock (events)
        {
            events.Add(change);
        }
    }
}

/// <summary>A changed hook that records each event in <see cref="NotifierLog"/>.</summary>
internal sealed class RecordingNotifier(NotifierLog log) : IAssignmentsChangedNotifier
{
    public async Task OnAssignmentsChangedAsync(AssignmentsChangedEvent change, CancellationToken ct)
    {
        if (log.Inside is { } inside)
        {
            await inside(change);
        }

        log.Add(change);
        if (log.Throw)
        {
            throw new InvalidOperationException("The hook failed.");
        }
    }
}
