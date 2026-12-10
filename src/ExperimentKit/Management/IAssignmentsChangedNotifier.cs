namespace ExperimentKit;

/// <summary>
/// An optional hook after each successful management write (spec R-52d). Register it with
/// <see cref="ExperimentKitBuilderExtensions.AddAssignmentsChangedNotifier{TNotifier}"/>. The
/// manager calls it once for each write, in the process of the writer only, after the snapshot of
/// that process is refreshed. Use it to send a broadcast to the other servers (they call
/// <see cref="IExperimentSnapshotRefresher.RefreshAsync"/>) or a push to devices.
/// </summary>
/// <remarks>
/// A failed write does not call the hook. An exception from the hook is logged (Warning, event
/// 7006) and does not change the result of the write.
/// </remarks>
public interface IAssignmentsChangedNotifier
{
    /// <summary>Receives one change.</summary>
    /// <param name="change">The change.</param>
    /// <param name="ct">The cancellation token of the management call.</param>
    /// <returns>A task that completes when the hook is done.</returns>
    Task OnAssignmentsChangedAsync(AssignmentsChangedEvent change, CancellationToken ct);
}
