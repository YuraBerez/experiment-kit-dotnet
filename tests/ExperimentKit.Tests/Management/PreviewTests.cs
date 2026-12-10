using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Management;

public class PreviewTests
{
    [Fact]
    public async Task S_LIFE_13_Preview_reads_the_store_and_gives_the_buckets()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Running);
        var subject = SharedExample.Subject("user-42") with { Country = "UA" };
        Assert.Equal(AssignmentReason.Assigned, (await h.Manager.PreviewAsync(SharedExample.Key, subject)).Assignment.Reason);

        // A change that goes around the manager, so no cache of this process knows about it.
        var stored = (await h.Store.GetAsync(SharedExample.Key, CancellationToken.None))!;
        await h.Store.UpdateAsync(
            stored with
            {
                Version = stored.Version + 1,
                Targeting = [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["DE"])])],
            },
            stored.Version,
            CancellationToken.None);
        var preview = await h.Manager.PreviewAsync(SharedExample.Key, subject);

        Assert.Equal(AssignmentReason.NotTargeted, preview.Assignment.Reason);
        Assert.Equal(1238, preview.AllocationBucket);
        Assert.Equal(1106, preview.VariantBucket);
    }

    [Fact]
    public async Task S_LIFE_13_Preview_of_the_shared_example_gives_control_and_the_exposure_free_assignment()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Running);

        var preview = await h.Manager.PreviewAsync(SharedExample.Key, SharedExample.Subject("user-42"));

        Assert.Equal("control", preview.Assignment.VariantKey);
        Assert.Equal("""{"color":"blue"}""", preview.Assignment.Payload);
        Assert.Equal("checkout-button-color:1:control:user-42", preview.Assignment.DeduplicationKey);
        Assert.Equal(1238, preview.AllocationBucket);
        Assert.Equal(1106, preview.VariantBucket);
    }

    [Fact]
    public async Task Preview_of_a_stopped_experiment_gives_NotFound_and_a_bad_subject_gives_an_argument_error()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Stopped);

        var preview = await h.Manager.PreviewAsync(SharedExample.Key, SharedExample.Subject("user-42"));

        Assert.Equal(AssignmentReason.NotFound, preview.Assignment.Reason);
        await Assert.ThrowsAsync<ArgumentException>(() => h.Manager.PreviewAsync(SharedExample.Key, SharedExample.Subject(string.Empty)));
        await Assert.ThrowsAsync<ArgumentNullException>(() => h.Manager.PreviewAsync(SharedExample.Key, null!));
    }

    [Fact]
    public async Task Estimate_gives_the_moved_share_of_a_weight_change_and_saves_nothing()
    {
        var h = new ManagerHarness();
        var running = await h.SeedAsync(ExperimentStatus.Running);
        var proposed = SharedExample.Definition() with
        {
            Variants = [new Variant("control", 2000, """{"color":"blue"}"""), new Variant("green", 8000, """{"color":"green"}""")],
        };

        var estimate = h.Manager.EstimateReassignment(running, proposed);

        Assert.Equal(0.3m, estimate.MovedShare);
        Assert.Equal(0m, estimate.LeavingShare);
        Assert.Equal(running, await h.Manager.GetAsync(SharedExample.Key));
    }

    [Fact]
    public async Task Estimate_with_an_invalid_definition_gives_a_validation_error()
    {
        var h = new ManagerHarness();
        var running = await h.SeedAsync(ExperimentStatus.Running);

        Assert.Throws<ExperimentValidationException>(
            () => h.Manager.EstimateReassignment(running, SharedExample.Definition() with { TrafficBasisPoints = -1 }));
        Assert.Throws<ArgumentNullException>(() => h.Manager.EstimateReassignment(null!, SharedExample.Definition()));
        Assert.Throws<ArgumentNullException>(() => h.Manager.EstimateReassignment(running, null!));
    }
}
