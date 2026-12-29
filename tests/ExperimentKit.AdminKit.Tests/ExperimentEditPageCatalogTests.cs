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

    private string[] Options(IRenderedComponent<ExperimentEditPage> page, string selector) => Items(page, selector);

    private string[] OperatorTexts(IRenderedComponent<ExperimentEditPage> page) => Items(page, ".exp-cond-operator-0-0");

    [Fact]
    public void S_ADM_18_A_new_condition_starts_on_the_first_catalog_attribute_and_lists_the_catalog_and_custom()
    {
        var page = Open();

        page.Find(".exp-rule-add button").Click();

        PollAssert(() => Assert.Equal(["Country", "Platform", "App version", "Plan", "beta", "tier", "Custom..."], Options(page, ".exp-cond-attribute-select-0-0")));
        PollAssert(() => Assert.Empty(page.FindAll(".exp-cond-unknown")));
    }

    [Fact]
    public void S_ADM_18_The_operators_show_as_localized_text_not_the_enum_name()
    {
        var page = Open();
        page.Find(".exp-rule-add button").Click();

        PollAssert(() => Assert.Equal(["is one of", "is not one of", "is set", "is not set"], OperatorTexts(page)));
    }

    [Fact]
    public void S_ADM_18_A_list_attribute_shows_its_values_and_saves_the_chosen_value()
    {
        var page = Open();
        page.Find(".exp-rule-add button").Click();

        Pick(page, ".exp-cond-attribute-select-0-0", "Plan");

        PollAssert(() => Assert.Empty(page.FindAll(".exp-cond-values-0-0")));
        Pick(page, ".exp-cond-choices-0-0", "Pro");
        Save(page);

        PollAssert(() =>
        {
            var errors = page.FindAll(".exp-error");
            Assert.True(errors.Count == 0, errors.Count > 0 ? errors[0].TextContent : null);
            var condition = Assert.Single(Assert.Single(Stored()!.Targeting).Conditions);
            Assert.Equal(("plan", TargetingOperator.In), (condition.Attribute, condition.Operator));
            Assert.Equal(Pro, condition.Values);
        });
    }

    [Fact]
    public void S_ADM_18_A_list_attribute_offers_its_values()
    {
        var page = Open();
        page.Find(".exp-rule-add button").Click();
        Pick(page, ".exp-cond-attribute-select-0-0", "Plan");

        PollAssert(() => Assert.Equal(["free", "Pro"], Options(page, ".exp-cond-choices-0-0")));
    }

    [Fact]
    public void S_ADM_18_A_version_attribute_has_the_version_operators_and_a_text_value()
    {
        var page = Open();
        page.Find(".exp-rule-add button").Click();

        Pick(page, ".exp-cond-attribute-select-0-0", "App version");

        PollAssert(() =>
        {
            Assert.Equal(["version is at least", "version is below", "is set", "is not set"], OperatorTexts(page));
            Assert.Single(page.FindAll(".exp-cond-values-0-0 input"));
            Assert.Empty(page.FindAll(".exp-cond-choices-0-0"));
        });
    }

    [Fact]
    public void S_ADM_18_A_boolean_attribute_offers_true_and_false()
    {
        var page = Open();
        page.Find(".exp-rule-add button").Click();

        Pick(page, ".exp-cond-attribute-select-0-0", "beta");

        PollAssert(() => Assert.Equal(["true", "false"], Options(page, ".exp-cond-choices-0-0")));
    }

    [Fact]
    public void S_ADM_18_A_single_value_attribute_shows_a_single_choice_and_a_free_attribute_shows_text()
    {
        var page = Open();
        page.Find(".exp-rule-add button").Click();

        Pick(page, ".exp-cond-attribute-select-0-0", "tier");
        PollAssert(() => Assert.Equal(["Select a value", "a", "b"], Options(page, ".exp-cond-choices-0-0")));
        PollAssert(() => Assert.Empty(page.FindAll(".exp-cond-choices-0-0 .mud-checkbox")));

        Pick(page, ".exp-cond-attribute-select-0-0", "Plan");
        PollAssert(() => Assert.NotEmpty(page.FindAll(".exp-cond-choices-0-0.mud-select")));

        Pick(page, ".exp-cond-attribute-select-0-0", "Country");
        PollAssert(() => Assert.Single(page.FindAll(".exp-cond-values-0-0 input")));
    }

    [Fact]
    public void S_ADM_18_Exists_shows_no_value_and_clears_it()
    {
        var page = Open();
        page.Find(".exp-rule-add button").Click();
        Pick(page, ".exp-cond-attribute-select-0-0", "Country");
        PollUntil(() => page.FindAll(".exp-cond-values-0-0 input").Count > 0, "The value field renders.");
        page.Find(".exp-cond-values-0-0 input").Input("UA");

        Pick(page, ".exp-cond-operator-0-0", "is set");

        PollAssert(() => Assert.Empty(page.FindAll(".exp-cond-values-0-0")));
        Save(page);
        PollAssert(() => Assert.Empty(Assert.Single(Assert.Single(Stored()!.Targeting).Conditions).Values));
    }

    [Fact]
    public void S_ADM_18_Custom_keeps_the_free_text_and_an_unknown_name_shows_a_warning_that_does_not_block_the_save()
    {
        var page = Open();
        page.Find(".exp-rule-add button").Click();

        Pick(page, ".exp-cond-attribute-select-0-0", "Custom...");
        PollAssert(() => Assert.Equal(8, OperatorTexts(page).Length));
        PollUntil(() => page.FindAll(".exp-cond-attribute-0-0 input").Count > 0, "The attribute name field renders.");
        page.Find(".exp-cond-attribute-0-0 input").Input("loyalty");
        PollUntil(() => page.FindAll(".exp-cond-values-0-0 input").Count > 0, "The value field renders.");
        page.Find(".exp-cond-values-0-0 input").Input("gold");

        PollAssert(() => Assert.Contains("loyalty", page.Find(".exp-cond-unknown").TextContent, StringComparison.Ordinal));
        Save(page);
        PollAssert(() => Assert.Equal("loyalty", Assert.Single(Assert.Single(Stored()!.Targeting).Conditions).Attribute));

        page.Find(".exp-cond-attribute-0-0 input").Input("plan");
        PollAssert(() => Assert.Empty(page.FindAll(".exp-cond-unknown")));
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
        PollAssert(() => Assert.Equal(["iOS", "Android", "Web", "tv"], Options(page, ".exp-cond-choices-0-1")));
        PollAssert(() => Assert.Contains("is one of", OperatorTexts(page)));
        PollAssert(() => Assert.Contains("is one of", Items(page, ".exp-cond-operator-0-2")));
        PollAssert(() => Assert.Contains("version is at least", Items(page, ".exp-cond-operator-0-2")));

        Save(page);

        PollAssert(() =>
        {
            Assert.Equal(4, Stored()!.Version);
            var saved = Assert.Single(Stored()!.Targeting).Conditions;
            Assert.Equal(["x", "y"], saved[0].Values);
            Assert.Equal(["ios", "tv"], saved[1].Values);
            Assert.Equal((TargetingOperator.In, "appVersion"), (saved[2].Operator, saved[2].Attribute));
        });
    }

    [Fact]
    public void An_empty_catalog_starts_a_condition_as_a_custom_attribute()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make()], configure: o => o.Attributes.Clear());
        var page = Render<ExperimentEditPage>(p => p.Add(x => x.Key, "checkout-button-color"));

        page.Find(".exp-rule-add button").Click();

        PollAssert(() => Assert.Equal(["Custom..."], Options(page, ".exp-cond-attribute-select-0-0")));
        PollAssert(() => Assert.Single(page.FindAll(".exp-cond-attribute-0-0 input")));
    }

    [Fact]
    public void S_ADM_18_A_single_choice_list_starts_on_a_placeholder_and_a_save_without_a_choice_shows_the_validation_error()
    {
        var page = Open();
        page.Find(".exp-rule-add button").Click();
        Pick(page, ".exp-cond-attribute-select-0-0", "tier");

        Save(page);

        PollAssert(() =>
        {
            Assert.Contains("needs 1 to 500 values", page.Find(".exp-error").TextContent, StringComparison.Ordinal);
            Assert.Empty(Stored()!.Targeting);
        });

        Pick(page, ".exp-cond-choices-0-0", "b");
        Save(page);
        PollAssert(() => Assert.Equal("b", Assert.Single(Assert.Single(Stored()!.Targeting).Conditions).Values[0]));
    }
}
