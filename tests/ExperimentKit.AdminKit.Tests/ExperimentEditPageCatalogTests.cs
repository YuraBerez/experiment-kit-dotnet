using ExperimentKit.AdminKit.Pages;

namespace ExperimentKit.AdminKit.Tests;

/// <summary>The rule editor with the attribute catalog (spec R-61f, S-ADM-18, S-ADM-19).</summary>
public sealed class ExperimentEditPageCatalogTests : ModuleContext
{
    private static readonly string[] Pro = ["pro"];

    private static void Catalog(ExperimentKitAdminOptions options)
    {
        var plan = new TargetingAttributeDefinition("plan") { Label = "Plan" };
        plan.Values.Add(new TargetingAttributeValue("free"));
        plan.Values.Add(new TargetingAttributeValue("pro", "Pro"));
        options.Attributes.Add(plan);
        options.Attributes.Add(new TargetingAttributeDefinition("beta", TargetingAttributeKind.Boolean));
        options.Attributes.Add(new TargetingAttributeDefinition("tier", TargetingAttributeKind.String) { MultiValue = false, Values = { new TargetingAttributeValue("a"), new TargetingAttributeValue("b") } });
    }

    private IRenderedComponent<ExperimentEditPage> Open(params TargetingRule[] rules)
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(targeting: rules)], configure: Catalog);
        return Render<ExperimentEditPage>(p => p.Add(x => x.Key, "checkout-button-color"));
    }

    private static string[] Options(IRenderedComponent<ExperimentEditPage> page, string selector) =>
        [.. page.FindAll(selector + " option").Select(o => o.TextContent)];

    private static string[] OperatorValues(IRenderedComponent<ExperimentEditPage> page) =>
        [.. page.FindAll(".exp-cond-operator-0-0 option").Select(o => o.GetAttribute("value")!)];

    [Fact]
    public void S_ADM_18_A_new_condition_starts_on_the_first_catalog_attribute_and_lists_the_catalog_and_custom()
    {
        var page = Open();

        page.Find(".exp-rule-add").Click();

        Assert.Equal(["Country", "Platform", "App version", "Plan", "beta", "tier", "Custom..."], Options(page, ".exp-cond-attribute-select-0-0"));
        Assert.Equal(["In", "NotIn", "Exists", "NotExists"], OperatorValues(page));
        Assert.Empty(page.FindAll(".exp-cond-unknown"));
    }

    [Fact]
    public void S_ADM_18_A_list_attribute_shows_its_values_and_saves_the_chosen_value()
    {
        var page = Open();
        page.Find(".exp-rule-add").Click();

        page.Find(".exp-cond-attribute-select-0-0").Change("plan");

        Assert.Equal(["free", "Pro"], Options(page, ".exp-cond-choices-0-0"));
        Assert.Empty(page.FindAll(".exp-cond-values-0-0"));
        page.Find(".exp-cond-choices-0-0").Change(Pro);
        page.Find(".exp-save").Click();

        page.WaitForAssertion(() =>
        {
            var errors = page.FindAll(".exp-error");
            Assert.True(errors.Count == 0, errors.Count > 0 ? errors[0].TextContent : null);
            var condition = Assert.Single(Assert.Single(Stored()!.Targeting).Conditions);
            Assert.Equal(("plan", TargetingOperator.In), (condition.Attribute, condition.Operator));
            Assert.Equal(Pro, condition.Values);
        });
    }

    [Fact]
    public void S_ADM_18_A_version_attribute_has_the_version_operators_and_a_text_value()
    {
        var page = Open();
        page.Find(".exp-rule-add").Click();

        page.Find(".exp-cond-attribute-select-0-0").Change("appVersion");

        Assert.Equal(["VersionAtLeast", "VersionBelow", "Exists", "NotExists"], OperatorValues(page));
        Assert.Single(page.FindAll(".exp-cond-values-0-0 input"));
        Assert.Empty(page.FindAll(".exp-cond-choices-0-0"));
    }

    [Fact]
    public void S_ADM_18_A_boolean_attribute_offers_true_and_false()
    {
        var page = Open();
        page.Find(".exp-rule-add").Click();

        page.Find(".exp-cond-attribute-select-0-0").Change("beta");

        Assert.Equal(["true", "false"], Options(page, ".exp-cond-choices-0-0"));
    }

    [Fact]
    public void S_ADM_18_A_single_value_attribute_shows_a_single_choice_and_a_free_attribute_shows_text()
    {
        var page = Open();
        page.Find(".exp-rule-add").Click();

        page.Find(".exp-cond-attribute-select-0-0").Change("tier");
        Assert.False(page.Find(".exp-cond-choices-0-0").HasAttribute("multiple"));

        page.Find(".exp-cond-attribute-select-0-0").Change("plan");
        Assert.True(page.Find(".exp-cond-choices-0-0").HasAttribute("multiple"));

        page.Find(".exp-cond-attribute-select-0-0").Change("country");
        Assert.Single(page.FindAll(".exp-cond-values-0-0 input"));
    }

    [Fact]
    public void S_ADM_18_Exists_shows_no_value_and_clears_it()
    {
        var page = Open();
        page.Find(".exp-rule-add").Click();
        page.Find(".exp-cond-attribute-select-0-0").Change("country");
        page.Find(".exp-cond-values-0-0 input").Input("UA");

        page.Find(".exp-cond-operator-0-0").Change("Exists");

        Assert.Empty(page.FindAll(".exp-cond-values-0-0"));
        page.Find(".exp-save").Click();
        page.WaitForAssertion(() => Assert.Empty(Assert.Single(Assert.Single(Stored()!.Targeting).Conditions).Values));
    }

    [Fact]
    public void S_ADM_18_Custom_keeps_the_free_text_and_an_unknown_name_shows_a_warning_that_does_not_block_the_save()
    {
        var page = Open();
        page.Find(".exp-rule-add").Click();

        page.Find(".exp-cond-attribute-select-0-0").Change(string.Empty);
        Assert.Equal(8, page.FindAll(".exp-cond-operator-0-0 option").Count);
        page.Find(".exp-cond-attribute-0-0 input").Input("loyalty");
        page.Find(".exp-cond-values-0-0 input").Input("gold");

        Assert.Contains("loyalty", page.Find(".exp-cond-unknown").TextContent, StringComparison.Ordinal);
        page.Find(".exp-save").Click();
        page.WaitForAssertion(() => Assert.Equal("loyalty", Assert.Single(Assert.Single(Stored()!.Targeting).Conditions).Attribute));

        page.Find(".exp-cond-attribute-0-0 input").Input("plan");
        Assert.Empty(page.FindAll(".exp-cond-unknown"));
    }

    [Fact]
    public void S_ADM_19_A_stored_rule_with_unknown_names_and_values_loads_shows_and_saves_unchanged()
    {
        var page = Open(new TargetingRule(
        [
            new TargetingCondition("legacy-flag", TargetingOperator.In, ["x", "y"]),
            new TargetingCondition("platform", TargetingOperator.In, ["ios", "tv"]),
            new TargetingCondition("appVersion", TargetingOperator.In, ["2.1"]),
        ]));

        Assert.Equal("legacy-flag", page.Find(".exp-cond-attribute-0-0 input").GetAttribute("value"));
        Assert.Equal("x, y", page.Find(".exp-cond-values-0-0 input").GetAttribute("value"));
        Assert.Contains("legacy-flag", page.Find(".exp-cond-unknown").TextContent, StringComparison.Ordinal);
        Assert.Single(page.FindAll(".exp-cond-unknown"));
        Assert.Equal(["iOS", "Android", "Web", "tv"], Options(page, ".exp-cond-choices-0-1"));
        Assert.Equal(["ios", "tv"], [.. page.FindAll(".exp-cond-choices-0-1 option").Where(o => o.HasAttribute("selected")).Select(o => o.GetAttribute("value")!)]);
        Assert.Contains("In", page.FindAll(".exp-cond-operator-0-2 option").Select(o => o.GetAttribute("value")));
        Assert.Contains("VersionAtLeast", page.FindAll(".exp-cond-operator-0-2 option").Select(o => o.GetAttribute("value")));

        page.Find(".exp-save").Click();

        page.WaitForAssertion(() => Assert.Equal(4, Stored()!.Version));
        var saved = Assert.Single(Stored()!.Targeting).Conditions;
        Assert.Equal(["x", "y"], saved[0].Values);
        Assert.Equal(["ios", "tv"], saved[1].Values);
        Assert.Equal((TargetingOperator.In, "appVersion"), (saved[2].Operator, saved[2].Attribute));
    }

    [Fact]
    public void An_empty_catalog_starts_a_condition_as_a_custom_attribute()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make()], configure: o => o.Attributes.Clear());
        var page = Render<ExperimentEditPage>(p => p.Add(x => x.Key, "checkout-button-color"));

        page.Find(".exp-rule-add").Click();

        Assert.Equal(["Custom..."], Options(page, ".exp-cond-attribute-select-0-0"));
        Assert.Single(page.FindAll(".exp-cond-attribute-0-0 input"));
    }

    [Fact]
    public void S_ADM_18_A_single_choice_list_starts_on_a_placeholder_and_a_save_without_a_choice_shows_the_validation_error()
    {
        var page = Open();
        page.Find(".exp-rule-add").Click();
        page.Find(".exp-cond-attribute-select-0-0").Change("tier");

        Assert.Equal(["Select a value", "a", "b"], Options(page, ".exp-cond-choices-0-0"));
        Assert.True(page.Find(".exp-cond-choices-0-0 option").HasAttribute("selected"));
        page.Find(".exp-save").Click();

        page.WaitForAssertion(() => Assert.Contains("needs 1 to 500 values", page.Find(".exp-error").TextContent, StringComparison.Ordinal));
        Assert.Empty(Stored()!.Targeting);

        page.Find(".exp-cond-choices-0-0").Change("b");
        page.Find(".exp-save").Click();
        page.WaitForAssertion(() => Assert.Equal("b", Assert.Single(Assert.Single(Stored()!.Targeting).Conditions).Values[0]));
    }
}
