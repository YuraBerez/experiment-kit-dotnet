using System.Globalization;

namespace ExperimentKit;

/// <summary>
/// An <see cref="IExperimentStore"/> that keeps the experiments in memory. Use it for tests and
/// for a single process. The data is lost at restart and is not shared between processes. It is
/// thread-safe.
/// </summary>
public sealed class InMemoryExperimentStore : IExperimentStore
{
    private readonly object gate = new();
    private readonly List<Experiment> experiments = [];
    private long changeCount;

    /// <summary>Initializes an empty store.</summary>
    public InMemoryExperimentStore()
    {
    }

    /// <summary>Initializes a store with experiments. The store does not validate them.</summary>
    /// <param name="seed">The experiments to start with.</param>
    /// <exception cref="ArgumentNullException"><paramref name="seed"/> is <see langword="null"/>.</exception>
    /// <exception cref="DuplicateExperimentKeyException">Two experiments have the same key.</exception>
    public InMemoryExperimentStore(IEnumerable<Experiment> seed)
    {
        ArgumentNullException.ThrowIfNull(seed);
        foreach (var experiment in seed)
        {
            ArgumentNullException.ThrowIfNull(experiment, nameof(seed));
            InsertCore(experiment);
        }
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<Experiment>> ListAsync(ExperimentStatus? status, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            IReadOnlyList<Experiment> result = [.. experiments.Where(e => status is null || e.Status == status)];
            return Task.FromResult(result);
        }
    }

    /// <inheritdoc/>
    public Task<Experiment?> GetAsync(string key, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(key);
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            return Task.FromResult(experiments.Find(e => e.Key == key));
        }
    }

    /// <inheritdoc/>
    public Task<string> GetChangeTokenAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            return Task.FromResult(changeCount.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <inheritdoc/>
    public Task InsertAsync(Experiment experiment, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(experiment);
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            InsertCore(experiment);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task UpdateAsync(Experiment experiment, int expectedVersion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(experiment);
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            var index = IndexOf(experiment.Key, expectedVersion);
            experiments[index] = experiment;
            changeCount++;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task DeleteAsync(string key, int expectedVersion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(key);
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            experiments.RemoveAt(IndexOf(key, expectedVersion));
            changeCount++;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<Experiment>> RemoveSubjectAsync(string subjectId, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(subjectId);
        ct.ThrowIfCancellationRequested();
        lock (gate)
        {
            var changed = new List<Experiment>();
            for (var i = 0; i < experiments.Count; i++)
            {
                var current = experiments[i];
                if (!current.ForcedVariants.ContainsKey(subjectId))
                {
                    continue;
                }

                var forced = new Dictionary<string, string>(current.ForcedVariants, StringComparer.Ordinal);
                forced.Remove(subjectId);
                var next = current with { ForcedVariants = forced, Version = current.Version + 1, UpdatedAt = now };
                experiments[i] = next;
                changed.Add(next);
            }

            if (changed.Count > 0)
            {
                changeCount++;
            }

            return Task.FromResult<IReadOnlyList<Experiment>>(changed);
        }
    }

    private void InsertCore(Experiment experiment)
    {
        if (experiments.Exists(e => e.Key == experiment.Key))
        {
            throw new DuplicateExperimentKeyException(experiment.Key);
        }

        experiments.Add(experiment);
        changeCount++;
    }

    private int IndexOf(string key, int expectedVersion)
    {
        var index = experiments.FindIndex(e => e.Key == key);
        if (index < 0)
        {
            throw new ExperimentNotFoundException(key);
        }

        if (experiments[index].Version != expectedVersion)
        {
            throw new ExperimentConcurrencyException(key, expectedVersion);
        }

        return index;
    }
}
