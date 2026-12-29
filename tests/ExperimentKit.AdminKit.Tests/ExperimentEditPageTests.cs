using ExperimentKit.AdminKit.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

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

        SetWeights(page, "20", "40", "40");

        PollAssert(() =>
        {
            Assert.Contains("20.01 %", page.Find(".exp-estimate-moved").TextContent, StringComparison.Ordinal);
            Assert.Equal(5000, Stored()!.TrafficBasisPoints);
        });

        page.Find(".exp-field-traffic input").Input("10");

        PollAssert(() =>
        {
            Assert.Contains("80 %", page.Find(".exp-estimate-leaving").TextContent, StringComparison.Ordinal);
            Assert.Equal(5000, Stored()!.TrafficBasisPoints);
            Assert.Empty(Audit.Entries);
        });
    }

    [Fact]
    public void S_ADM_3_A_targeting_change_shows_the_note_and_a_draft_shows_no_estimate()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make("running-one"), Seeds.Make("draft-one", ExperimentStatus.Draft)]);
        var running = Render<ExperimentEditPage>(p => p.Add(x => x.Key, "running-one"));

        running.Find(".exp-rule-add button").Click();
        Pick(running, ".exp-cond-attribute-select-0-0", "Country");
        PollUntil(() => running.FindAll(".exp-cond-values-0-0 input").Count > 0, "The value field renders.");
        running.Find(".exp-cond-values-0-0 input").Input("UA");

        PollAssert(() => Assert.Contains("targeting changed", running.Find(".exp-estimate-targeting").TextContent, StringComparison.Ordinal));

        var draft = Render<ExperimentEditPage>(p => p.Add(x => x.Key, "draft-one"));
        draft.Find(".exp-field-traffic input").Input("2000");
        PollAssert(() => Assert.Empty(draft.FindAll(".exp-estimate")));
    }

    [Fact]
    public void S_ADM_3_Save_keeps_the_forced_variants()
    {
        Start(
            ["experiments.read", "experiments.edit"],
            [Seeds.Make(traffic: 5000, variants: Thirds, forced: new Dictionary<string, string> { ["qa-user-1"] = "green" })]);
        var page = Open();
        SetWeights(page, "20", "40", "40");

        Save(page);

        PollAssert(() =>
        {
            Assert.Equal(4000, Stored()!.Variants[1].WeightBasisPoints);
            Assert.Equal("green", Assert.Single(Stored()!.ForcedVariants).Value);
        });
    }

    [Fact]
    public void S_ADM_3_Save_changes_the_experiment_and_audits_it()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(traffic: 5000, variants: Thirds)]);
        var page = Open();
        SetWeights(page, "20", "40", "40");

        Save(page);

        PollAssert(() =>
        {
            Assert.Equal(4000, Stored()!.Variants[1].WeightBasisPoints);
            Assert.Equal(4, Stored()!.Version);
            Assert.Equal(["experiments.update", "experiments.update"], Audit.Entries.Select(e => e.Action));
        });
    }

    [Fact]
    public void S_ADM_22_A_weight_sum_that_is_not_100_shows_the_total_a_message_and_a_disabled_save_with_the_reason()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(version: 3)]);
        var page = Open();
        Assert.Contains("Total 100 %", page.Find(".exp-weights-total").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll(".exp-weights-error"));

        SetWeights(page, "1", "1");

        PollAssert(() =>
        {
            Assert.Contains("Total 2 %", page.Find(".exp-weights-total").TextContent, StringComparison.Ordinal);
            Assert.Contains("add up to 2 %, not 100 %", page.Find(".exp-weights-error").TextContent, StringComparison.Ordinal);
            Assert.NotNull(page.Find(".exp-save-bar button").Attributes["disabled"]);
            Assert.Contains("add up to 2 %", page.Find(".exp-save-bar").TextContent, StringComparison.Ordinal);
            Assert.Equal(3, Stored()!.Version);
        });
    }

    [Fact]
    public void S_ADM_22_Weights_are_typed_in_percent_and_stored_as_basis_points()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(traffic: 5000, variants: Thirds)]);
        var page = Open();

        Assert.Equal("33.34", page.Find(".exp-variant-weight-0 input").GetAttribute("value"));
        Assert.Equal("50", page.Find(".exp-field-traffic input").GetAttribute("value"));
        page.Find(".exp-field-traffic input").Input("12.5");
        Save(page);

        PollAssert(() =>
        {
            Assert.Equal(1250, Stored()!.TrafficBasisPoints);
            Assert.Equal(3334, Stored()!.Variants[0].WeightBasisPoints);
        });
    }

    [Fact]
    public void S_ADM_22_Split_evenly_makes_the_weights_add_up_to_100()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(traffic: 5000, variants: Thirds)]);
        var page = Open();
        SetWeights(page, "10", "10", "10");
        PollAssert(() => Assert.NotNull(page.Find(".exp-save-bar button").Attributes["disabled"]));

        page.Find(".exp-split-even button").Click();

        PollAssert(() =>
        {
            Assert.Equal("33.34", page.Find(".exp-variant-weight-0 input").GetAttribute("value"));
            Assert.Contains("Total 100 %", page.Find(".exp-weights-total").TextContent, StringComparison.Ordinal);
            Assert.Null(page.Find(".exp-save-bar button").Attributes["disabled"]);
        });
    }

    [Fact]
    public void S_ADM_22_A_new_variant_takes_the_free_weight_and_a_removed_variant_leaves_the_sum_open()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make("draft-one", ExperimentStatus.Draft)]);
        var page = Render<ExperimentEditPage>(p => p.Add(x => x.Key, "draft-one"));
        page.Find(".exp-variant-remove-1").Click();
        PollAssert(() => Assert.Contains("Total 50 %", page.Find(".exp-weights-total").TextContent, StringComparison.Ordinal));

        page.Find(".exp-variant-add button").Click();

        PollAssert(() =>
        {
            Assert.Equal("50", page.Find(".exp-variant-weight-1 input").GetAttribute("value"));
            Assert.Contains("Total 100 %", page.Find(".exp-weights-total").TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void S_ADM_22_The_sections_show_and_a_remove_button_has_a_label()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make("draft-one", ExperimentStatus.Draft)]);
        var page = Render<ExperimentEditPage>(p => p.Add(x => x.Key, "draft-one"));

        Assert.Equal(["General", "Traffic", "Variants", "Targeting", "Change note"], page.FindAll(".adminkit-form-section-title").Select(t => t.TextContent.Trim()));
        Assert.Contains("Remove variant", page.Find(".exp-variant-remove-0").GetAttribute("aria-label"), StringComparison.Ordinal);
    }

    [Fact]
    public void S_ADM_22_A_locked_variant_set_says_why()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make()]);
        var page = Open();

        Assert.Contains("locked", page.Find(".exp-variants-locked").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void S_ADM_22_The_create_form_is_not_saveable_without_a_key_and_a_name()
    {
        Start(["experiments.read", "experiments.edit"]);
        var page = Render<ExperimentEditPage>();

        Assert.NotNull(page.Find(".exp-save-bar button").Attributes["disabled"]);
        Assert.Contains("Enter a key", page.Find(".exp-save-bar").TextContent, StringComparison.Ordinal);
        page.Find(".exp-field-key input").Input("new-flow");
        PollAssert(() => Assert.Contains("Enter a name", page.Find(".exp-save-bar").TextContent, StringComparison.Ordinal));
        page.Find(".exp-field-name input").Input("New flow");
        PollAssert(() => Assert.Null(page.Find(".exp-save-bar button").Attributes["disabled"]));
    }

    [Fact]
    public void S_ADM_22_A_save_error_shows_above_the_save_bar()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make("taken")]);
        var page = Render<ExperimentEditPage>();
        page.Find(".exp-field-key input").Input("taken");
        page.Find(".exp-field-name input").Input("Taken");

        Save(page);

        PollAssert(() => Assert.Contains("exists", page.Find(".exp-error-region .exp-error").TextContent, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void S_ADM_22_Rules_are_cards_with_a_title_and_an_or_divider_and_add_rule_has_its_own_line()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make()]);
        var page = Open();

        page.Find(".exp-rule-add button").Click();
        page.Find(".exp-rule-add button").Click();

        PollAssert(() =>
        {
            Assert.Equal(["Rule 1", "Rule 2"], page.FindAll(".exp-rule-title").Select(t => t.TextContent.Trim()));
            Assert.Single(page.FindAll(".exp-rule-or"));
            Assert.Empty(page.FindAll(".exp-rule-edit .exp-rule-add"));
            Assert.Contains("is one of", page.Find(".exp-cond-operator-0-0").TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void S_ADM_22_Leaving_a_pristine_form_needs_no_confirm()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make()]);
        var page = Open();
        var nav = Services.GetRequiredService<NavigationManager>();

        nav.NavigateTo("experiments");

        PollAssert(() =>
        {
            Assert.EndsWith("/experiments", nav.Uri, StringComparison.Ordinal);
            Assert.Empty(Dialogs.FindAll(".mud-dialog"));
        });
        Assert.NotNull(page);
    }

    private void ClickLeaveDialogButton(string text)
    {
        AngleSharp.Dom.IElement? button = null;
        PollUntil(
            () =>
            {
                button = Dialogs.FindAll(".mud-dialog button").FirstOrDefault(b => b.TextContent.Trim() == text);
                return button is not null;
            },
            "The confirm dialog shows the button " + text + ".");
        button!.Click();
    }

    [Fact]
    public void S_ADM_22_Leaving_a_changed_form_asks_first_and_Stay_keeps_the_page()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make()]);
        var page = Open();
        var nav = Services.GetRequiredService<NavigationManager>();
        var start = nav.Uri;
        page.Find(".exp-field-name input").Input("Changed");

        nav.NavigateTo("experiments");
        ClickLeaveDialogButton("Stay");

        PollAssert(() =>
        {
            Assert.Empty(Dialogs.FindAll(".mud-dialog button"));
            Assert.Equal(start, nav.Uri);
        });
    }

    [Fact]
    public void S_ADM_22_Leave_in_the_confirm_goes_on_to_the_target()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make()]);
        var page = Open();
        var nav = Services.GetRequiredService<NavigationManager>();
        page.Find(".exp-field-name input").Input("Changed");

        nav.NavigateTo("experiments");
        ClickLeaveDialogButton("Leave");

        PollUntil(() => nav.Uri.EndsWith("/experiments", StringComparison.Ordinal), "The navigation goes on after Leave.");
    }

    [Fact]
    public void S_ADM_22_A_save_releases_the_guard_so_the_redirect_needs_no_confirm()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(traffic: 5000, variants: Thirds)]);
        var page = Open();
        SetWeights(page, "20", "40", "40");

        Save(page);

        PollAssert(() =>
        {
            Assert.Contains("/experiments/view/", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
            Assert.Empty(Dialogs.FindAll(".mud-dialog"));
        });
    }

    [Fact]
    public void The_create_page_creates_a_draft_and_audits_it()
    {
        Start(["experiments.read", "experiments.edit"]);
        var page = Render<ExperimentEditPage>();

        page.Find(".exp-field-key input").Input("new-flow");
        page.Find(".exp-field-name input").Input("New flow");
        Save(page);

        PollAssert(() =>
        {
            Assert.Equal(ExperimentStatus.Draft, Stored("new-flow")!.Status);
            Assert.Equal(["experiments.create", "experiments.create"], Audit.Entries.Select(e => e.Action));
        });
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

    [Fact]
    public void S_ADM_6_The_reason_of_the_form_goes_to_the_audit_entries_of_a_save()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(traffic: 5000, variants: Thirds)]);
        var page = Open();
        SetWeights(page, "20", "40", "40");
        page.Find(".exp-field-reason textarea").Input("ticket 17");

        Save(page);

        PollAssert(() =>
        {
            Assert.Equal(2, Audit.Entries.Count);
            Assert.All(Audit.Entries, e => Assert.Equal("ticket 17", e.Reason));
        });
    }

    [Fact]
    public void A_version_conflict_keeps_the_edits_reads_the_experiment_again_and_the_next_save_succeeds()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(traffic: 5000, variants: Thirds)]);
        var page = Open();
        SetWeights(page, "20", "40", "40");
        PauseBehindThePage();

        Save(page);

        PollAssert(() =>
        {
            Assert.Contains("Your edits are kept", page.Find(".exp-error").TextContent, StringComparison.Ordinal);
            Assert.Equal("20", page.Find(".exp-variant-weight-0 input").GetAttribute("value"));
            Assert.Equal(3334, Stored()!.Variants[0].WeightBasisPoints);
        });

        Save(page);

        PollAssert(() =>
        {
            Assert.Equal(2000, Stored()!.Variants[0].WeightBasisPoints);
            Assert.Equal(5, Stored()!.Version);
        });
    }
}
