using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Assignment;

public class ExperimentAssignerTests
{
    private const int SubjectCount = 100_000;

    private static string? VariantOf(Experiment experiment, string subjectId) =>
        ExperimentAssigner.Assign(experiment, new ExperimentSubject(subjectId)).VariantKey;

    private static Dictionary<string, int> CountVariants(Experiment experiment, int subjects)
    {
        var counts = experiment.Variants.ToDictionary(v => v.Key, _ => 0);
        for (var i = 0; i < subjects; i++)
        {
            var variant = VariantOf(experiment, $"user-{i}");
            Assert.NotNull(variant);
            counts[variant]++;
        }

        return counts;
    }

    // S-ASN-2
    [Fact]
    public void S_ASN_2_same_subject_gets_the_same_variant_each_time()
    {
        var experiment = SharedExample.Running();
        for (var i = 0; i < 1000; i++)
        {
            var assignment = ExperimentAssigner.Assign(experiment, new ExperimentSubject("user-42"));
            Assert.Equal("control", assignment.VariantKey);
            Assert.Equal(AssignmentReason.Assigned, assignment.Reason);
        }
    }

    // S-ASN-3
    [Fact]
    public void S_ASN_3_bucket_4133_is_control_for_50_50_and_green_for_4133_5867()
    {
        Assert.Equal("control", VariantOf(SharedExample.Running(), "user-43"));
        Assert.Equal("green", VariantOf(SharedExample.Running(control: 4133, green: 5867), "user-43"));
    }

    // S-ASN-4
    [Fact]
    public void S_ASN_4_50_50_split_is_uniform()
    {
        var counts = CountVariants(SharedExample.Running(), SubjectCount);

        Assert.InRange(counts["control"], 49_000, 51_000);
        Assert.InRange(counts["green"], 49_000, 51_000);
    }

    // S-ASN-5
    [Fact]
    public void S_ASN_5_three_way_split_follows_the_weights()
    {
        var experiment = SharedExample.WithWeights(2000, 3000, 5000);
        var counts = CountVariants(experiment, SubjectCount);

        Assert.InRange(counts["v0"], 19_000, 21_000);
        Assert.InRange(counts["v1"], 29_000, 31_000);
        Assert.InRange(counts["v2"], 49_000, 51_000);
    }

    // S-ASN-6
    [Fact]
    public void S_ASN_6_weight_change_moves_only_the_changed_range()
    {
        var before = SharedExample.Running();
        var after = SharedExample.Running(control: 2000, green: 8000);
        var moved = 0;

        for (var i = 0; i < SubjectCount; i++)
        {
            var id = $"user-{i}";
            var bucket = BucketHasher.GetBucket(SharedExample.Salt, SharedExample.Key, BucketHasher.VariantPurpose, id);
            var oldVariant = VariantOf(before, id);
            var newVariant = VariantOf(after, id);

            if (bucket < 2000)
            {
                Assert.Equal("control", oldVariant);
                Assert.Equal("control", newVariant);
            }
            else if (bucket < 5000)
            {
                Assert.Equal("control", oldVariant);
                Assert.Equal("green", newVariant);
                moved++;
            }
            else
            {
                Assert.Equal("green", oldVariant);
                Assert.Equal("green", newVariant);
            }
        }

        Assert.InRange(moved, 29_000, 31_000);
    }

    // S-ASN-7
    [Fact]
    public void S_ASN_7_traffic_increase_keeps_every_participant_and_variant()
    {
        var before = SharedExample.Running(traffic: 1000);
        var after = SharedExample.Running(traffic: 5000);
        var participants = 0;

        for (var i = 0; i < SubjectCount; i++)
        {
            var subject = new ExperimentSubject($"user-{i}");
            var old = ExperimentAssigner.Assign(before, subject);
            if (!old.InExperiment)
            {
                Assert.Equal(AssignmentReason.NotInTraffic, old.Reason);
                continue;
            }

            participants++;
            var @new = ExperimentAssigner.Assign(after, subject);
            Assert.True(@new.InExperiment);
            Assert.Equal(old.VariantKey, @new.VariantKey);
        }

        Assert.InRange(participants, 9_000, 11_000);
    }

    // S-ASN-8
    [Fact]
    public void S_ASN_8_traffic_decrease_keeps_the_variant_of_the_remaining_participants()
    {
        var before = SharedExample.Running(traffic: 5000);
        var after = SharedExample.Running(traffic: 1000);
        var left = 0;

        for (var i = 0; i < SubjectCount; i++)
        {
            var subject = new ExperimentSubject($"user-{i}");
            var old = ExperimentAssigner.Assign(before, subject);
            var @new = ExperimentAssigner.Assign(after, subject);
            if (!old.InExperiment)
            {
                Assert.False(@new.InExperiment);
                continue;
            }

            if (@new.InExperiment)
            {
                Assert.Equal(old.VariantKey, @new.VariantKey);
            }
            else
            {
                Assert.Equal(AssignmentReason.NotInTraffic, @new.Reason);
                left++;
            }
        }

        Assert.True(left > 0);
    }

    // S-ASN-9
    [Fact]
    public void S_ASN_9_traffic_boundary_is_exclusive()
    {
        var subject = new ExperimentSubject("user-42");

        var at = ExperimentAssigner.Assign(SharedExample.Running(traffic: 1238), subject);
        Assert.Equal(AssignmentReason.NotInTraffic, at.Reason);
        Assert.Null(at.VariantKey);

        var above = ExperimentAssigner.Assign(SharedExample.Running(traffic: 1239), subject);
        Assert.Equal(AssignmentReason.Assigned, above.Reason);
        Assert.True(above.InExperiment);
    }

    // S-ASN-10
    [Fact]
    public void S_ASN_10_two_experiments_with_the_same_salt_are_independent()
    {
        var first = SharedExample.Running();
        var second = SharedExample.Running() with { Key = "onboarding-flow" };
        var pairs = new Dictionary<(string, string), int>();
        const int subjects = 10_000;

        for (var i = 0; i < subjects; i++)
        {
            var pair = (VariantOf(first, $"user-{i}")!, VariantOf(second, $"user-{i}")!);
            pairs[pair] = pairs.GetValueOrDefault(pair) + 1;
        }

        Assert.Equal(4, pairs.Count);
        foreach (var count in pairs.Values)
        {
            Assert.InRange(count / (double)subjects, 0.23, 0.27);
        }
    }

    // S-ASN-11
    [Fact]
    public void S_ASN_11_reshuffle_moves_half_of_the_subjects()
    {
        var before = SharedExample.Running();
        var after = before with { Salt = "b7c6d5e4f3a21009" };
        var moved = 0;

        for (var i = 0; i < SubjectCount; i++)
        {
            if (VariantOf(before, $"user-{i}") != VariantOf(after, $"user-{i}"))
            {
                moved++;
            }
        }

        Assert.InRange(moved / (double)SubjectCount, 0.49, 0.51);
    }

    // S-ASN-12
    [Fact]
    public void S_ASN_12_variant_with_weight_0_gets_no_subject()
    {
        var experiment = SharedExample.WithWeights(5000, 0, 5000);
        var counts = CountVariants(experiment, SubjectCount);

        Assert.Equal(0, counts["v1"]);
        Assert.Equal(SubjectCount, counts["v0"] + counts["v2"]);
    }

    [Fact]
    public void Assigned_result_has_payload_and_deduplication_key()
    {
        var assignment = ExperimentAssigner.Assign(SharedExample.Running(), new ExperimentSubject("user-42"));

        Assert.Equal(SharedExample.Key, assignment.ExperimentKey);
        Assert.Equal("""{"color":"blue"}""", assignment.Payload);
        Assert.Equal("checkout-button-color:1:control:user-42", assignment.DeduplicationKey);
    }

    [Fact]
    public void Not_targeted_result_has_no_variant_payload_or_deduplication_key()
    {
        var experiment = SharedExample.Running() with
        {
            Targeting = [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA"])])],
        };

        var assignment = ExperimentAssigner.Assign(experiment, new ExperimentSubject("user-42") { Country = "DE" });

        Assert.Equal(AssignmentReason.NotTargeted, assignment.Reason);
        Assert.Null(assignment.VariantKey);
        Assert.Null(assignment.Payload);
        Assert.Null(assignment.DeduplicationKey);
        Assert.False(assignment.InExperiment);
    }

    [Fact]
    public void Stopped_experiment_gives_not_found_also_for_a_forced_subject()
    {
        var experiment = SharedExample.Running() with
        {
            Status = ExperimentStatus.Stopped,
            ForcedVariants = new Dictionary<string, string> { ["qa-user-1"] = "green" },
        };

        var assignment = ExperimentAssigner.Assign(experiment, new ExperimentSubject("qa-user-1"));

        Assert.Equal(AssignmentReason.NotFound, assignment.Reason);
        Assert.Null(assignment.VariantKey);
    }

    [Fact]
    public void Forced_variant_with_an_unknown_key_is_ignored_and_does_not_throw()
    {
        var experiment = SharedExample.Running() with
        {
            ForcedVariants = new Dictionary<string, string> { ["user-42"] = "purple" },
        };

        var assignment = ExperimentAssigner.Assign(experiment, new ExperimentSubject("user-42"));

        Assert.Equal(AssignmentReason.Assigned, assignment.Reason);
        Assert.Equal("control", assignment.VariantKey);
    }

    [Fact]
    public void Weights_that_do_not_cover_the_bucket_give_not_in_traffic_and_do_not_throw()
    {
        // user-43 has the variant bucket 4133.
        var experiment = SharedExample.Running(control: 1000, green: 1000);

        var assignment = ExperimentAssigner.Assign(experiment, new ExperimentSubject("user-43"));

        Assert.Equal(AssignmentReason.NotInTraffic, assignment.Reason);
        Assert.Null(assignment.VariantKey);
    }

    [Fact]
    public void Invalid_arguments_throw()
    {
        var experiment = SharedExample.Running();

        Assert.Throws<ArgumentNullException>(() => ExperimentAssigner.Assign(null!, new ExperimentSubject("u")));
        Assert.Throws<ArgumentNullException>(() => ExperimentAssigner.Assign(experiment, null!));
        Assert.Throws<ArgumentException>(() => ExperimentAssigner.Assign(experiment, new ExperimentSubject("")));
        Assert.Throws<ArgumentException>(() => ExperimentAssigner.Assign(experiment, new ExperimentSubject(new string('u', 257))));
        Assert.Equal(
            AssignmentReason.Assigned,
            ExperimentAssigner.Assign(experiment, new ExperimentSubject(new string('u', 256))).Reason);
    }
}
