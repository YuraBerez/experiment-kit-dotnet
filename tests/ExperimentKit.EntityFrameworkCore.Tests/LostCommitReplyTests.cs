using System.Data.Common;
using ExperimentKit.EntityFrameworkCore;
using ExperimentKit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.EntityFrameworkCore.Tests;

/// <summary>
/// A transient error after the commit (the reply of the database is lost): the execution strategy runs
/// the write again, and the store must report the saved write as a success (ADR-0009).
/// </summary>
public sealed class LostCommitReplyTests : IDisposable
{
    private static readonly CancellationToken ct = CancellationToken.None;

    private readonly string path = Path.Combine(Path.GetTempPath(), $"experimentkit-{Guid.NewGuid():N}.db");
    private readonly LoseCommitReplyInterceptor interceptor = new();
    private readonly ServiceProvider services;

    public LostCommitReplyTests()
    {
        var collection = new ServiceCollection();
        collection.AddExperimentKit().UseEntityFrameworkCore(options => options
            .UseSqlite(
                $"Data Source={path};Default Timeout=30",
                sqlite => sqlite
                    .MigrationsAssembly("ExperimentKit.EntityFrameworkCore.Sqlite")
                    .MigrationsHistoryTable(ExperimentKitDbContext.MigrationsHistoryTableName)
                    .ExecutionStrategy(dependencies => new LostReplyStrategy(dependencies)))
            .AddInterceptors(interceptor));
        services = collection.BuildServiceProvider();
        services.MigrateExperimentKitAsync().GetAwaiter().GetResult();
    }

    private IExperimentStore Store => services.GetRequiredService<IExperimentStore>();

    [Fact]
    public async Task S_EF_2_an_insert_that_committed_before_the_lost_reply_is_a_success()
    {
        interceptor.Lose(1);

        await Store.InsertAsync(StoreSamples.Create("exp-a"), ct);

        Assert.Equal(1, (await Store.GetAsync("exp-a", ct))!.Version);
        Assert.Single(await Store.ListAsync(null, ct));
    }

    [Fact]
    public async Task S_EF_2_an_update_that_committed_before_the_lost_reply_is_a_success()
    {
        await Store.InsertAsync(StoreSamples.Create("exp-a"), ct);
        interceptor.Lose(1);

        await Store.UpdateAsync(StoreSamples.Create("exp-a", version: 2) with { Name = "Changed" }, 1, ct);

        var loaded = (await Store.GetAsync("exp-a", ct))!;
        Assert.Equal(2, loaded.Version);
        Assert.Equal("Changed", loaded.Name);
    }

    [Fact]
    public async Task S_EF_2_a_delete_that_committed_before_the_lost_reply_is_a_success()
    {
        await Store.InsertAsync(StoreSamples.Create("exp-a"), ct);
        interceptor.Lose(1);

        await Store.DeleteAsync("exp-a", 1, ct);

        Assert.Null(await Store.GetAsync("exp-a", ct));
    }

    [Fact]
    public async Task A_real_conflict_is_still_reported_after_a_lost_reply()
    {
        await Store.InsertAsync(StoreSamples.Create("exp-a"), ct);
        await Store.UpdateAsync(StoreSamples.Create("exp-a", version: 2), 1, ct);
        interceptor.Lose(1);

        await Assert.ThrowsAsync<ExperimentConcurrencyException>(
            () => Store.UpdateAsync(StoreSamples.Create("exp-a", version: 2) with { Name = "Late" }, 1, ct));
    }

    public void Dispose()
    {
        services.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var file in new[] { path, path + "-wal", path + "-shm", path + "-journal" })
        {
            File.Delete(file);
        }
    }

    private sealed class LostReplyException : Exception
    {
    }

    private sealed class LostReplyStrategy(ExecutionStrategyDependencies dependencies)
        : ExecutionStrategy(dependencies, 3, TimeSpan.FromMilliseconds(10))
    {
        protected override bool ShouldRetryOn(Exception exception) => exception is LostReplyException;
    }

    /// <summary>Throws a transient error after the commit of a transaction, as a lost reply does.</summary>
    private sealed class LoseCommitReplyInterceptor : DbTransactionInterceptor
    {
        private int remaining;

        public void Lose(int count) => remaining = count;

        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Decrement(ref remaining) >= 0)
            {
                throw new LostReplyException();
            }

            return Task.CompletedTask;
        }
    }
}
