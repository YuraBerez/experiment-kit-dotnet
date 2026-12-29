namespace ExperimentKit.Tests.Fixtures;

/// <summary>
/// A store that wraps another store. It counts the reads, can fail on each read, and can hold a
/// list read until the test releases it.
/// </summary>
internal sealed class ScriptedStore(IExperimentStore inner) : IExperimentStore
{
    private int tokenReads;
    private int listReads;

    public int TokenReads => Volatile.Read(ref tokenReads);

    public int ListReads => Volatile.Read(ref listReads);

    /// <summary>Gets or sets a value that makes each token read throw.</summary>
    public bool FailToken { get; set; }

    /// <summary>Gets or sets a value that makes each list read throw.</summary>
    public bool FailList { get; set; }

    /// <summary>Gets or sets a gate. A list read takes the data first, then waits for the gate.</summary>
    public TaskCompletionSource? ListGate { get; set; }

    /// <summary>Gets or sets a list that a list read gives instead of the data (incorrect data from a custom store).</summary>
    public Func<IReadOnlyList<Experiment>?>? ListOverride { get; set; }

    /// <summary>Gets or sets a value that makes each token read give <see langword="null"/>.</summary>
    public bool NullToken { get; set; }

    /// <summary>Gets or sets an action that runs on each token read (for example a clock move).</summary>
    public Action? OnTokenRead { get; set; }

    public async Task<IReadOnlyList<Experiment>> ListAsync(ExperimentStatus? status, CancellationToken ct)
    {
        Interlocked.Increment(ref listReads);
        if (FailList)
        {
            throw new InvalidOperationException("The store is not available.");
        }

        if (ListOverride is { } wrong)
        {
            return wrong()!;
        }

        var result = await inner.ListAsync(status, ct);
        if (ListGate is { } gate)
        {
            await gate.Task;
        }

        return result;
    }

    public Task<Experiment?> GetAsync(string key, CancellationToken ct) => inner.GetAsync(key, ct);

    public Task<string> GetChangeTokenAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref tokenReads);
        OnTokenRead?.Invoke();
        if (NullToken)
        {
            return Task.FromResult<string>(null!);
        }

        return FailToken
            ? throw new InvalidOperationException("The store is not available.")
            : inner.GetChangeTokenAsync(ct);
    }

    public Task InsertAsync(Experiment experiment, CancellationToken ct) => inner.InsertAsync(experiment, ct);

    public Task UpdateAsync(Experiment experiment, int expectedVersion, CancellationToken ct) =>
        inner.UpdateAsync(experiment, expectedVersion, ct);

    public Task DeleteAsync(string key, int expectedVersion, CancellationToken ct) => inner.DeleteAsync(key, expectedVersion, ct);

    public Task<IReadOnlyList<Experiment>> RemoveSubjectAsync(string subjectId, DateTimeOffset now, CancellationToken ct) =>
        inner.RemoveSubjectAsync(subjectId, now, ct);
}
