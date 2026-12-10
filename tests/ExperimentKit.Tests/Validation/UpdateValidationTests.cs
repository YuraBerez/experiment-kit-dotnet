using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Validation;

public class UpdateValidationTests
{
    private static readonly DateTimeOffset startedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static Experiment Started => SharedExample.Running() with { StartedAt = startedAt };

    private static ExperimentDefinition Change(Func<ExperimentDefinition, ExperimentDefinition> change) =>
        change(SharedExample.Definition());

    [Fact]
    public void Weights_traffic_and_payload_can_change_after_the_start()
    {
        var definition = Change(d => d with
        {
            TrafficBasisPoints = 500,
            Variants = [new Variant("control", 2000, "1"), new Variant("green", 8000)],
        });

        Assert.Empty(ExperimentValidator.ValidateUpdate(Started, definition));
    }

    [Fact]
    public void Variant_keys_and_order_cannot_change_after_the_start()
    {
        var reordered = Change(d => d with { Variants = [d.Variants[1], d.Variants[0]] });
        var added = Change(d => d with { Variants = [new Variant("control", 4000), new Variant("green", 4000), new Variant("red", 2000)] });
        var removed = Change(d => d with { Variants = [new Variant("control", 10000)] });

        Assert.Contains(ExperimentValidator.ValidateUpdate(Started, reordered), e => e.Field == "Variants");
        Assert.Contains(ExperimentValidator.ValidateUpdate(Started, added), e => e.Field == "Variants");
        Assert.Contains(ExperimentValidator.ValidateUpdate(Started, removed), e => e.Field == "Variants");
    }

    [Fact]
    public void Variant_keys_can_change_in_a_draft_that_never_started()
    {
        var draft = SharedExample.Running() with { Status = ExperimentStatus.Draft };
        var reordered = Change(d => d with { Variants = [d.Variants[1], d.Variants[0]] });

        Assert.Empty(ExperimentValidator.ValidateUpdate(draft, reordered));
    }

    [Fact]
    public void Key_never_changes()
    {
        var draft = SharedExample.Running() with { Status = ExperimentStatus.Draft };

        Assert.Contains(ExperimentValidator.ValidateUpdate(draft, Change(d => d with { Key = "other" })), e => e.Field == "Key");
    }

    [Fact]
    public void Update_also_runs_the_definition_checks()
    {
        Assert.Contains(ExperimentValidator.ValidateUpdate(Started, Change(d => d with { Name = "" })), e => e.Field == "Name");
        Assert.Throws<ExperimentValidationException>(() =>
            ExperimentValidator.ThrowIfInvalidUpdate(Started, Change(d => d with { Name = "" })));
        ExperimentValidator.ThrowIfInvalidUpdate(Started, SharedExample.Definition());
    }
}
