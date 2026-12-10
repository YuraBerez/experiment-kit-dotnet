using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Assignment;

public class ReassignmentEstimatorTests
{
    // S-ASN-13
    [Fact]
    public void S_ASN_13_two_variants_moved_share_is_exact()
    {
        var estimate = ReassignmentEstimator.Estimate(SharedExample.Running(), SharedExample.Running(2000, 8000));

        Assert.Equal(0.3000m, estimate.MovedShare);
        Assert.Equal(0m, estimate.LeavingShare);
        Assert.Equal(0m, estimate.EnteringShare);
        Assert.False(estimate.TargetingChanged);
    }

    // S-ASN-14
    [Fact]
    public void S_ASN_14_three_variants_moved_share_is_exact_and_matches_measurement()
    {
        var before = SharedExample.WithWeights(3334, 3333, 3333);
        var after = SharedExample.WithWeights(2000, 4000, 4000);

        var estimate = ReassignmentEstimator.Estimate(before, after);
        Assert.Equal(0.2001m, estimate.MovedShare);

        const int subjects = 100_000;
        var moved = 0;
        for (var i = 0; i < subjects; i++)
        {
            var subject = new ExperimentSubject($"user-{i}");
            if (ExperimentAssigner.Assign(before, subject).VariantKey != ExperimentAssigner.Assign(after, subject).VariantKey)
            {
                moved++;
            }
        }

        Assert.InRange(moved / (double)subjects, 0.2001 - 0.005, 0.2001 + 0.005);
    }

    // S-ASN-15
    [Fact]
    public void S_ASN_15_traffic_and_targeting_changes()
    {
        var decrease = ReassignmentEstimator.Estimate(SharedExample.Running(traffic: 5000), SharedExample.Running(traffic: 1000));
        Assert.Equal(0.8m, decrease.LeavingShare);
        Assert.Equal(0m, decrease.EnteringShare);
        Assert.Equal(0m, decrease.MovedShare);

        var increase = ReassignmentEstimator.Estimate(SharedExample.Running(traffic: 1000), SharedExample.Running(traffic: 5000));
        Assert.Equal(0.8m, increase.EnteringShare);
        Assert.Equal(0m, increase.LeavingShare);

        var fromZero = ReassignmentEstimator.Estimate(SharedExample.Running(traffic: 0), SharedExample.Running(traffic: 5000));
        Assert.Equal(1m, fromZero.EnteringShare);
        Assert.Equal(0m, fromZero.LeavingShare);

        var before = SharedExample.Running() with
        {
            Targeting = [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA"])])],
        };
        var after = SharedExample.Running() with
        {
            Targeting = [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA", "PL"])])],
        };
        Assert.True(ReassignmentEstimator.Estimate(before, after).TargetingChanged);
    }

    [Fact]
    public void Equal_targeting_in_new_list_instances_is_not_a_change()
    {
        static Experiment WithRule() => SharedExample.Running() with
        {
            Targeting = [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA", "PL"])])],
        };

        var estimate = ReassignmentEstimator.Estimate(WithRule(), WithRule());

        Assert.False(estimate.TargetingChanged);
        Assert.Equal(ReassignmentEstimate.None, estimate);
    }

    [Fact]
    public void Traffic_from_zero_to_zero_has_no_shares()
    {
        var estimate = ReassignmentEstimator.Estimate(SharedExample.Running(traffic: 0), SharedExample.Running(traffic: 0));

        Assert.Equal(0m, estimate.LeavingShare);
        Assert.Equal(0m, estimate.EnteringShare);
    }

    [Fact]
    public void Removed_variant_counts_as_moved()
    {
        var before = SharedExample.WithWeights(5000, 5000);
        var after = before with { Variants = [new Variant("v0", 10000)] };

        Assert.Equal(0.5m, ReassignmentEstimator.Estimate(before, after).MovedShare);
    }

    [Fact]
    public void Different_salt_or_key_throws()
    {
        var experiment = SharedExample.Running();

        Assert.Throws<ArgumentException>(() => ReassignmentEstimator.Estimate(experiment, experiment with { Salt = "b7c6d5e4f3a21009" }));
        Assert.Throws<ArgumentException>(() => ReassignmentEstimator.Estimate(experiment, experiment with { Key = "other" }));
        Assert.Throws<ArgumentNullException>(() => ReassignmentEstimator.Estimate(null!, experiment));
        Assert.Throws<ArgumentNullException>(() => ReassignmentEstimator.Estimate(experiment, null!));
    }
}
