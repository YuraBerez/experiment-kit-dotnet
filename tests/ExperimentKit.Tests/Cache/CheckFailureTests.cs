using ExperimentKit.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ExperimentKit.Tests.Cache;

/// <summary>
/// A check that throws anywhere completes and frees the cache, so no evaluation and no refresh
/// waits forever (spec R-35, R-45, R-51).
/// </summary>
public class CheckFailureTests
{
    private static readonly TimeSpan noHang = TimeSpan.FromSeconds(10);

    public static TheoryData<string> IncorrectLists => ["null list", "null key", "duplicate key"];

    private static IReadOnlyList<Experiment>? Incorrect(string kind) => kind switch
    {
        "null list" => null,
        "null key" => [SharedExample.Running() with { Key = null! }],
        _ => [SharedExample.Running(), SharedExample.Running()],
    };

    [Theory]
    [MemberData(nameof(IncorrectLists))]
    public async Task An_incorrect_first_load_gives_Unavailable_7004_and_frees_the_cache(string kind)
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        host.Store.ListOverride = () => Incorrect(kind);

        var assignment = await host.EvaluateAsync("user-42").WaitAsync(noHang);

        Assert.Equal(AssignmentReason.Unavailable, assignment.Reason);
        Assert.True(host.Logs.Has(LogLevel.Error, 7004));
        host.Store.ListOverride = null;
        Assert.True(await host.Refresher.RefreshAsync().WaitAsync(noHang));
        Assert.Equal(AssignmentReason.Assigned, (await host.EvaluateAsync("user-42").WaitAsync(noHang)).Reason);
    }

    [Theory]
    [MemberData(nameof(IncorrectLists))]
    public async Task An_incorrect_load_after_a_write_keeps_the_write_logs_7003_and_frees_the_cache(string kind)
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");
        host.Store.ListOverride = () => Incorrect(kind);

        var saved = await host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "user-42", "green")).WaitAsync(noHang);

        Assert.Equal(2, saved.Version);
        Assert.True(host.Logs.Has(LogLevel.Warning, 7003));
        host.Store.ListOverride = null;
        Assert.Equal(AssignmentReason.Assigned, (await host.EvaluateAsync("user-42").WaitAsync(noHang)).Reason);
        await host.Cache.WhenIdleAsync().WaitAsync(noHang);
        Assert.Equal(AssignmentReason.Forced, (await host.EvaluateAsync("user-42").WaitAsync(noHang)).Reason);
    }

    [Fact]
    public async Task A_null_change_token_is_a_failed_token_check()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        await host.EvaluateAsync("user-42");
        host.Store.NullToken = true;

        Assert.False(await host.Refresher.RefreshAsync().WaitAsync(noHang));
        Assert.True(host.Logs.Has(LogLevel.Warning, 7002));
    }

    [Fact]
    public async Task A_scope_that_throws_on_disposal_does_not_hang_an_evaluation_or_a_refresh()
    {
        var shared = new InMemoryExperimentStore([SharedExample.Running()]);
        await using var host = KitHost.Create(configure: b =>
        {
            b.Services.RemoveAll<IExperimentStore>();
            b.Services.AddScoped<IExperimentStore>(_ => new DisposeFailingStore(shared));
        });

        await host.EvaluateAsync("user-42").WaitAsync(noHang);
        await host.Refresher.RefreshAsync().WaitAsync(noHang);
        await host.Cache.WhenIdleAsync().WaitAsync(noHang);

        Assert.True(host.Logs.Has(LogLevel.Warning, 7003));
    }

    [Fact]
    public async Task A_failed_refresh_after_a_write_without_a_snapshot_logs_7002_and_loads_at_the_next_evaluation()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        host.Store.FailToken = true;

        await host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "user-42", "green"));

        Assert.True(host.Logs.Has(LogLevel.Warning, 7002));
        Assert.False(host.Logs.Has(LogLevel.Error, 7004));
        host.Store.FailToken = false;
        var after = await host.EvaluateAsync("user-42");
        Assert.Equal((AssignmentReason.Forced, "green"), (after.Reason, after.VariantKey));
    }

    [Fact]
    public async Task A_failed_load_in_a_refresh_after_a_write_without_a_snapshot_logs_7003()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        host.Store.FailList = true;

        await host.ManageAsync(m => m.ApplyNowAsync(SharedExample.Key));

        Assert.True(host.Logs.Has(LogLevel.Warning, 7003));
        Assert.False(host.Logs.Has(LogLevel.Error, 7004));
    }
}
