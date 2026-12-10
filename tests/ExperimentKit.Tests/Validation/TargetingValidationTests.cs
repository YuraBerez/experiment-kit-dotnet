using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Validation;

public class TargetingValidationTests
{
    private static ExperimentDefinition WithRules(params TargetingRule[] rules) =>
        SharedExample.Definition() with { Targeting = rules };

    private static ExperimentDefinition WithCondition(TargetingCondition condition) =>
        WithRules(new TargetingRule([condition]));

    private static IReadOnlyList<ExperimentValidationError> Errors(ExperimentDefinition definition) =>
        ExperimentValidator.Validate(definition);

    private static TargetingCondition CountryIn(int values) =>
        new("country", TargetingOperator.In, [.. Enumerable.Range(0, values).Select(i => $"c{i}")]);

    // S-TGT-10
    [Fact]
    public void S_TGT_10_invalid_conditions_are_rejected()
    {
        Assert.Contains(
            Errors(WithCondition(new("appVersion", TargetingOperator.VersionAtLeast, ["x.y"]))),
            e => e.Field == "Targeting[0].Conditions[0].Values");
        Assert.Contains(
            Errors(WithCondition(new("country", (TargetingOperator)99, ["UA"]))),
            e => e.Field == "Targeting[0].Conditions[0].Operator");
        Assert.Contains(
            Errors(WithCondition(new("country", TargetingOperator.In, []))),
            e => e.Field == "Targeting[0].Conditions[0].Values");
    }

    [Theory]
    [InlineData(TargetingOperator.VersionAtLeast, new[] { "2.0", "3.0" })]
    [InlineData(TargetingOperator.VersionBelow, new string[0])]
    [InlineData(TargetingOperator.NumberAtLeast, new[] { "abc" })]
    [InlineData(TargetingOperator.NumberBelow, new[] { "1", "2" })]
    [InlineData(TargetingOperator.Exists, new[] { "x" })]
    [InlineData(TargetingOperator.NotExists, new[] { "x" })]
    [InlineData(TargetingOperator.NotIn, new string[0])]
    public void Wrong_values_for_the_operator_are_rejected(TargetingOperator op, string[] values)
    {
        Assert.Contains(Errors(WithCondition(new("attr", op, values))), e => e.Field == "Targeting[0].Conditions[0].Values");
    }

    [Theory]
    [InlineData(TargetingOperator.VersionAtLeast, new[] { "2.0-beta" })]
    [InlineData(TargetingOperator.NumberBelow, new[] { "-2.5" })]
    [InlineData(TargetingOperator.Exists, new string[0])]
    [InlineData(TargetingOperator.NotIn, new[] { "DE" })]
    public void Correct_values_for_the_operator_are_accepted(TargetingOperator op, string[] values)
    {
        Assert.Empty(Errors(WithCondition(new("attr", op, values))));
    }

    [Fact]
    public void Empty_attribute_null_values_and_null_members_are_rejected()
    {
        Assert.Contains(Errors(WithCondition(new("", TargetingOperator.Exists, []))), e => e.Field == "Targeting[0].Conditions[0].Attribute");
        Assert.Contains(Errors(WithCondition(new("a", TargetingOperator.In, null!))), e => e.Field == "Targeting[0].Conditions[0].Values");
        Assert.Contains(Errors(WithCondition(new("a", TargetingOperator.In, [null!]))), e => e.Field == "Targeting[0].Conditions[0].Values");
        Assert.Contains(Errors(WithRules(new TargetingRule([null!]))), e => e.Field == "Targeting[0].Conditions[0]");
        Assert.Contains(Errors(WithRules(new TargetingRule(null!))), e => e.Field == "Targeting[0].Conditions");
        Assert.Contains(Errors(WithRules((TargetingRule)null!)), e => e.Field == "Targeting[0]");
    }

    // S-TGT-11: 50 and 51 rules.
    [Fact]
    public void S_TGT_11_rule_count()
    {
        static TargetingRule Rule() => new([new TargetingCondition("country", TargetingOperator.In, ["UA"])]);

        Assert.Empty(Errors(WithRules([.. Enumerable.Range(0, 50).Select(_ => Rule())])));
        Assert.Contains(Errors(WithRules([.. Enumerable.Range(0, 51).Select(_ => Rule())])), e => e.Field == "Targeting");
    }

    // S-TGT-11: 20 and 21 conditions in a rule.
    [Fact]
    public void S_TGT_11_condition_count()
    {
        static TargetingRule Rule(int conditions) =>
            new([.. Enumerable.Range(0, conditions).Select(_ => new TargetingCondition("country", TargetingOperator.In, ["UA"]))]);

        Assert.Empty(Errors(WithRules(Rule(20))));
        Assert.Contains(Errors(WithRules(Rule(21))), e => e.Field == "Targeting[0].Conditions");
    }

    // S-TGT-11: 500 and 501 values in a condition.
    [Fact]
    public void S_TGT_11_value_count()
    {
        Assert.Empty(Errors(WithCondition(CountryIn(500))));
        Assert.Contains(Errors(WithCondition(CountryIn(501))), e => e.Field == "Targeting[0].Conditions[0].Values");
    }
}
