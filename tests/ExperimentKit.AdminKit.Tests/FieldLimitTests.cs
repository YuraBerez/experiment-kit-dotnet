using AngleSharp.Dom;
using ExperimentKit.AdminKit.Pages;

namespace ExperimentKit.AdminKit.Tests;

/// <summary>
/// AdminKit 1.2.0 renders maxlength="0" for a text field without an explicit limit, and the browser then accepts no
/// typing. Each migrated page must give every text input and text area a positive maxlength.
/// </summary>
public sealed class FieldLimitTests : ModuleContext
{
    private static readonly string[] Everything = ["experiments.read", "experiments.edit", "experiments.forced"];

    private static void AssertAllLimited<T>(IRenderedComponent<T> page, int minimum)
        where T : Microsoft.AspNetCore.Components.IComponent
    {
        PollAssert(() =>
        {
            var fields = page.FindAll("input, textarea")
                .Where(e => e.GetAttribute("type") is not ("hidden" or "checkbox" or "radio") && !e.ClassList.Contains("mud-select-input"))
                .ToList();
            Assert.True(fields.Count >= minimum, $"Expected at least {minimum} text fields, found {fields.Count}.");
            Assert.DoesNotContain(fields, e => e.GetAttribute("maxlength") == "0");
            foreach (var field in fields.Where(e => e.HasAttribute("maxlength")))
            {
                Assert.True(int.Parse(field.GetAttribute("maxlength")!, System.Globalization.CultureInfo.InvariantCulture) > 0);
            }
        });
    }

    private static void AssertLimit(IElement field, string what) =>
        Assert.True(
            field.HasAttribute("maxlength") && int.Parse(field.GetAttribute("maxlength")!, System.Globalization.CultureInfo.InvariantCulture) > 0,
            what + " has a positive maxlength.");

    [Fact]
    public void The_edit_page_gives_each_text_field_a_positive_maxlength()
    {
        var rule = new TargetingRule([new TargetingCondition("region", TargetingOperator.In, ["north"])]);
        Start(Everything, [Seeds.Make(targeting: [rule])]);
        var page = Render<ExperimentEditPage>(p => p.Add(x => x.Key, "checkout-button-color"));

        PollAssert(() =>
        {
            AssertLimit(page.Find(".exp-variant-key-0 input"), "The variant key");
            AssertLimit(page.Find(".exp-variant-payload-0 input"), "The payload");
            AssertLimit(page.Find(".exp-cond-values-0-0 input"), "The free-text condition values");
        });
        AssertAllLimited(page, 6);
    }

    [Fact]
    public void The_new_experiment_page_gives_each_text_field_a_positive_maxlength()
    {
        Start(Everything);
        var page = Render<ExperimentEditPage>();

        AssertAllLimited(page, 4);
    }

    [Fact]
    public void The_preview_page_gives_each_text_field_and_text_area_a_positive_maxlength()
    {
        Start(
            Everything,
            [Seeds.Make()],
            configure: o => o.Attributes.Add(new TargetingAttributeDefinition("region", TargetingAttributeKind.String)));
        var page = Render<PreviewPage>();

        PollAssert(() =>
        {
            AssertLimit(page.Find(".exp-preview-extra-0 input"), "A subject attribute field");
            AssertLimit(page.Find(".exp-preview-attributes textarea"), "The attributes text area");
        });
        AssertAllLimited(page, 5);
    }

    [Fact]
    public void The_forced_variants_page_gives_each_text_field_a_positive_maxlength()
    {
        Start(Everything, [Seeds.Make()]);
        var page = Render<ForcedVariantsPage>(p => p.Add(x => x.Key, "checkout-button-color"));

        page.Find(".exp-forced-add button").Click();
        PollUntil(() => Dialogs.FindAll(".exp-forced-subject input").Count > 0, "The add dialog opens.");
        AssertAllLimited(Dialogs, 1);
    }
}
