using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Assignment;

public class ForcedVariantAssignmentTests
{
    private static readonly Dictionary<string, string> forcedGreen = new() { ["qa-user-1"] = "green" };

    // S-FRC-1
    [Fact]
    public void S_FRC_1_forced_variant_applies_in_draft()
    {
        var experiment = SharedExample.Running() with { Status = ExperimentStatus.Draft, ForcedVariants = forcedGreen };

        var assignment = ExperimentAssigner.Assign(experiment, new ExperimentSubject("qa-user-1"));

        Assert.Equal("green", assignment.VariantKey);
        Assert.Equal(AssignmentReason.Forced, assignment.Reason);
        Assert.Equal("""{"color":"green"}""", assignment.Payload);
        Assert.Equal("checkout-button-color:1:green:qa-user-1", assignment.DeduplicationKey);
    }

    // S-FRC-2
    [Fact]
    public void S_FRC_2_forced_variant_ignores_targeting_and_traffic()
    {
        var experiment = SharedExample.Running(traffic: 0) with
        {
            Targeting = [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA"])])],
            ForcedVariants = new Dictionary<string, string> { ["qa-user-1"] = "control" },
        };

        var assignment = ExperimentAssigner.Assign(experiment, new ExperimentSubject("qa-user-1") { Country = "DE" });

        Assert.Equal("control", assignment.VariantKey);
        Assert.Equal(AssignmentReason.Forced, assignment.Reason);
    }

    // S-FRC-7
    [Fact]
    public void S_FRC_7_forced_variant_applies_in_paused_and_others_get_not_running()
    {
        var experiment = SharedExample.Running() with { Status = ExperimentStatus.Paused, ForcedVariants = forcedGreen };

        var forced = ExperimentAssigner.Assign(experiment, new ExperimentSubject("qa-user-1"));
        Assert.Equal("green", forced.VariantKey);
        Assert.Equal(AssignmentReason.Forced, forced.Reason);

        var other = ExperimentAssigner.Assign(experiment, new ExperimentSubject("user-42"));
        Assert.Equal(AssignmentReason.NotRunning, other.Reason);
        Assert.Null(other.VariantKey);
    }
}
