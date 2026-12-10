namespace ExperimentKit;

/// <summary>
/// Brings the snapshot of the experiments in this process up to date on demand (spec R-52c). A
/// host calls it from its own broadcast, for example a message from a bus, so that a change
/// reaches this process at once. It is a singleton.
/// </summary>
public interface IExperimentSnapshotRefresher
{
    /// <summary>
    /// Reads the change token and, when it changed, loads a new snapshot. It ignores
    /// <see cref="ExperimentKitOptions.ChangeCheckInterval"/>. When a check is running, the call
    /// waits for it and then runs one more check, so a change that was written after the running
    /// check started is not missed.
    /// </summary>
    /// <param name="ct">The cancellation token. It stops only the wait; the check continues.</param>
    /// <returns>
    /// <see langword="true"/> when the snapshot is current after the call;
    /// <see langword="false"/> when the check or the load failed (the old snapshot stays, and a
    /// Warning is logged).
    /// </returns>
    Task<bool> RefreshAsync(CancellationToken ct = default);
}
