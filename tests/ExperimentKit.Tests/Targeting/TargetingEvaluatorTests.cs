using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Targeting;

public class TargetingEvaluatorTests
{
    private static TargetingCondition Condition(string attribute, TargetingOperator op, params string[] values) =>
        new(attribute, op, values);

    private static TargetingRule[] Rules(params TargetingCondition[][] rules) =>
        [.. rules.Select(conditions => new TargetingRule(conditions))];

    private static ExperimentSubject Subject(
        string? country = null,
        string? platform = null,
        string? appVersion = null,
        Dictionary<string, string>? attributes = null) =>
        new("user-42")
        {
            Country = country,
            Platform = platform,
            AppVersion = appVersion,
            Attributes = attributes ?? [],
        };

    // S-TGT-1
    [Fact]
    public void S_TGT_1_no_rules_match_any_subject()
    {
        Assert.True(TargetingEvaluator.Matches([], Subject()));
        Assert.True(TargetingEvaluator.Matches([], Subject(country: "UA", platform: "ios")));
    }

    // S-TGT-2
    [Fact]
    public void S_TGT_2_country_in_compares_without_case()
    {
        var rules = Rules([Condition("country", TargetingOperator.In, "UA", "PL")]);

        Assert.True(TargetingEvaluator.Matches(rules, Subject(country: "ua")));
        Assert.False(TargetingEvaluator.Matches(rules, Subject(country: "DE")));

        var experiment = SharedExample.Running() with { Targeting = rules };
        var assignment = ExperimentAssigner.Assign(experiment, Subject(country: "DE"));
        Assert.Equal(AssignmentReason.NotTargeted, assignment.Reason);
    }

    // S-TGT-3
    [Fact]
    public void S_TGT_3_platform_and_minimum_version()
    {
        var rules = Rules([
            Condition("platform", TargetingOperator.In, "ios"),
            Condition("appVersion", TargetingOperator.VersionAtLeast, "2.3"),
        ]);

        Assert.True(TargetingEvaluator.Matches(rules, Subject(platform: "ios", appVersion: "2.3.0-beta")));
        Assert.True(TargetingEvaluator.Matches(rules, Subject(platform: "iOS", appVersion: "2.3.0+build.7")));
        Assert.False(TargetingEvaluator.Matches(rules, Subject(platform: "ios", appVersion: "2.2.9")));
        Assert.False(TargetingEvaluator.Matches(rules, Subject(platform: "android", appVersion: "2.3.0")));
    }

    // S-TGT-4
    [Fact]
    public void S_TGT_4_version_range()
    {
        var rules = Rules([
            Condition("appVersion", TargetingOperator.VersionAtLeast, "2.0"),
            Condition("appVersion", TargetingOperator.VersionBelow, "3.0"),
        ]);

        Assert.False(TargetingEvaluator.Matches(rules, Subject(appVersion: "3.0")));
        Assert.True(TargetingEvaluator.Matches(rules, Subject(appVersion: "2.99.1")));
        Assert.True(TargetingEvaluator.Matches(rules, Subject(appVersion: "2")));
        Assert.False(TargetingEvaluator.Matches(rules, Subject(appVersion: "1.9.9.9")));
    }

    // S-TGT-5
    [Fact]
    public void S_TGT_5_rules_are_or_and_custom_in_compares_without_case()
    {
        var rules = Rules(
            [Condition("country", TargetingOperator.In, "UA")],
            [Condition("plan", TargetingOperator.In, "premium")]);

        Assert.True(TargetingEvaluator.Matches(rules, Subject(country: "DE", attributes: new() { ["plan"] = "Premium" })));
        Assert.False(TargetingEvaluator.Matches(rules, Subject(country: "DE", attributes: new() { ["plan"] = "free" })));
    }

    // S-TGT-6
    [Fact]
    public void S_TGT_6_not_in_does_not_match_a_missing_attribute()
    {
        var rules = Rules([Condition("country", TargetingOperator.NotIn, "DE")]);

        Assert.False(TargetingEvaluator.Matches(rules, Subject()));
        Assert.False(TargetingEvaluator.Matches(rules, Subject(country: "")));
        Assert.True(TargetingEvaluator.Matches(rules, Subject(country: "UA")));
        Assert.False(TargetingEvaluator.Matches(rules, Subject(country: "de")));
    }

    // S-TGT-7
    [Fact]
    public void S_TGT_7_exists_and_not_exists()
    {
        var subject = Subject(attributes: new() { ["plan"] = "free" });

        Assert.True(TargetingEvaluator.Matches(Rules([Condition("beta", TargetingOperator.NotExists)]), subject));
        Assert.False(TargetingEvaluator.Matches(Rules([Condition("beta", TargetingOperator.Exists)]), subject));
        Assert.True(TargetingEvaluator.Matches(Rules([Condition("plan", TargetingOperator.Exists)]), subject));
        Assert.True(TargetingEvaluator.Matches(Rules([Condition("country", TargetingOperator.NotExists)]), subject));
        Assert.True(TargetingEvaluator.Matches(Rules([Condition("platform", TargetingOperator.Exists)]), Subject(platform: "web")));
    }

    // S-TGT-8
    [Fact]
    public void S_TGT_8_unparsable_version_does_not_match_and_does_not_throw()
    {
        var rules = Rules([Condition("appVersion", TargetingOperator.VersionAtLeast, "2.0")]);

        Assert.False(TargetingEvaluator.Matches(rules, Subject(appVersion: "latest")));

        var experiment = SharedExample.Running() with { Targeting = rules };
        var assignment = ExperimentAssigner.Assign(experiment, Subject(appVersion: "latest"));
        Assert.Equal(AssignmentReason.NotTargeted, assignment.Reason);
    }

    // S-TGT-9
    [Fact]
    public void S_TGT_9_number_operators()
    {
        var atLeast = Rules([Condition("sessions", TargetingOperator.NumberAtLeast, "3")]);
        Assert.True(TargetingEvaluator.Matches(atLeast, Subject(attributes: new() { ["sessions"] = "3" })));
        Assert.False(TargetingEvaluator.Matches(atLeast, Subject(attributes: new() { ["sessions"] = "abc" })));
        Assert.False(TargetingEvaluator.Matches(atLeast, Subject(attributes: new() { ["sessions"] = "2.9" })));
        Assert.False(TargetingEvaluator.Matches(atLeast, Subject()));

        var below = Rules([Condition("sessions", TargetingOperator.NumberBelow, "3")]);
        Assert.True(TargetingEvaluator.Matches(below, Subject(attributes: new() { ["sessions"] = "2.5" })));
        Assert.False(TargetingEvaluator.Matches(below, Subject(attributes: new() { ["sessions"] = "3" })));
        Assert.False(TargetingEvaluator.Matches(below, Subject(attributes: new() { ["sessions"] = "2,5" })));
    }

    [Fact]
    public void Corrupt_condition_does_not_match_and_does_not_throw()
    {
        Assert.False(TargetingEvaluator.Matches(Rules([Condition("appVersion", TargetingOperator.VersionAtLeast)]), Subject(appVersion: "2.0")));
        Assert.False(TargetingEvaluator.Matches(Rules([Condition("sessions", TargetingOperator.NumberBelow, "x")]), Subject(attributes: new() { ["sessions"] = "1" })));
        Assert.False(TargetingEvaluator.Matches(Rules([Condition("country", (TargetingOperator)99, "UA")]), Subject(country: "UA")));
        Assert.False(TargetingEvaluator.Matches(Rules([new TargetingCondition("country", TargetingOperator.In, null!)]), Subject(country: "UA")));
    }

    [Fact]
    public void Built_in_attribute_names_do_not_read_the_custom_attributes()
    {
        var rules = Rules([Condition("country", TargetingOperator.In, "UA")]);

        Assert.False(TargetingEvaluator.Matches(rules, Subject(attributes: new() { ["country"] = "UA" })));
    }
}
