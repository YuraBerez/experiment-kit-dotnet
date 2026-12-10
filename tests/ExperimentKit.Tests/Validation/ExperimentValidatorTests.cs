using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Validation;

public class ExperimentValidatorTests
{
    private static ExperimentDefinition Valid => SharedExample.Definition();

    private static IReadOnlyList<ExperimentValidationError> Errors(ExperimentDefinition definition) =>
        ExperimentValidator.Validate(definition);

    private static void AssertValid(ExperimentDefinition definition) => Assert.Empty(Errors(definition));

    private static void AssertRejected(ExperimentDefinition definition, string field)
    {
        var errors = Errors(definition);
        Assert.Contains(errors, e => e.Field == field);
    }

    private static Variant[] EvenVariants(int count)
    {
        var variants = new Variant[count];
        for (var i = 0; i < count; i++)
        {
            variants[i] = new Variant($"v{i}", (10000 / count) + (i < 10000 % count ? 1 : 0));
        }

        return variants;
    }

    [Fact]
    public void Shared_example_is_valid()
    {
        AssertValid(Valid);
        ExperimentValidator.ThrowIfInvalid(Valid);
    }

    // S-DEF-2
    [Fact]
    public void S_DEF_2_weight_sum_must_be_10000()
    {
        var definition = Valid with { Variants = [new Variant("control", 5000), new Variant("green", 4000)] };

        var exception = Assert.Throws<ExperimentValidationException>(() => ExperimentValidator.ThrowIfInvalid(definition));

        var error = Assert.Single(exception.Errors);
        Assert.Equal("Variants", error.Field);
        Assert.Contains("10000", error.Message, StringComparison.Ordinal);
        Assert.IsAssignableFrom<ExperimentKitException>(exception);
    }

    // S-DEF-3
    [Fact]
    public void S_DEF_3_all_errors_are_in_one_exception()
    {
        var definition = Valid with
        {
            Key = "Checkout Button",
            Variants = [new Variant("control", 10000)],
            TrafficBasisPoints = 10001,
        };

        var exception = Assert.Throws<ExperimentValidationException>(() => ExperimentValidator.ThrowIfInvalid(definition));

        Assert.Equal(3, exception.Errors.Count);
        Assert.Equal(["Key", "TrafficBasisPoints", "Variants"], exception.Errors.Select(e => e.Field).Order(StringComparer.Ordinal));
        Assert.Contains("Key", exception.Message, StringComparison.Ordinal);
    }

    // S-DEF-4
    [Fact]
    public void S_DEF_4_duplicate_variant_key_is_rejected()
    {
        var definition = Valid with { Variants = [new Variant("control", 5000), new Variant("control", 5000)] };

        AssertRejected(definition, "Variants[1].Key");
    }

    // S-DEF-5
    [Fact]
    public void S_DEF_5_invalid_json_payload_is_rejected()
    {
        var definition = Valid with { Variants = [new Variant("control", 5000, """{"color":"""), new Variant("green", 5000)] };

        AssertRejected(definition, "Variants[0].Payload");
    }

    [Theory]
    [InlineData("")]
    [InlineData("{} {}")]
    [InlineData("blue")]
    public void Other_invalid_payloads_are_rejected(string payload)
    {
        AssertRejected(Valid with { Variants = [new Variant("control", 5000, payload), new Variant("green", 5000)] }, "Variants[0].Payload");
    }

    [Theory]
    [InlineData("\"blue\"")]
    [InlineData("42")]
    [InlineData("null")]
    [InlineData("[1,2]")]
    public void Any_json_value_is_a_valid_payload(string payload)
    {
        AssertValid(Valid with { Variants = [new Variant("control", 5000, payload), new Variant("green", 5000)] });
    }

    // S-DEF-7: name 200 and 201 characters.
    [Fact]
    public void S_DEF_7_name_length()
    {
        AssertValid(Valid with { Name = new string('n', 200) });
        AssertRejected(Valid with { Name = new string('n', 201) }, "Name");
        AssertRejected(Valid with { Name = "" }, "Name");
    }

    // S-DEF-7: description 2000 and 2001 characters.
    [Fact]
    public void S_DEF_7_description_length()
    {
        AssertValid(Valid with { Description = new string('d', 2000) });
        AssertValid(Valid with { Description = null });
        AssertRejected(Valid with { Description = new string('d', 2001) }, "Description");
    }

    // S-DEF-7: variants 20 and 21.
    [Fact]
    public void S_DEF_7_variant_count()
    {
        AssertValid(Valid with { Variants = EvenVariants(20) });
        AssertRejected(Valid with { Variants = EvenVariants(21) }, "Variants");
    }

    // S-DEF-7: variant key 64 and 65 characters.
    [Fact]
    public void S_DEF_7_variant_key_length()
    {
        AssertValid(Valid with { Variants = [new Variant(new string('a', 64), 5000), new Variant("green", 5000)] });
        AssertRejected(Valid with { Variants = [new Variant(new string('a', 65), 5000), new Variant("green", 5000)] }, "Variants[0].Key");
    }

    // S-DEF-7: payload 8192 and 8193 UTF-8 bytes (a JSON string with 2-byte characters).
    [Fact]
    public void S_DEF_7_payload_size_counts_utf8_bytes()
    {
        var accepted = "\"" + new string('é', 4095) + "\"";
        var rejected = "\"a" + new string('é', 4095) + "\"";
        Assert.Equal(4097, accepted.Length);
        Assert.Equal(4098, rejected.Length);

        AssertValid(Valid with { Variants = [new Variant("control", 5000, accepted), new Variant("green", 5000)] });
        AssertRejected(Valid with { Variants = [new Variant("control", 5000, rejected), new Variant("green", 5000)] }, "Variants[0].Payload");
    }

    // S-DEF-7: salt limits and characters.
    [Fact]
    public void S_DEF_7_salt()
    {
        AssertValid(Valid with { Salt = "abcd1234" });
        AssertRejected(Valid with { Salt = "abc1234" }, "Salt");
        AssertValid(Valid with { Salt = new string('A', 32) });
        AssertRejected(Valid with { Salt = new string('A', 33) }, "Salt");
        AssertRejected(Valid with { Salt = "abcd-1234" }, "Salt");
        AssertValid(Valid with { Salt = null });
    }

    [Theory]
    [InlineData("a")]
    [InlineData("0-a.b_c")]
    public void Valid_keys(string key)
    {
        AssertValid(Valid with { Key = key });
    }

    [Theory]
    [InlineData("")]
    [InlineData("-a")]
    [InlineData("Abc")]
    [InlineData("a:b")]
    [InlineData("ключ")]
    public void Invalid_keys(string key)
    {
        AssertRejected(Valid with { Key = key }, "Key");
    }

    [Fact]
    public void Key_of_65_characters_is_rejected()
    {
        AssertValid(Valid with { Key = new string('k', 64) });
        AssertRejected(Valid with { Key = new string('k', 65) }, "Key");
    }

    [Fact]
    public void Weight_out_of_range_is_rejected()
    {
        AssertRejected(Valid with { Variants = [new Variant("control", -1), new Variant("green", 10001)] }, "Variants[0].WeightBasisPoints");
        AssertRejected(Valid with { Variants = [new Variant("control", -1), new Variant("green", 10001)] }, "Variants[1].WeightBasisPoints");
    }

    [Fact]
    public void Traffic_range()
    {
        AssertValid(Valid with { TrafficBasisPoints = 0 });
        AssertRejected(Valid with { TrafficBasisPoints = -1 }, "TrafficBasisPoints");
    }

    [Fact]
    public void Null_members_give_errors_and_do_not_throw()
    {
        var definition = new ExperimentDefinition
        {
            Key = null!,
            Name = null!,
            Variants = null!,
            Targeting = null!,
            ForcedVariants = null!,
        };

        var fields = Errors(definition).Select(e => e.Field).ToHashSet();

        Assert.Contains("Key", fields);
        Assert.Contains("Name", fields);
        Assert.Contains("Variants", fields);
        Assert.Contains("Targeting", fields);
        Assert.Contains("ForcedVariants", fields);
        AssertRejected(Valid with { Variants = [new Variant("control", 10000), null!] }, "Variants[1]");
        Assert.Throws<ArgumentNullException>(() => ExperimentValidator.Validate(null!));
    }

    [Fact]
    public void Exception_needs_at_least_one_error()
    {
        Assert.Throws<ArgumentException>(() => new ExperimentValidationException([]));
        Assert.Throws<ArgumentNullException>(() => new ExperimentValidationException(null!));
    }
}
