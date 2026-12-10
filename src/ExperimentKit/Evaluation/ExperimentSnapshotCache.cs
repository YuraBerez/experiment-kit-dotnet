using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ExperimentKit;

/// <summary>
/// The snapshot of the experiments and the change-token check (ADR-0007, spec R-49 to R-52c).
/// </summary>
/// <remarks>
/// One check runs at a time (single flight). An evaluation does not wait for a check, except for
/// the first load. A forced check (<see cref="RefreshAsync"/>) that comes while a check runs
/// waits for it and then runs one more check; all forced calls of that time share the one more
/// check. The store is scoped, so each check makes its own scope.
/// </remarks>
internal sealed class ExperimentSnapshotCache : IExperimentSnapshotRefresher
{
    private readonly IServiceScopeFactory scopes;
    private readonly TimeProvider time;
    private readonly ILogger logger;
    private readonly TimeSpan interval;
    private readonly object gate = new();

    private volatile State state = new(null, DateTimeOffset.MinValue, Due: true);
    private Task<bool>? running;
    private TaskCompletionSource<bool>? queued;

    public ExperimentSnapshotCache(
        IServiceScopeFactory scopes, IOptions<ExperimentKitOptions> options, TimeProvider time, ILogger<ExperimentSnapshotCache> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        this.scopes = scopes;
        this.time = time;
        this.logger = logger;
        interval = options.Value.ChangeCheckInterval;
    }

    /// <summary>
    /// Gets the current snapshot. The first call loads it and waits. A later call starts a check
    /// in the background when the snapshot is due, and does not wait for it.
    /// </summary>
    /// <returns>The snapshot, or <see langword="null"/> when no snapshot could be loaded.</returns>
    public async Task<ExperimentSnapshot?> GetAsync(CancellationToken ct)
    {
        var current = state;
        if (current.Snapshot is { } snapshot)
        {
            if (IsDue(current))
            {
                _ = StartCheck(force: false, background: true);
            }

            return snapshot;
        }

        if (!IsDue(current))
        {
            return null;
        }

        await StartCheck(force: false, background: false).WaitAsync(ct).ConfigureAwait(false);
        return state.Snapshot;
    }

    /// <inheritdoc/>
    public Task<bool> RefreshAsync(CancellationToken ct = default) =>
        StartCheck(force: true, background: false).WaitAsync(ct);

    /// <summary>Gives a task that completes when no check runs. For tests.</summary>
    internal async Task WhenIdleAsync()
    {
        while (true)
        {
            Task? pending;
            lock (gate)
            {
                pending = running;
            }

            if (pending is null)
            {
                return;
            }

            await pending.ConfigureAwait(false);
        }
    }

    private bool IsDue(State current) => current.Due || time.GetUtcNow() - current.CheckedAt >= interval;

    private Task<bool> StartCheck(bool force, bool background)
    {
        TaskCompletionSource<bool> run;
        lock (gate)
        {
            if (running is not null)
            {
                if (!force)
                {
                    return running;
                }

                queued ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                return queued.Task;
            }

            run = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            running = run.Task;
        }

        if (background)
        {
            _ = Task.Run(() => RunChecksAsync(run, force));
        }
        else
        {
            _ = RunChecksAsync(run, force);
        }

        return run.Task;
    }

    // Runs the check of 'run', then the queued check, if any. It never throws.
    private async Task RunChecksAsync(TaskCompletionSource<bool> run, bool force)
    {
        var current = run;
        var forced = force;
        while (true)
        {
            var ok = await CheckAsync(forced).ConfigureAwait(false);
            TaskCompletionSource<bool>? next;
            lock (gate)
            {
                next = queued;
                queued = null;
                running = next?.Task;
            }

            current.SetResult(ok);
            if (next is null)
            {
                return;
            }

            current = next;
            forced = true;
        }
    }

    private async Task<bool> CheckAsync(bool forced)
    {
        var before = state;
        string token;
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            IExperimentStore store;
            try
            {
                store = scope.ServiceProvider.GetRequiredService<IExperimentStore>();
                token = await store.GetChangeTokenAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Fail(before, forced, ex, Log.ChangeTokenCheckFailed);
                return false;
            }

            if (before.Snapshot is { } snapshot && string.Equals(snapshot.Token, token, StringComparison.Ordinal))
            {
                state = new State(snapshot, time.GetUtcNow(), Due: false);
                return true;
            }

            IReadOnlyList<Experiment> experiments;
            try
            {
                experiments = await store.ListAsync(null, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Fail(before, forced, ex, Log.SnapshotLoadFailed);
                return false;
            }

            var loaded = new ExperimentSnapshot(experiments, token);
            state = new State(loaded, time.GetUtcNow(), Due: false);
            Log.SnapshotActive(logger, loaded.Experiments.Count, token);
            return true;
        }
    }

    // A failed forced check (spec R-45) makes the next evaluation check at once; a failed
    // interval check waits for the next interval (spec R-51).
    private void Fail(State before, bool forced, Exception ex, Action<ILogger, Exception> log)
    {
        if (before.Snapshot is null)
        {
            Log.FirstLoadFailed(logger, ex);
        }
        else
        {
            log(logger, ex);
        }

        state = new State(before.Snapshot, time.GetUtcNow(), Due: forced && before.Snapshot is not null);
    }

    private sealed record State(ExperimentSnapshot? Snapshot, DateTimeOffset CheckedAt, bool Due);
}
