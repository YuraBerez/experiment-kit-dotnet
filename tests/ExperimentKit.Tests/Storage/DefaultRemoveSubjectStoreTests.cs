using ExperimentKit.Testing;

namespace ExperimentKit.Tests.Storage;

/// <summary>
/// S-PRIV-4 (ADR-0010): the default member <c>IExperimentStore.RemoveSubjectAsync</c>, which a custom store gets
/// when it does not override it. The shared store suite runs on a store that uses the default.
/// </summary>
public class DefaultRemoveSubjectStoreTests : ExperimentStoreTests
{
    private static readonly CancellationToken ct = CancellationToken.None;

    protected override IExperimentStore CreateStore() => new DefaultOnlyStore(new InMemoryExperimentStore());

    [Fact]
    public async Task S_PRIV_4_The_default_member_removes_the_subject_one_experiment_at_a_time()
    {
        IExperimentStore store = new DefaultOnlyStore(new InMemoryExperimentStore());
        await store.InsertAsync(StoreSamples.Create("a", ExperimentStatus.Running, version: 2), ct);
        await store.InsertAsync(StoreSamples.Create("b", ExperimentStatus.Stopped, version: 7), ct);
        var now = new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero);

        var changed = await store.RemoveSubjectAsync("qa-user-1", now, ct);

        Assert.Equal([("a", 3), ("b", 8)], changed.Select(e => (e.Key, e.Version)));
        Assert.All(await store.ListAsync(null, ct), e => Assert.DoesNotContain("qa-user-1", e.ForcedVariants.Keys));
    }

    [Fact]
    public async Task S_PRIV_4_The_default_member_retries_a_version_conflict_with_the_new_version()
    {
        var inner = new InMemoryExperimentStore();
        var store = new DefaultOnlyStore(inner);
        await store.InsertAsync(StoreSamples.Create("a", ExperimentStatus.Running, version: 2), ct);
        store.BeforeUpdate = async () =>
        {
            store.BeforeUpdate = null;
            var latest = (await inner.GetAsync("a", ct))!;
            await inner.UpdateAsync(latest with { Name = "Edited", Version = 3 }, 2, ct);
        };

        var changed = await ((IExperimentStore)store).RemoveSubjectAsync("qa-user-1", DateTimeOffset.UnixEpoch, ct);

        var saved = (await inner.GetAsync("a", ct))!;
        Assert.Equal(("a", 4), (changed.Single().Key, changed.Single().Version));
        Assert.Equal(("Edited", 4), (saved.Name, saved.Version));
        Assert.DoesNotContain("qa-user-1", saved.ForcedVariants.Keys);
    }

    [Fact]
    public async Task S_PRIV_4_The_default_member_gives_up_after_five_conflicts()
    {
        var inner = new InMemoryExperimentStore();
        var store = new DefaultOnlyStore(inner);
        await store.InsertAsync(StoreSamples.Create("a", ExperimentStatus.Running, version: 2), ct);
        store.BeforeUpdate = async () =>
        {
            var latest = (await inner.GetAsync("a", ct))!;
            await inner.UpdateAsync(latest with { Version = latest.Version + 1 }, latest.Version, ct);
        };

        await Assert.ThrowsAsync<ExperimentConcurrencyException>(
            () => ((IExperimentStore)store).RemoveSubjectAsync("qa-user-1", DateTimeOffset.UnixEpoch, ct));
    }

    [Fact]
    public async Task S_PRIV_4_The_default_member_skips_an_experiment_that_was_deleted_during_the_call()
    {
        var inner = new InMemoryExperimentStore();
        var store = new DefaultOnlyStore(inner);
        await store.InsertAsync(StoreSamples.Create("a", version: 1), ct);
        await store.InsertAsync(StoreSamples.Create("b", version: 1), ct);
        store.BeforeUpdate = async () =>
        {
            store.BeforeUpdate = null;
            await inner.DeleteAsync("a", 1, ct);
        };

        var changed = await ((IExperimentStore)store).RemoveSubjectAsync("qa-user-1", DateTimeOffset.UnixEpoch, ct);

        Assert.Equal(["b"], changed.Select(e => e.Key));
    }

    /// <summary>Forwards to a store but does not override the default member.</summary>
    private sealed class DefaultOnlyStore(InMemoryExperimentStore inner) : IExperimentStore
    {
        public Func<Task>? BeforeUpdate { get; set; }

        public Task<IReadOnlyList<Experiment>> ListAsync(ExperimentStatus? status, CancellationToken ct) => inner.ListAsync(status, ct);

        public Task<Experiment?> GetAsync(string key, CancellationToken ct) => inner.GetAsync(key, ct);

        public Task<string> GetChangeTokenAsync(CancellationToken ct) => inner.GetChangeTokenAsync(ct);

        public Task InsertAsync(Experiment experiment, CancellationToken ct) => inner.InsertAsync(experiment, ct);

        public async Task UpdateAsync(Experiment experiment, int expectedVersion, CancellationToken ct)
        {
            if (BeforeUpdate is { } hook)
            {
                await hook();
            }

            await inner.UpdateAsync(experiment, expectedVersion, ct);
        }

        public Task DeleteAsync(string key, int expectedVersion, CancellationToken ct) => inner.DeleteAsync(key, expectedVersion, ct);
    }
}
