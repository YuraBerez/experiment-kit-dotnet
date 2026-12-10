using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Model;

public class ModelTests
{
    [Fact]
    public void Targeting_types_compare_by_value()
    {
        var a = new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA", "PL"])]);
        var b = new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA", "PL"])]);
        var c = new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["PL", "UA"])]);

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, c);
        Assert.NotEqual(a.Conditions[0], new TargetingCondition("country", TargetingOperator.NotIn, ["UA", "PL"]));
        Assert.NotEqual(a.Conditions[0], new TargetingCondition("platform", TargetingOperator.In, ["UA", "PL"]));
        Assert.False(a.Equals(null));
        Assert.False(a.Conditions[0].Equals(null));
    }

    [Fact]
    public void Experiment_defaults()
    {
        var experiment = SharedExample.Running();

        Assert.Empty(experiment.Targeting);
        Assert.Empty(experiment.ForcedVariants);
        Assert.Equal(1, experiment.Version);
        Assert.Null(experiment.StartedAt);
        Assert.Empty(new ExperimentSubject("u").Attributes);
        Assert.Empty(SharedExample.Definition().ForcedVariants);
    }

    [Fact]
    public void Assignment_in_experiment_follows_the_variant()
    {
        Assert.True(new ExperimentAssignment("k", "v", null, AssignmentReason.Assigned, "k:1:v:u").InExperiment);
        Assert.False(new ExperimentAssignment("k", null, null, AssignmentReason.NotFound, null).InExperiment);
    }
}
