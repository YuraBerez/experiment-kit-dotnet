using ExperimentKit.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ExperimentKit.Tests.Management;

public class ChangedHookTests
{
    private static async Task<(KitHost Host, NotifierLog Log)> CreateAsync()
    {
        var log = new NotifierLog();
        var host = KitHost.Create(configure: b =>
        {
            b.Services.AddSingleton(log);
            b.AddAssignmentsChangedNotifier<RecordingNotifier>();
        });
        await host.Store.InsertAsync(SharedExample.Running(), CancellationToken.None);
        await host.EvaluateAsync("user-42");
        return (host, log);
    }

    [Fact]
    public async Task S_CACHE_12_A_forced_variant_change_calls_the_hook_once_after_the_refresh()
    {
        var (host, log) = await CreateAsync();
        await using var _ = host;
        ExperimentAssignment? inside = null;
        log.Inside = async _ => inside = await host.EvaluateAsync("user-42");

        await host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "user-42", "green"));

        var change = Assert.Single(log.Events);
        Assert.Equal(new AssignmentsChangedEvent(SharedExample.Key, 2, AssignmentsChangeKind.ForcedVariantChanged, "user-42"), change);
        Assert.Equal((AssignmentReason.Forced, "green"), (inside?.Reason, inside?.VariantKey));
    }

    [Fact]
    public async Task S_CACHE_12_Each_write_gives_its_kind()
    {
        var (host, log) = await CreateAsync();
        await using var _ = host;

        await host.ManageAsync(m => m.ApplyNowAsync(SharedExample.Key));
        await host.ManageAsync(m => m.PauseAsync(SharedExample.Key));
        await host.ManageAsync(m => m.ReshuffleAsync(SharedExample.Key));
        await host.ManageAsync(m => m.UpdateAsync(SharedExample.Definition()));
        await host.ManageAsync(m => m.RemoveForcedVariantAsync(SharedExample.Key, "nobody"));
        await host.ManageAsync(m => m.StopAsync(SharedExample.Key));
        await host.ManageAsync(m => m.CreateAsync(SharedExample.Definition() with { Key = "other" }));
        await host.ManageAsync(m => m.StartAsync("other"));

        Assert.Equal(
            [
                (AssignmentsChangeKind.AppliedNow, 2),
                (AssignmentsChangeKind.StatusChanged, 3),
                (AssignmentsChangeKind.Reshuffled, 4),
                (AssignmentsChangeKind.Updated, 5),
                (AssignmentsChangeKind.StatusChanged, 6),
                (AssignmentsChangeKind.Created, 1),
                (AssignmentsChangeKind.StatusChanged, 2),
            ],
            log.Events.Select(e => (e.Kind, e.Version)));
        Assert.All(log.Events, e => Assert.Null(e.SubjectId));
    }

    [Fact]
    public async Task S_CACHE_12_Deleting_a_draft_gives_Deleted()
    {
        var (host, log) = await CreateAsync();
        await using var _ = host;
        await host.ManageAsync(m => m.CreateAsync(SharedExample.Definition() with { Key = "draft-one" }));

        await host.ManageAsync(async m =>
        {
            await m.DeleteDraftAsync("draft-one");
            return 0;
        });

        Assert.Equal(new AssignmentsChangedEvent("draft-one", 1, AssignmentsChangeKind.Deleted, null), log.Events[^1]);
    }

    [Fact]
    public async Task S_CACHE_12_A_failed_write_does_not_call_the_hook()
    {
        var (host, log) = await CreateAsync();
        await using var _ = host;

        await Assert.ThrowsAsync<ExperimentConcurrencyException>(() => host.ManageAsync(m => m.ApplyNowAsync(SharedExample.Key, 7)));
        await Assert.ThrowsAsync<ExperimentValidationException>(() =>
            host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "user-42", "purple")));

        Assert.Empty(log.Events);
    }

    [Fact]
    public async Task S_CACHE_12_A_hook_that_throws_does_not_change_the_write()
    {
        var (host, log) = await CreateAsync();
        await using var _ = host;
        log.Throw = true;

        var saved = await host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "user-42", "green"));

        Assert.Equal(2, saved.Version);
        Assert.Single(log.Events);
        Assert.True(host.Logs.Has(LogLevel.Warning, 7006));
        Assert.Equal(AssignmentReason.Forced, (await host.EvaluateAsync("user-42")).Reason);
    }

    [Fact]
    public async Task S_CACHE_12_Without_a_notifier_the_writes_work()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());

        var saved = await host.ManageAsync(m => m.ApplyNowAsync(SharedExample.Key));

        Assert.Equal(2, saved.Version);
        Assert.Null(host.Provider.CreateScope().ServiceProvider.GetService<IAssignmentsChangedNotifier>());
    }
}
