using AdminKit;
using ExperimentKit.AdminKit.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.AdminKit.Tests;

public sealed class AttributeCatalogTests
{
    private static TargetingAttributeDefinition Plan() => new("plan")
    {
        Values = { new TargetingAttributeValue("free"), new TargetingAttributeValue("pro", "Pro") },
    };

    [Fact]
    public void S_ADM_17_The_default_catalog_has_the_built_in_attributes()
    {
        var options = new ExperimentKitAdminOptions();

        Assert.Equal(["country", "platform", "appVersion"], options.Attributes.Select(a => a.Name));
        Assert.Equal(TargetingAttributeKind.Version, options.Attributes[2].Kind);
        Assert.Equal(["ios", "android", "web"], options.Attributes[1].Values.Select(v => v.Value));
        Assert.Empty(options.Attributes[0].Values);
        AttributeCatalog.Validate(options.Attributes);
    }

    [Fact]
    public void S_ADM_17_A_valid_catalog_with_declared_attributes_is_accepted()
    {
        var options = new ExperimentKitAdminOptions();
        options.Attributes.Add(Plan());
        options.Attributes.Add(new TargetingAttributeDefinition("beta", TargetingAttributeKind.Boolean));

        AttributeCatalog.Validate(options.Attributes);
        Assert.Equal("Pro", options.Attributes[3].Values[1].Label);
    }

    [Fact]
    public void S_ADM_17_A_duplicate_name_is_rejected_and_the_message_names_the_attribute()
    {
        var options = new ExperimentKitAdminOptions();
        options.Attributes.Add(new TargetingAttributeDefinition("country"));

        var error = Assert.Throws<InvalidOperationException>(() => AttributeCatalog.Validate(options.Attributes));

        Assert.Contains("country", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void S_ADM_17_Names_that_differ_only_in_case_are_two_attributes()
    {
        AttributeCatalog.Validate([new TargetingAttributeDefinition("plan"), new TargetingAttributeDefinition("Plan")]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void S_ADM_17_An_empty_name_is_rejected(string name) =>
        Assert.Throws<InvalidOperationException>(() => AttributeCatalog.Validate([new TargetingAttributeDefinition(name)]));

    [Fact]
    public void S_ADM_17_A_name_of_65_characters_is_rejected_and_64_is_accepted()
    {
        AttributeCatalog.Validate([new TargetingAttributeDefinition(new string('a', 64))]);

        Assert.Throws<InvalidOperationException>(() => AttributeCatalog.Validate([new TargetingAttributeDefinition(new string('a', 65))]));
    }

    [Theory]
    [InlineData(TargetingAttributeKind.Number)]
    [InlineData(TargetingAttributeKind.Version)]
    [InlineData(TargetingAttributeKind.Boolean)]
    public void S_ADM_17_Values_on_a_kind_that_has_none_are_rejected(TargetingAttributeKind kind)
    {
        var attribute = new TargetingAttributeDefinition("level", kind) { Values = { new TargetingAttributeValue("1") } };

        var error = Assert.Throws<InvalidOperationException>(() => AttributeCatalog.Validate([attribute]));

        Assert.Contains("level", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a,b")]
    public void S_ADM_17_An_empty_value_or_a_value_with_a_comma_is_rejected(string value)
    {
        var attribute = new TargetingAttributeDefinition("plan") { Values = { new TargetingAttributeValue(value) } };

        Assert.Throws<InvalidOperationException>(() => AttributeCatalog.Validate([attribute]));
    }

    [Fact]
    public void S_ADM_17_A_duplicate_value_is_rejected_without_case()
    {
        var attribute = new TargetingAttributeDefinition("plan") { Values = { new TargetingAttributeValue("pro"), new TargetingAttributeValue("PRO") } };

        Assert.Throws<InvalidOperationException>(() => AttributeCatalog.Validate([attribute]));
    }

    [Fact]
    public void S_ADM_17_A_catalog_with_a_null_entry_or_an_unknown_kind_is_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => AttributeCatalog.Validate([null!]));
        Assert.Throws<InvalidOperationException>(() => AttributeCatalog.Validate([new TargetingAttributeDefinition("x", (TargetingAttributeKind)99)]));
    }

    [Fact]
    public void S_ADM_17_The_registration_checks_the_catalog()
    {
        var builder = new ServiceCollection().AddAdminKit(_ => { });
        Assert.Throws<InvalidOperationException>(() =>
            builder.AddExperimentKitAdmin(o => o.Attributes.Add(new TargetingAttributeDefinition("country"))));
    }

    [Theory]
    [InlineData(TargetingAttributeKind.String, "In,NotIn,Exists,NotExists")]
    [InlineData(TargetingAttributeKind.Boolean, "In,NotIn,Exists,NotExists")]
    [InlineData(TargetingAttributeKind.Version, "VersionAtLeast,VersionBelow,Exists,NotExists")]
    [InlineData(TargetingAttributeKind.Number, "NumberAtLeast,NumberBelow,Exists,NotExists")]
    public void S_ADM_18_Each_kind_offers_only_its_operators(TargetingAttributeKind kind, string expected)
    {
        var operators = AttributeCatalog.OperatorsFor(new TargetingAttributeDefinition("x", kind), TargetingOperator.Exists);

        Assert.Equal(expected, string.Join(",", operators));
        Assert.Equal(Enum.GetValues<TargetingOperator>().Length, AttributeCatalog.OperatorsFor(null, TargetingOperator.In).Count);
    }

    [Fact]
    public void S_ADM_19_The_operator_of_a_stored_rule_stays_in_the_list()
    {
        var operators = AttributeCatalog.OperatorsFor(new TargetingAttributeDefinition("appVersion", TargetingAttributeKind.Version), TargetingOperator.In);

        Assert.Contains(TargetingOperator.In, operators);
        Assert.Contains(TargetingOperator.VersionAtLeast, operators);
        Assert.Equal(TargetingOperator.VersionAtLeast, AttributeCatalog.DefaultOperator(new TargetingAttributeDefinition("appVersion", TargetingAttributeKind.Version)));
    }

    [Fact]
    public void S_ADM_18_Choices_come_from_the_values_or_from_true_and_false()
    {
        Assert.Equal(["free", "pro"], AttributeCatalog.Choices(Plan()).Select(c => c.Value));
        Assert.Equal(["true", "false"], AttributeCatalog.Choices(new TargetingAttributeDefinition("beta", TargetingAttributeKind.Boolean)).Select(c => c.Value));
        Assert.Empty(AttributeCatalog.Choices(new TargetingAttributeDefinition("country")));
        Assert.Empty(AttributeCatalog.Choices(null));
    }
}
