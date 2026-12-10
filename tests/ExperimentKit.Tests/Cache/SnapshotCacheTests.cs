using ExperimentKit.Tests.Fixtures;
using Microsoft.Extensions.Logging;

namespace ExperimentKit.Tests.Cache;

public class SnapshotCacheTests
{
    private static readonly Dictionary<string, string> greenForUser42 = new() { ["user-42"] = "green" };

    private static async Task ChangeAroundTheCacheAsync(ScriptedStore store, Func<Experiment, Experiment> change)
    {
        var stored = (await store.GetAsync(SharedExample.Key, CancellationToken.None))!;
        await store.UpdateAsync(change(stored) with { Version = stored.Version + 1 }, stored.Version, CancellationToken.None);
    }

    [Fact]
    public async Task S_CACHE_1_Evaluations_in_the_interval_read_the_store_once()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());

        for (var i = 0; i < 1000; i++)
        {
            await host.EvaluateAsync($"user-{i}");
            host.Time.Advance(TimeSpan.FromMilliseconds(9));
        }

        Assert.Equal(1, host.Store.TokenReads);
        Assert.Equal(1, host.Store.ListReads);
    }

    [Fact]
    public async Task S_CACHE_2_An_old_snapshot_is_used_while_the_background_check_loads_the_new_one()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");
        await ChangeAroundTheCacheAsync(host.Store, e => e with { ForcedVariants = greenForUser42 });
        host.Time.Advance(TimeSpan.FromSeconds(10));

        var during = await host.EvaluateAsync("user-42");
        await host.Cache.WhenIdleAsync();
        var after = await host.EvaluateAsync("user-42");

        Assert.Equal(AssignmentReason.Assigned, during.Reason);
        Assert.Equal((AssignmentReason.Forced, "green"), (after.Reason, after.VariantKey));
        Assert.True(host.Logs.Has(LogLevel.Information, 7005));
    }

    [Fact]
    public async Task S_CACHE_3_The_same_token_does_not_load_again()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");
        host.Time.Advance(TimeSpan.FromSeconds(10));

        await host.EvaluateAsync("user-42");
        await host.Cache.WhenIdleAsync();

        Assert.Equal(2, host.Store.TokenReads);
        Assert.Equal(1, host.Store.ListReads);
    }

    [Fact]
    public async Task S_CACHE_4_A_failing_token_check_keeps_the_snapshot_and_logs_7002()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");
        host.Store.FailToken = true;
        host.Time.Advance(TimeSpan.FromSeconds(10));

        await host.EvaluateAsync("user-42");
        await host.Cache.WhenIdleAsync();

        Assert.Equal(AssignmentReason.Assigned, (await host.EvaluateAsync("user-42")).Reason);
        Assert.True(host.Logs.Has(LogLevel.Warning, 7002));
        Assert.Equal(2, host.Store.TokenReads);
    }

    [Fact]
    public async Task S_CACHE_4_A_failing_load_keeps_the_snapshot_and_logs_7003()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");
        await ChangeAroundTheCacheAsync(host.Store, e => e with { ForcedVariants = greenForUser42 });
        host.Store.FailList = true;
        host.Time.Advance(TimeSpan.FromSeconds(10));

        await host.EvaluateAsync("user-42");
        await host.Cache.WhenIdleAsync();

        Assert.Equal(AssignmentReason.Assigned, (await host.EvaluateAsync("user-42")).Reason);
        Assert.True(host.Logs.Has(LogLevel.Warning, 7003));
    }

    [Fact]
    public async Task S_CACHE_5_Parallel_evaluations_on_an_old_snapshot_start_one_check()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");
        await ChangeAroundTheCacheAsync(host.Store, e => e with { ForcedVariants = greenForUser42 });
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Store.ListGate = gate;
        host.Time.Advance(TimeSpan.FromSeconds(10));

        var results = await Task.WhenAll(Enumerable.Range(0, 50).Select(i => Task.Run(() => host.EvaluateAsync($"user-{i}"))));
        gate.SetResult();
        await host.Cache.WhenIdleAsync();

        Assert.Equal(50, results.Length);
        Assert.Equal(2, host.Store.TokenReads);
        Assert.Equal(2, host.Store.ListReads);
    }

    [Fact]
    public async Task S_CACHE_5_Parallel_first_evaluations_share_one_load()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Store.ListGate = gate;

        var pending = Enumerable.Range(0, 50).Select(i => Task.Run(() => host.EvaluateAsync($"user-{i}"))).ToList();
        await Task.Delay(50);
        gate.SetResult();
        var results = await Task.WhenAll(pending);

        Assert.All(results, r => Assert.True(r.InExperiment));
        Assert.Equal(1, host.Store.ListReads);
    }

    [Fact]
    public async Task S_CACHE_6_A_manager_change_is_used_by_the_next_evaluation_at_once()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");

        await host.ManageAsync(m => m.UpdateAsync(SharedExample.Definition() with
        {
            Targeting = [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA"])])],
        }));

        Assert.Equal(AssignmentReason.NotTargeted, (await host.EvaluateAsync("user-42")).Reason);
    }

    [Fact]
    public async Task S_CACHE_7_Another_process_uses_new_weights_after_the_interval_and_not_before()
    {
        var shared = new InMemoryExperimentStore([SharedExample.Running()]);
        var time = new FakeTimeProvider(KitHost.Start);
        await using var first = KitHost.Create(shared, time: time);
        await using var second = KitHost.Create(shared, time: time);
        Assert.Equal("control", (await second.EvaluateAsync("user-42")).VariantKey);

        await first.ManageAsync(m => m.UpdateAsync(SharedExample.Definition() with
        {
            Variants = [new Variant("control", 1000), new Variant("green", 9000)],
        }));

        Assert.Equal("green", (await first.EvaluateAsync("user-42")).VariantKey);
        time.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal("control", (await second.EvaluateAsync("user-42")).VariantKey);
        await second.Cache.WhenIdleAsync();
        Assert.Equal("control", (await second.EvaluateAsync("user-42")).VariantKey);

        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("control", (await second.EvaluateAsync("user-42")).VariantKey);
        await second.Cache.WhenIdleAsync();
        Assert.Equal("green", (await second.EvaluateAsync("user-42")).VariantKey);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1)]
    public async Task S_CACHE_10_Another_process_has_the_change_within_the_maximum_delay(int intervalSeconds)
    {
        var interval = TimeSpan.FromSeconds(intervalSeconds);
        var shared = new InMemoryExperimentStore([SharedExample.Running()]);
        var time = new FakeTimeProvider(KitHost.Start);
        await using var first = KitHost.Create(shared, interval, time: time);
        await using var second = KitHost.Create(shared, interval, time: time);
        await first.EvaluateAsync("user-42");
        await second.EvaluateAsync("user-42");
        var g1 = TimeSpan.FromMilliseconds(300);
        var load = TimeSpan.FromMilliseconds(200);
        var g2 = TimeSpan.FromMilliseconds(100);
        second.Store.OnTokenRead = () => time.Advance(load);

        await first.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "user-42", "green"));
        var writtenAt = time.GetUtcNow();
        time.Advance(interval - TimeSpan.FromSeconds(1) + TimeSpan.FromMilliseconds(999));
        Assert.Equal(AssignmentReason.Assigned, (await second.EvaluateAsync("user-42")).Reason);

        time.Advance(TimeSpan.FromMilliseconds(1) + g1);
        Assert.Equal(AssignmentReason.Assigned, (await second.EvaluateAsync("user-42")).Reason);
        await second.Cache.WhenIdleAsync();
        time.Advance(g2);
        var after = await second.EvaluateAsync("user-42");

        Assert.Equal((AssignmentReason.Forced, "green"), (after.Reason, after.VariantKey));
        Assert.True(time.GetUtcNow() - writtenAt <= interval + g1 + load + g2);
    }

    [Fact]
    public async Task S_CACHE_8_An_interval_below_one_second_fails_at_start_and_one_second_is_accepted()
    {
        await using var ok = KitHost.Create(interval: TimeSpan.FromSeconds(1));
        Assert.NotNull(ok.Evaluator);

        await using var bad = KitHost.Create(interval: TimeSpan.FromMilliseconds(999));
        Assert.Throws<Microsoft.Extensions.Options.OptionsValidationException>(() => bad.Evaluator);
    }

    [Fact]
    public async Task S_CACHE_9_A_manager_write_refreshes_the_snapshot_once_without_a_clock_move()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");
        var reads = (host.Store.TokenReads, host.Store.ListReads);

        await host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "user-42", "green"));
        var first = await host.EvaluateAsync("user-42");
        var second = await host.EvaluateAsync("user-42");

        Assert.Equal((AssignmentReason.Forced, "green"), (first.Reason, first.VariantKey));
        Assert.Equal((AssignmentReason.Forced, "green"), (second.Reason, second.VariantKey));
        Assert.Equal((reads.TokenReads + 1, reads.ListReads + 1), (host.Store.TokenReads, host.Store.ListReads));
    }

    [Fact]
    public async Task S_CACHE_9_ApplyNow_refreshes_the_snapshot_once()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");
        await ChangeAroundTheCacheAsync(host.Store, e => e with { ForcedVariants = greenForUser42 });
        var reads = (host.Store.TokenReads, host.Store.ListReads);

        await host.ManageAsync(m => m.ApplyNowAsync(SharedExample.Key));
        var after = await host.EvaluateAsync("user-42");

        Assert.Equal((AssignmentReason.Forced, "green"), (after.Reason, after.VariantKey));
        Assert.Equal((reads.TokenReads + 1, reads.ListReads + 1), (host.Store.TokenReads, host.Store.ListReads));
    }

    [Fact]
    public async Task S_CACHE_11_RefreshAsync_brings_another_process_up_to_date_at_once()
    {
        var shared = new InMemoryExperimentStore([SharedExample.Running()]);
        var time = new FakeTimeProvider(KitHost.Start);
        await using var first = KitHost.Create(shared, time: time);
        await using var second = KitHost.Create(shared, time: time);
        await second.EvaluateAsync("user-42");
        await first.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "user-42", "green"));
        time.Advance(TimeSpan.FromSeconds(1));

        var refreshed = await second.Refresher.RefreshAsync();
        var after = await second.EvaluateAsync("user-42");

        Assert.True(refreshed);
        Assert.Equal((AssignmentReason.Forced, "green"), (after.Reason, after.VariantKey));
    }

    [Fact]
    public async Task S_CACHE_11_A_failing_refresh_gives_false_keeps_the_snapshot_and_logs_7002_or_7003()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");
        await ChangeAroundTheCacheAsync(host.Store, e => e with { ForcedVariants = greenForUser42 });

        host.Store.FailToken = true;
        Assert.False(await host.Refresher.RefreshAsync());
        Assert.True(host.Logs.Has(LogLevel.Warning, 7002));

        host.Store.FailToken = false;
        host.Store.FailList = true;
        Assert.False(await host.Refresher.RefreshAsync());
        Assert.True(host.Logs.Has(LogLevel.Warning, 7003));

        Assert.Equal(AssignmentReason.Assigned, (await host.EvaluateAsync("user-42")).Reason);
    }

    [Fact]
    public async Task RefreshAsync_without_a_snapshot_loads_the_first_one()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());

        Assert.True(await host.Refresher.RefreshAsync());
        await host.EvaluateAsync("user-42");

        Assert.Equal(1, host.Store.ListReads);
    }

    [Fact]
    public async Task S_CACHE_13_A_refresh_during_a_check_waits_and_runs_one_more_check()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");
        await ChangeAroundTheCacheAsync(host.Store, e => e with { TrafficBasisPoints = 9000 });
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.Store.ListGate = gate;
        var reads = host.Store.TokenReads;

        var running = host.Refresher.RefreshAsync();
        Assert.False(running.IsCompleted);
        await ChangeAroundTheCacheAsync(host.Store, e => e with { ForcedVariants = greenForUser42 });
        var waiting = Enumerable.Range(0, 50).Select(_ => host.Refresher.RefreshAsync()).ToList();
        host.Store.ListGate = null;
        gate.SetResult();

        Assert.True(await running);
        Assert.All(await Task.WhenAll(waiting), Assert.True);
        Assert.Equal(reads + 2, host.Store.TokenReads);
        var after = await host.EvaluateAsync("user-42");
        Assert.Equal((AssignmentReason.Forced, "green"), (after.Reason, after.VariantKey));
    }

    [Fact]
    public async Task S_CACHE_14_A_failed_refresh_after_a_write_makes_the_next_evaluation_check_at_once()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");
        host.Store.FailToken = true;

        var saved = await host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "user-42", "green"));

        Assert.Equal(2, saved.Version);
        Assert.True(host.Logs.Has(LogLevel.Warning, 7002));
        host.Store.FailToken = false;
        Assert.Equal(AssignmentReason.Assigned, (await host.EvaluateAsync("user-42")).Reason);
        await host.Cache.WhenIdleAsync();
        var after = await host.EvaluateAsync("user-42");
        Assert.Equal((AssignmentReason.Forced, "green"), (after.Reason, after.VariantKey));
    }

    [Fact]
    public async Task S_CACHE_14_A_failed_load_after_a_write_logs_7003_and_the_next_evaluation_checks_at_once()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");
        host.Store.FailList = true;

        await host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "user-42", "green"));

        Assert.True(host.Logs.Has(LogLevel.Warning, 7003));
        host.Store.FailList = false;
        await host.EvaluateAsync("user-42");
        await host.Cache.WhenIdleAsync();
        Assert.Equal(AssignmentReason.Forced, (await host.EvaluateAsync("user-42")).Reason);
    }
}
