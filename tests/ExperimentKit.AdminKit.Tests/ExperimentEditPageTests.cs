using ExperimentKit.AdminKit.Pages;

namespace ExperimentKit.AdminKit.Tests;

public sealed class ExperimentEditPageTests : ModuleContext
{
    private static readonly Variant[] Thirds = [new("control", 3334), new("green", 3333), new("red", 3333)];

    private IRenderedComponent<ExperimentEditPage> Open() =>
        Render<ExperimentEditPage>(p => p.Add(x => x.Key, "checkout-button-color"));

    private static void SetWeights(IRenderedComponent<ExperimentEditPage> page, params string[] weights)
    {
        for (var i = 0; i < weights.Length; i++)
        {
            page.Find($".exp-variant-weight-{i} input").Input(weights[i]);
        }
    }

    [Fact]
    public void S_ADM_3_The_estimate_shows_the_moved_share_and_then_the_leaving_share_before_the_save()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(traffic: 5000, variants: Thirds)]);
        var page = Open();
        Assert.Empty(page.FindAll(".exp-estimate"));

        SetWeights(page, "2000", "4000", "4000");

        Assert.Contains("20.01 %", page.Find(".exp-estimate-moved").TextContent, StringComparison.Ordinal);
        Assert.Equal(5000, Stored()!.TrafficBasisPoints);

        page.Find(".exp-field-traffic input").Input("1000");

        Assert.Contains("80 %", page.Find(".exp-estimate-leaving").TextContent, StringComparison.Ordinal);
        Assert.Equal(5000, Stored()!.TrafficBasisPoints);
        Assert.Empty(Audit.Entries);
    }

    [Fact]
    public void S_ADM_3_A_targeting_change_shows_the_note_and_a_draft_shows_no_estimate()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make("running-one"), Seeds.Make("draft-one", ExperimentStatus.Draft)]);
        var running = Render<ExperimentEditPage>(p => p.Add(x => x.Key, "running-one"));

        running.Find(".exp-rule-add").Click();
        running.Find(".exp-cond-attribute-0-0 input").Input("country");
        running.Find(".exp-cond-values-0-0 input").Input("UA");

        Assert.Contains("targeting changed", running.Find(".exp-estimate-targeting").TextContent, StringComparison.Ordinal);

        var draft = Render<ExperimentEditPage>(p => p.Add(x => x.Key, "draft-one"));
        draft.Find(".exp-field-traffic input").Input("2000");
        Assert.Empty(draft.FindAll(".exp-estimate"));
    }

    [Fact]
    public void S_ADM_3_Save_changes_the_experiment_and_audits_it()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(traffic: 5000, variants: Thirds)]);
        var page = Open();
        SetWeights(page, "2000", "4000", "4000");

        page.Find(".exp-save").Click();

        page.WaitForAssertion(() => Assert.Equal(4000, Stored()!.Variants[1].WeightBasisPoints));
        Assert.Equal(4, Stored()!.Version);
        Assert.Equal(["experiments.update", "experiments.update"], Audit.Entries.Select(e => e.Action));
    }

    [Fact]
    public void An_invalid_form_shows_the_validation_errors_and_changes_nothing()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(version: 3)]);
        var page = Open();
        SetWeights(page, "1", "1");

        page.Find(".exp-save").Click();

        page.WaitForAssertion(() => Assert.Contains("Variants", page.Find(".exp-error").TextContent, StringComparison.Ordinal));
        Assert.Equal(3, Stored()!.Version);
    }

    [Fact]
    public void The_create_page_creates_a_draft_and_audits_it()
    {
        Start(["experiments.read", "experiments.edit"]);
        var page = Render<ExperimentEditPage>();

        page.Find(".exp-field-key input").Input("new-flow");
        page.Find(".exp-field-name input").Input("New flow");
        page.Find(".exp-save").Click();

        page.WaitForAssertion(() => Assert.Equal(ExperimentStatus.Draft, Stored("new-flow")!.Status));
        Assert.Equal(["experiments.create", "experiments.create"], Audit.Entries.Select(e => e.Action));
    }

    [Fact]
    public void A_running_experiment_cannot_change_its_key_or_variant_keys()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make()]);
        var page = Open();

        Assert.NotNull(page.Find(".exp-field-key input").Attributes["disabled"]);
        Assert.NotNull(page.Find(".exp-variant-key-0 input").Attributes["disabled"]);
        Assert.Empty(page.FindAll(".exp-variant-add"));
    }

    [Fact]
    public void A_stopped_experiment_shows_a_message_and_no_form()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(status: ExperimentStatus.Stopped)]);

        var page = Open();

        Assert.Empty(page.FindAll(".exp-form"));
        Assert.Contains("cannot change", page.Find(".exp-error").TextContent, StringComparison.Ordinal);
    }
}
