using ExperimentKit.AdminKit.Pages;

namespace ExperimentKit.AdminKit.Tests;

public sealed class PreviewPageTests : ModuleContext
{
    [Fact]
    public async Task S_ADM_4_The_preview_shows_the_variant_the_reason_and_both_buckets_and_sends_no_exposure()
    {
        var running = Seeds.Make(targeting: [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA"])])]);
        Start(["experiments.read"], [running]);
        var page = Render<PreviewPage>();

        page.Find(".exp-preview-subject input").Input("user-42");
        page.Find(".exp-preview-country input").Input("UA");
        page.Find(".exp-preview-run button").Click();

        var expected = await Manager.PreviewAsync("checkout-button-color", new ExperimentSubject("user-42") { Country = "UA" });
        PollAssert(() =>
        {
            Assert.Contains(expected.Assignment.VariantKey!, page.Find(".exp-preview-variant").TextContent, StringComparison.Ordinal);
            Assert.Contains("Assigned", page.Find(".exp-preview-reason").TextContent, StringComparison.Ordinal);
            Assert.Contains(expected.AllocationBucket.ToString(System.Globalization.CultureInfo.InvariantCulture), page.Find(".exp-preview-allocation").TextContent, StringComparison.Ordinal);
            Assert.Contains(expected.VariantBucket.ToString(System.Globalization.CultureInfo.InvariantCulture), page.Find(".exp-preview-bucket").TextContent, StringComparison.Ordinal);
            Assert.Empty(Sink.Events);
        });
    }

    [Fact]
    public void S_ADM_4_Another_country_shows_not_targeted()
    {
        var running = Seeds.Make(targeting: [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA"])])]);
        Start(["experiments.read"], [running]);
        var page = Render<PreviewPage>();

        page.Find(".exp-preview-subject input").Input("user-42");
        page.Find(".exp-preview-country input").Input("PL");
        page.Find(".exp-preview-run button").Click();

        PollAssert(() =>
        {
            Assert.Contains("Not targeted", page.Find(".exp-preview-reason").TextContent, StringComparison.Ordinal);
            Assert.Empty(Sink.Events);
        });
    }

    [Fact]
    public void S_ADM_4_Other_attributes_are_read_one_for_each_line()
    {
        var running = Seeds.Make(targeting: [new TargetingRule([new TargetingCondition("plan", TargetingOperator.In, ["pro"])])]);
        Start(["experiments.read"], [running]);
        var page = Render<PreviewPage>();

        page.Find(".exp-preview-subject input").Input("user-42");
        page.Find(".exp-preview-attributes textarea").Input("plan=pro\nunused");
        page.Find(".exp-preview-run button").Click();

        PollAssert(() => Assert.Contains("Assigned", page.Find(".exp-preview-reason").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void An_empty_subject_disables_Preview_and_shows_the_reason()
    {
        Start(["experiments.read"], [Seeds.Make()]);
        var page = Render<PreviewPage>();

        Assert.Contains("Enter a subject ID", page.Find(".exp-preview-run").TextContent, StringComparison.Ordinal);
        Assert.True(page.Find(".exp-preview-run button").HasAttribute("disabled"));
        Assert.Empty(page.FindAll(".exp-preview-result"));
    }

    private static void Catalog(ExperimentKitAdminOptions options)
    {
        var plan = new TargetingAttributeDefinition("plan") { Label = "Plan" };
        plan.Values.Add(new TargetingAttributeValue("free"));
        plan.Values.Add(new TargetingAttributeValue("pro", "Pro"));
        options.Attributes.Add(plan);
        options.Attributes.Add(new TargetingAttributeDefinition("seats", TargetingAttributeKind.Number) { Label = "Seats" });
    }

    [Fact]
    public void S_ADM_20_A_declared_attribute_with_values_is_a_list_and_the_chosen_value_reaches_the_subject()
    {
        var running = Seeds.Make(targeting: [new TargetingRule([new TargetingCondition("plan", TargetingOperator.In, ["pro"])])]);
        Start(["experiments.read"], [running], configure: Catalog);
        var page = Render<PreviewPage>();
        page.Find(".exp-preview-subject input").Input("user-42");

        page.Find(".exp-preview-run button").Click();
        PollAssert(() => Assert.Contains("Not targeted", page.Find(".exp-preview-reason").TextContent, StringComparison.Ordinal));

        PollAssert(() => Assert.Equal(["(not set)", "free", "Pro"], Items(page, ".exp-preview-extra-0")));
        Popover.FindAll(".mud-list-item").First(i => i.TextContent.Trim() == "Pro").Click();
        page.Find(".exp-preview-run button").Click();

        PollAssert(() => Assert.Contains("Assigned", page.Find(".exp-preview-reason").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void S_ADM_20_A_declared_attribute_without_values_is_a_text_field_and_the_platform_is_a_list()
    {
        var running = Seeds.Make(targeting: [new TargetingRule([new TargetingCondition("seats", TargetingOperator.NumberAtLeast, ["5"])])]);
        Start(["experiments.read"], [running], configure: Catalog);
        var page = Render<PreviewPage>();

        PollAssert(() => Assert.Equal(["(not set)", "iOS", "Android", "Web"], Items(page, ".exp-preview-platform")));
        Assert.Single(page.FindAll(".exp-preview-country input"));
        page.Find(".exp-preview-subject input").Input("user-42");
        page.Find(".exp-preview-extra-1 input").Input("8");
        page.Find(".exp-preview-run button").Click();

        PollAssert(() => Assert.Contains("Assigned", page.Find(".exp-preview-reason").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void S_ADM_20_The_free_lines_win_over_a_declared_field_of_the_same_name()
    {
        var running = Seeds.Make(targeting: [new TargetingRule([new TargetingCondition("plan", TargetingOperator.In, ["pro"])])]);
        Start(["experiments.read"], [running], configure: Catalog);
        var page = Render<PreviewPage>();
        page.Find(".exp-preview-subject input").Input("user-42");
        Pick(page, ".exp-preview-extra-0", "free");
        PollUntil(() => page.FindAll(".exp-preview-attributes textarea").Count > 0, "The lines field renders.");
        page.Find(".exp-preview-attributes textarea").Input("plan=pro");

        page.Find(".exp-preview-run button").Click();

        PollAssert(() => Assert.Contains("Assigned", page.Find(".exp-preview-reason").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void S_ADM_23_The_experiment_is_a_list_with_the_keys_and_the_form_has_no_native_select()
    {
        Start(["experiments.read"], [Seeds.Make("alpha"), Seeds.Make("beta")]);
        var page = Render<PreviewPage>();

        PollAssert(() => Assert.Equal(["alpha", "beta"], Items(page, ".exp-preview-key")));
        PollAssert(() =>
        {
            Assert.Empty(page.FindAll("select"));
            Assert.Equal("false", page.Find(".exp-preview-key input").GetAttribute("aria-invalid") ?? "false");
        });
    }

    [Fact]
    public void S_ADM_23_Preview_is_off_with_a_reason_until_the_subject_is_typed_and_the_reason_shows_as_a_chip()
    {
        Start(["experiments.read"], [Seeds.Make()]);
        var page = Render<PreviewPage>();
        Assert.True(page.Find(".exp-preview-run button").HasAttribute("disabled"));

        page.Find(".exp-preview-subject input").Input("user-42");
        PollAssert(() => Assert.False(page.Find(".exp-preview-run button").HasAttribute("disabled")));
        page.Find(".exp-preview-run button").Click();

        PollAssert(() =>
        {
            Assert.NotEmpty(page.FindAll(".exp-preview-reason .adminkit-status-chip"));
            Assert.Equal("status", page.Find(".exp-preview-result").GetAttribute("role"));
        });
    }

    [Fact]
    public void S_ADM_23_Without_any_experiment_Preview_says_to_create_one()
    {
        Start(["experiments.read"]);

        var page = Render<PreviewPage>();

        Assert.Contains("Create one first", page.Find(".exp-preview-run").TextContent, StringComparison.Ordinal);
    }
}
