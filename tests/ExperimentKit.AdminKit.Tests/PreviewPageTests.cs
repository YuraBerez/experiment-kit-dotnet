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
        page.Find(".exp-preview-run").Click();

        var expected = await Manager.PreviewAsync("checkout-button-color", new ExperimentSubject("user-42") { Country = "UA" });
        Assert.Contains(expected.Assignment.VariantKey!, page.Find(".exp-preview-variant").TextContent, StringComparison.Ordinal);
        Assert.Contains("Assigned", page.Find(".exp-preview-reason").TextContent, StringComparison.Ordinal);
        Assert.Contains(expected.AllocationBucket.ToString(System.Globalization.CultureInfo.InvariantCulture), page.Find(".exp-preview-allocation").TextContent, StringComparison.Ordinal);
        Assert.Contains(expected.VariantBucket.ToString(System.Globalization.CultureInfo.InvariantCulture), page.Find(".exp-preview-bucket").TextContent, StringComparison.Ordinal);
        Assert.Empty(Sink.Events);
    }

    [Fact]
    public void S_ADM_4_Another_country_shows_not_targeted()
    {
        var running = Seeds.Make(targeting: [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA"])])]);
        Start(["experiments.read"], [running]);
        var page = Render<PreviewPage>();

        page.Find(".exp-preview-subject input").Input("user-42");
        page.Find(".exp-preview-country input").Input("PL");
        page.Find(".exp-preview-run").Click();

        Assert.Contains("Not targeted", page.Find(".exp-preview-reason").TextContent, StringComparison.Ordinal);
        Assert.Empty(Sink.Events);
    }

    [Fact]
    public void S_ADM_4_Other_attributes_are_read_one_for_each_line()
    {
        var running = Seeds.Make(targeting: [new TargetingRule([new TargetingCondition("plan", TargetingOperator.In, ["pro"])])]);
        Start(["experiments.read"], [running]);
        var page = Render<PreviewPage>();

        page.Find(".exp-preview-subject input").Input("user-42");
        page.Find(".exp-preview-attributes textarea").Input("plan=pro\nunused");
        page.Find(".exp-preview-run").Click();

        Assert.Contains("Assigned", page.Find(".exp-preview-reason").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_subject_shows_an_error()
    {
        Start(["experiments.read"], [Seeds.Make()]);
        var page = Render<PreviewPage>();

        page.Find(".exp-preview-run").Click();

        Assert.NotEmpty(page.FindAll(".exp-error"));
        Assert.Empty(page.FindAll(".exp-preview-result"));
    }
}
