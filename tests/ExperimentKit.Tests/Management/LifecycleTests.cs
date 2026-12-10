using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Management;

public class LifecycleTests
{
    private static readonly TimeSpan step = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task S_LIFE_1_Start_gives_running_with_the_start_time_and_a_new_version()
    {
        var h = new ManagerHarness();
        var draft = await h.SeedAsync(ExperimentStatus.Draft);
        h.Time.Advance(step);

        var started = await h.Manager.StartAsync(SharedExample.Key);

        Assert.Equal(ExperimentStatus.Running, started.Status);
        Assert.Equal(h.Time.GetUtcNow(), started.StartedAt);
        Assert.Equal(h.Time.GetUtcNow(), started.UpdatedAt);
        Assert.Equal(draft.Version + 1, started.Version);
        Assert.Equal(started, await h.Manager.GetAsync(SharedExample.Key));
    }

    [Fact]
    public async Task S_LIFE_2_Pause_then_resume_gives_running_and_keeps_StartedAt()
    {
        var h = new ManagerHarness();
        var running = await h.SeedAsync(ExperimentStatus.Running);
        h.Time.Advance(step);

        var paused = await h.Manager.PauseAsync(SharedExample.Key);
        h.Time.Advance(step);
        var resumed = await h.Manager.ResumeAsync(SharedExample.Key);

        Assert.Equal(ExperimentStatus.Paused, paused.Status);
        Assert.Equal(ExperimentStatus.Running, resumed.Status);
        Assert.Equal(running.StartedAt, resumed.StartedAt);
        Assert.Equal(running.Version + 2, resumed.Version);
    }

    [Fact]
    public async Task Stop_sets_StoppedAt()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Paused);
        h.Time.Advance(step);

        var stopped = await h.Manager.StopAsync(SharedExample.Key);

        Assert.Equal(ExperimentStatus.Stopped, stopped.Status);
        Assert.Equal(h.Time.GetUtcNow(), stopped.StoppedAt);
        Assert.NotNull(stopped.StartedAt);
    }

    [Fact]
    public async Task S_LIFE_3_Start_of_a_stopped_experiment_gives_an_invalid_state_error_and_changes_nothing()
    {
        var h = new ManagerHarness();
        var stopped = await h.SeedAsync(ExperimentStatus.Stopped);

        var error = await Assert.ThrowsAsync<InvalidExperimentStateException>(() => h.Manager.StartAsync(SharedExample.Key));

        Assert.Equal(ExperimentStatus.Stopped, error.Status);
        Assert.Equal("start", error.Operation);
        Assert.Equal(stopped, await h.Manager.GetAsync(SharedExample.Key));
    }

    [Fact]
    public async Task S_LIFE_4_Delete_of_a_running_experiment_gives_an_invalid_state_error()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Running);

        await Assert.ThrowsAsync<InvalidExperimentStateException>(() => h.Manager.DeleteDraftAsync(SharedExample.Key));

        Assert.NotNull(await h.Manager.GetAsync(SharedExample.Key));
    }

    public static TheoryData<ExperimentStatus, string, bool> TransitionTable()
    {
        var data = new TheoryData<ExperimentStatus, string, bool>();
        foreach (var status in Enum.GetValues<ExperimentStatus>())
        {
            data.Add(status, "start", status == ExperimentStatus.Draft);
            data.Add(status, "pause", status == ExperimentStatus.Running);
            data.Add(status, "resume", status == ExperimentStatus.Paused);
            data.Add(status, "stop", status is ExperimentStatus.Running or ExperimentStatus.Paused);
            data.Add(status, "delete", status == ExperimentStatus.Draft);
        }

        return data;
    }

    private static ExperimentStatus ResultingStatus(string operation) => operation switch
    {
        "start" or "resume" => ExperimentStatus.Running,
        "pause" => ExperimentStatus.Paused,
        _ => ExperimentStatus.Stopped,
    };

    [Theory]
    [MemberData(nameof(TransitionTable))]
    public async Task S_LIFE_10_Only_the_permitted_pairs_succeed(ExperimentStatus status, string operation, bool permitted)
    {
        var h = new ManagerHarness();
        await h.SeedAsync(status);

        var run = operation switch
        {
            "start" => () => h.Manager.StartAsync(SharedExample.Key),
            "pause" => () => h.Manager.PauseAsync(SharedExample.Key),
            "resume" => () => h.Manager.ResumeAsync(SharedExample.Key),
            "stop" => () => h.Manager.StopAsync(SharedExample.Key),
            _ => (Func<Task>)(() => h.Manager.DeleteDraftAsync(SharedExample.Key)),
        };

        if (permitted)
        {
            await run();
            var after = await h.Manager.GetAsync(SharedExample.Key);
            if (operation == "delete")
            {
                Assert.Null(after);
            }
            else
            {
                Assert.Equal(ResultingStatus(operation), after?.Status);
            }
        }
        else
        {
            await Assert.ThrowsAsync<InvalidExperimentStateException>(run);
        }
    }

    [Fact]
    public async Task S_LIFE_11_List_filters_by_status()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Draft, "exp-draft");
        await h.SeedAsync(ExperimentStatus.Running, "exp-running");
        await h.SeedAsync(ExperimentStatus.Stopped, "exp-stopped");

        var running = await h.Manager.ListAsync(ExperimentStatus.Running);
        var all = await h.Manager.ListAsync();

        Assert.Equal("exp-running", Assert.Single(running).Key);
        Assert.Equal(3, all.Count);
    }

    [Fact]
    public async Task S_LIFE_12_Operations_on_an_unknown_key_give_a_not_found_error()
    {
        var h = new ManagerHarness();

        await Assert.ThrowsAsync<ExperimentNotFoundException>(
            () => h.Manager.UpdateAsync(SharedExample.Definition() with { Key = "unknown" }));
        await Assert.ThrowsAsync<ExperimentNotFoundException>(() => h.Manager.StartAsync("unknown"));
        await Assert.ThrowsAsync<ExperimentNotFoundException>(() => h.Manager.PauseAsync("unknown"));
        await Assert.ThrowsAsync<ExperimentNotFoundException>(() => h.Manager.ResumeAsync("unknown"));
        await Assert.ThrowsAsync<ExperimentNotFoundException>(() => h.Manager.StopAsync("unknown"));
        await Assert.ThrowsAsync<ExperimentNotFoundException>(() => h.Manager.DeleteDraftAsync("unknown"));
        await Assert.ThrowsAsync<ExperimentNotFoundException>(() => h.Manager.SetForcedVariantAsync("unknown", "qa-user-1", "green"));
        await Assert.ThrowsAsync<ExperimentNotFoundException>(() => h.Manager.RemoveForcedVariantAsync("unknown", "qa-user-1"));
        await Assert.ThrowsAsync<ExperimentNotFoundException>(() => h.Manager.ReshuffleAsync("unknown"));
        await Assert.ThrowsAsync<ExperimentNotFoundException>(() => h.Manager.PreviewAsync("unknown", SharedExample.Subject("user-42")));
        Assert.Null(await h.Manager.GetAsync("unknown"));
    }

    [Fact]
    public async Task S_LIFE_9_The_key_of_a_deleted_draft_can_be_used_again()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Draft, "onboarding-flow");

        await h.Manager.DeleteDraftAsync("onboarding-flow");
        var again = await h.Manager.CreateAsync(SharedExample.Definition() with { Key = "onboarding-flow" });

        Assert.Equal(1, again.Version);
    }

    [Fact]
    public async Task S_LIFE_9_The_key_of_a_stopped_experiment_cannot_be_used_again()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Stopped, "onboarding-flow");

        await Assert.ThrowsAsync<DuplicateExperimentKeyException>(
            () => h.Manager.CreateAsync(SharedExample.Definition() with { Key = "onboarding-flow" }));
    }

    [Fact]
    public async Task A_lifecycle_operation_with_a_wrong_expected_version_gives_a_concurrency_error()
    {
        var h = new ManagerHarness();
        var draft = await h.SeedAsync(ExperimentStatus.Draft);

        var error = await Assert.ThrowsAsync<ExperimentConcurrencyException>(
            () => h.Manager.StartAsync(SharedExample.Key, draft.Version + 1));

        Assert.Equal(draft.Version + 1, error.ExpectedVersion);
        Assert.Equal(ExperimentStatus.Draft, (await h.Manager.GetAsync(SharedExample.Key))!.Status);
        await Assert.ThrowsAsync<ExperimentConcurrencyException>(() => h.Manager.DeleteDraftAsync(SharedExample.Key, 99));
        await h.Manager.StartAsync(SharedExample.Key, draft.Version);
    }

    [Fact]
    public async Task S_LIFE_8_Two_updates_with_the_same_expected_version_save_the_first_only()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Draft);
        await h.Manager.UpdateAsync(SharedExample.Definition() with { Name = "Second" });
        var third = await h.Manager.UpdateAsync(SharedExample.Definition() with { Name = "Third" });
        Assert.Equal(3, third.Version);

        var first = await h.Manager.UpdateAsync(SharedExample.Definition() with { Name = "First operator" }, 3);
        var error = await Assert.ThrowsAsync<ExperimentConcurrencyException>(
            () => h.Manager.UpdateAsync(SharedExample.Definition() with { Name = "Second operator" }, 3));

        Assert.Equal(4, first.Version);
        Assert.Equal(3, error.ExpectedVersion);
        Assert.Equal("First operator", (await h.Manager.GetAsync(SharedExample.Key))!.Name);
    }

    [Fact]
    public async Task Racing_updates_through_the_store_save_one_and_reject_the_other()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Draft);
        var stale = (await h.Manager.GetAsync(SharedExample.Key))!;
        await h.Manager.UpdateAsync(SharedExample.Definition() with { Name = "Winner" });

        // The store checks the version again, so a write that passed the manager check still fails.
        await Assert.ThrowsAsync<ExperimentConcurrencyException>(
            () => h.Store.UpdateAsync(stale with { Name = "Late" }, stale.Version, CancellationToken.None));
    }
}
