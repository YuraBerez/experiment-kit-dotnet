namespace ExperimentKit.Tests.Fixtures;

/// <summary>A scoped store over a shared store whose disposal throws, so the scope of a check throws.</summary>
internal sealed class DisposeFailingStore(InMemoryExperimentStore inner) : IExperimentStore, IAsyncDisposable, IDisposable
{
    public Task<IReadOnlyList<Experiment>> ListAsync(ExperimentStatus? status, CancellationToken ct) => inner.ListAsync(status, ct);

    public Task<Experiment?> GetAsync(string key, CancellationToken ct) => inner.GetAsync(key, ct);

    public Task<string> GetChangeTokenAsync(CancellationToken ct) => inner.GetChangeTokenAsync(ct);

    public Task InsertAsync(Experiment experiment, CancellationToken ct) => inner.InsertAsync(experiment, ct);

    public Task UpdateAsync(Experiment experiment, int expectedVersion, CancellationToken ct) => inner.UpdateAsync(experiment, expectedVersion, ct);

    public Task DeleteAsync(string key, int expectedVersion, CancellationToken ct) => inner.DeleteAsync(key, expectedVersion, ct);

    public ValueTask DisposeAsync() => throw new InvalidOperationException("The disposal failed.");

    public void Dispose() => throw new InvalidOperationException("The disposal failed.");
}
