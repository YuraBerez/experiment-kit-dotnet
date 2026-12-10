using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Management;

public class ApplyNowAndPreviewAllTests
{
    [Fact]
    public async Task S_LIFE_14_ApplyNow_increments_the_version_and_changes_nothing_else()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Running);
        var before = await h.Manager.SetForcedVariantAsync(SharedExample.Key, "qa-user-1", "green");
        Assert.Equal(3, before.Version);
        var token = await h.Store.GetChangeTokenAsync(CancellationToken.None);
        h.Time.Advance(TimeSpan.FromMinutes(3));

        var after = await h.Manager.ApplyNowAsync(SharedExample.Key, 3);

        Assert.Equal(4, after.Version);
        Assert.Equal(h.Time.GetUtcNow(), after.UpdatedAt);
        Assert.NotEqual(token, await h.Store.GetChangeTokenAsync(CancellationToken.None));
        Assert.Equal(before with { Version = 4, UpdatedAt = after.UpdatedAt }, after);
        Assert.Equal(after, await h.Store.GetAsync(SharedExample.Key, CancellationToken.None));
        Assert.Equal(1, h.Refresher.Calls - 3);
    }

    [Theory]
    [InlineData(ExperimentStatus.Draft)]
    [InlineData(ExperimentStatus.Paused)]
    public async Task S_LIFE_14_ApplyNow_works_in_Draft_and_Paused(ExperimentStatus status)
    {
        var h = new ManagerHarness();
        var seeded = await h.SeedAsync(status);

        var after = await h.Manager.ApplyNowAsync(SharedExample.Key, seeded.Version);

        Assert.Equal(seeded.Version + 1, after.Version);
        Assert.Equal(status, after.Status);
    }

    [Fact]
    public async Task S_LIFE_14_ApplyNow_rejects_a_stopped_experiment_a_wrong_version_and_an_unknown_key()
    {
        var h = new ManagerHarness();
        var running = await h.SeedAsync(ExperimentStatus.Running);
        await h.SeedAsync(ExperimentStatus.Stopped, "stopped-one");

        await Assert.ThrowsAsync<InvalidExperimentStateException>(() => h.Manager.ApplyNowAsync("stopped-one"));
        await Assert.ThrowsAsync<ExperimentConcurrencyException>(() => h.Manager.ApplyNowAsync(SharedExample.Key, running.Version - 1));
        await Assert.ThrowsAsync<ExperimentNotFoundException>(() => h.Manager.ApplyNowAsync("unknown"));
        await Assert.ThrowsAsync<ArgumentException>(() => h.Manager.ApplyNowAsync(string.Empty));
        Assert.Equal(running.Version, (await h.Store.GetAsync(SharedExample.Key, CancellationToken.None))!.Version);
    }

    [Fact]
    public async Task S_LIFE_15_PreviewAll_gives_every_experiment_that_is_not_stopped_by_key()
    {
        var h = new ManagerHarness();
        await h.Store.InsertAsync(SharedExample.Running() with { Key = "d", Status = ExperimentStatus.Stopped }, CancellationToken.None);
        await h.Store.InsertAsync(
            SharedExample.Running() with
            {
                Key = "c",
                Status = ExperimentStatus.Draft,
                ForcedVariants = new Dictionary<string, string> { ["user-42"] = "green" },
            },
            CancellationToken.None);
        await h.Store.InsertAsync(
            SharedExample.Running() with
            {
                Key = "b",
                Targeting = [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA"])])],
            },
            CancellationToken.None);
        await h.Store.InsertAsync(SharedExample.Running() with { Key = "a", Status = ExperimentStatus.Paused }, CancellationToken.None);

        // A change that goes around the manager: no cache knows about it.
        await h.Store.UpdateAsync(SharedExample.Running() with { Key = "a", Version = 2 }, 1, CancellationToken.None);
        var previews = await h.Manager.PreviewAllAsync(SharedExample.Subject("user-42"));

        Assert.Equal(
            [("a", AssignmentReason.Assigned, "control"), ("b", AssignmentReason.NotTargeted, null), ("c", AssignmentReason.Forced, "green")],
            previews.Select(p => (p.Experiment.Key, p.Assignment.Reason, p.Assignment.VariantKey)));
        Assert.Equal(2, previews[0].Experiment.Version);
        Assert.Equal(BucketHasher.GetBucket(SharedExample.Salt, "a", BucketHasher.AllocationPurpose, "user-42"), previews[0].AllocationBucket);
    }

    [Fact]
    public async Task S_LIFE_15_PreviewAll_sends_no_exposure_and_checks_the_subject()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());

        var previews = await host.ManageAsync(m => m.PreviewAllAsync(SharedExample.Subject("user-42")));

        Assert.Single(previews);
        Assert.Empty(host.Sink.Events);
        await Assert.ThrowsAsync<ArgumentNullException>(() => host.ManageAsync(m => m.PreviewAllAsync(null!)));
        await Assert.ThrowsAsync<ArgumentException>(() => host.ManageAsync(m => m.PreviewAllAsync(SharedExample.Subject(string.Empty))));
    }

    [Fact]
    public async Task S_FRC_8_Forced_variants_through_the_manager_change_the_evaluation()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running() with { Version = 2 });
        await host.EvaluateAsync("qa-user-1");

        var set = await host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "qa-user-1", "green", 2));
        var forced = await host.EvaluateAsync("qa-user-1");

        Assert.Equal(3, set.Version);
        Assert.Equal((AssignmentReason.Forced, "green"), (forced.Reason, forced.VariantKey));

        var removed = await host.ManageAsync(m => m.RemoveForcedVariantAsync(SharedExample.Key, "qa-user-1", 3));
        var normal = await host.EvaluateAsync("qa-user-1");

        Assert.Equal(4, removed.Version);
        Assert.Equal(AssignmentReason.Assigned, normal.Reason);

        var again = await host.ManageAsync(m => m.RemoveForcedVariantAsync(SharedExample.Key, "qa-user-1", 4));
        Assert.Equal(4, again.Version);
        await Assert.ThrowsAsync<ExperimentValidationException>(() =>
            host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "qa-user-1", "purple")));
        await Assert.ThrowsAsync<ExperimentConcurrencyException>(() =>
            host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "qa-user-1", "green", 2)));
    }

    [Fact]
    public async Task S_FRC_8_A_stopped_experiment_rejects_a_forced_variant()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running() with { Status = ExperimentStatus.Stopped });

        await Assert.ThrowsAsync<InvalidExperimentStateException>(() =>
            host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, "qa-user-1", "green")));
    }
}
