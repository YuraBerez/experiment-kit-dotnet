using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Validation;

public class ForcedVariantValidationTests
{
    private static Dictionary<string, string> Forced(int count) =>
        Enumerable.Range(0, count).ToDictionary(i => $"qa-user-{i}", _ => "green");

    // S-FRC-5
    [Fact]
    public void S_FRC_5_unknown_variant_key_is_rejected()
    {
        var definition = SharedExample.Definition() with
        {
            ForcedVariants = new Dictionary<string, string> { ["qa-user-1"] = "purple" },
        };

        Assert.Contains(ExperimentValidator.Validate(definition), e => e.Field == "ForcedVariants[qa-user-1]");
    }

    // S-FRC-6
    [Fact]
    public void S_FRC_6_at_most_1000_forced_variants()
    {
        Assert.Empty(ExperimentValidator.Validate(SharedExample.Definition() with { ForcedVariants = Forced(1000) }));
        Assert.Contains(
            ExperimentValidator.Validate(SharedExample.Definition() with { ForcedVariants = Forced(1001) }),
            e => e.Field == "ForcedVariants");
    }

    [Fact]
    public void Subject_id_of_a_forced_variant_has_1_to_256_characters()
    {
        var tooLong = new string('u', 257);
        var definition = SharedExample.Definition() with
        {
            ForcedVariants = new Dictionary<string, string> { [""] = "green", [tooLong] = "green", [new string('u', 256)] = "green" },
        };

        var errors = ExperimentValidator.Validate(definition);

        Assert.Equal(2, errors.Count);
        Assert.All(errors, e => Assert.StartsWith("ForcedVariants[", e.Field, StringComparison.Ordinal));
    }
}
