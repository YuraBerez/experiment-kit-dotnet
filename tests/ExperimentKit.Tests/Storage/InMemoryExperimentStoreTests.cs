using ExperimentKit.Testing;

namespace ExperimentKit.Tests.Storage;

/// <summary>S-STORE-1: the shared store test suite on the in-memory store.</summary>
public class InMemoryExperimentStoreTests : ExperimentStoreTests
{
    protected override IExperimentStore CreateStore() => new InMemoryExperimentStore();

    [Fact]
    public async Task Seed_experiments_are_in_the_store()
    {
        var store = new InMemoryExperimentStore([SharedExampleRunning("a"), SharedExampleRunning("b")]);

        var all = await store.ListAsync(null, CancellationToken.None);

        Assert.Equal(["a", "b"], all.Select(e => e.Key));
    }

    [Fact]
    public void Seed_with_the_same_key_twice_gives_a_duplicate_key_error()
    {
        Assert.Throws<DuplicateExperimentKeyException>(
            () => new InMemoryExperimentStore([SharedExampleRunning("a"), SharedExampleRunning("a")]));
    }

    [Fact]
    public async Task Parallel_inserts_with_different_keys_all_succeed()
    {
        var store = new InMemoryExperimentStore();

        await Task.WhenAll(Enumerable.Range(0, 50).Select(i =>
            Task.Run(() => store.InsertAsync(SharedExampleRunning($"exp-{i}"), CancellationToken.None))));

        Assert.Equal(50, (await store.ListAsync(null, CancellationToken.None)).Count);
    }

    [Fact]
    public async Task A_canceled_token_stops_the_call()
    {
        var store = new InMemoryExperimentStore();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.GetAsync("a", cts.Token));
    }

    private static Experiment SharedExampleRunning(string key) => Fixtures.SharedExample.Running() with { Key = key };
}
