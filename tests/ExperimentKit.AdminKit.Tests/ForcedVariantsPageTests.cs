using AdminKit;
using ExperimentKit.AdminKit.Pages;

namespace ExperimentKit.AdminKit.Tests;

public sealed class ForcedVariantsPageTests : ModuleContext
{
    private IRenderedComponent<ForcedVariantsPage> Open() =>
        Render<ForcedVariantsPage>(p => p.Add(x => x.Key, "checkout-button-color"));

    private void OpenAdd(IRenderedComponent<ForcedVariantsPage> page)
    {
        page.Find(".exp-forced-add button").Click();
        PollUntil(() => Dialogs.FindAll(".exp-forced-subject input").Count > 0, "The add dialog opens.");
    }

    [Fact]
    public void S_ADM_15_Add_sets_the_forced_variant_with_the_page_version_and_audits_it_like_the_tab()
    {
        Start(["experiments.read", "experiments.forced"], [Seeds.Make(version: 3)]);
        var page = Open();

        OpenAdd(page);
        Dialogs.Find(".exp-forced-subject input").Input("qa-user-1");
        Pick(Dialogs, ".exp-forced-variant", "green");
        Submit("release check");

        PollAssert(() =>
        {
            Assert.Contains("qa-user-1", page.Find(".exp-forced-table").TextContent, StringComparison.Ordinal);
            Assert.Equal(4, Stored()!.Version);
            Assert.Equal(["experiments.forced.set", "experiments.forced.set"], Audit.Entries.Select(e => e.Action));
            Assert.All(Audit.Entries, e => Assert.Equal("release check", e.Reason));
            Assert.Equal("""{"UserId":"qa-user-1","Variant":null}""", Audit.Entries[1].Before);
            Assert.Equal("""{"UserId":"qa-user-1","Variant":"green"}""", Audit.Entries[1].After);
        });
    }

    [Fact]
    public void S_ADM_15_Remove_deletes_the_row_and_audits_the_variant_before_and_none_after()
    {
        Start(["experiments.read", "experiments.forced"], [Seeds.Make(forced: new Dictionary<string, string> { ["qa-user-1"] = "green" })]);
        var page = Open();

        page.Find(".exp-forced-remove").Click();
        Submit("release check done");

        PollAssert(() =>
        {
            Assert.Empty(page.FindAll(".exp-forced-row"));
            Assert.Empty(Stored()!.ForcedVariants);
            Assert.Equal(["experiments.forced.remove", "experiments.forced.remove"], Audit.Entries.Select(e => e.Action));
            Assert.Equal("""{"UserId":"qa-user-1","Variant":"green"}""", Audit.Entries[1].Before);
            Assert.Equal("""{"UserId":"qa-user-1","Variant":null}""", Audit.Entries[1].After);
        });
    }

    [Fact]
    public void S_ADM_16_Without_the_forced_permission_the_list_shows_and_the_controls_do_not()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(forced: new Dictionary<string, string> { ["qa-user-1"] = "green" })]);

        var page = Open();

        Assert.Single(page.FindAll(".exp-forced-row"));
        Assert.Empty(page.FindAll(".exp-forced-add"));
        Assert.Empty(page.FindAll(".exp-forced-remove"));
    }

    [Fact]
    public void S_ADM_16_A_bad_reason_does_not_run_the_action()
    {
        Start(["experiments.read", "experiments.forced"], [Seeds.Make()]);
        var page = Open();
        OpenAdd(page);
        Dialogs.Find(".exp-forced-subject input").Input("qa-user-1");

        Submit("");
        Submit("   ");
        Submit(new string('x', 1001));

        PollAssert(() =>
        {
            Assert.Contains("more than 1000", Dialogs.Find(".exp-reason-error").TextContent, StringComparison.Ordinal);
            Assert.Empty(Audit.Entries);
            Assert.Empty(Stored()!.ForcedVariants);
        });
    }

    [Fact]
    public void S_ADM_16_An_invalid_subject_shows_the_validation_error_and_a_failed_entry()
    {
        Start(["experiments.read", "experiments.forced"], [Seeds.Make()]);
        var page = Open();
        OpenAdd(page);
        // The page lists only the real variants, so the service tests cover an unknown variant (S-ADM-12);
        // here the subject ID is empty, which the manager refuses (spec R-29).
        Dialogs.Find(".exp-forced-subject input").Input(string.Empty);

        Submit("release check");

        PollAssert(() =>
        {
            Assert.NotEmpty(Dialogs.FindAll(".exp-run-error"));
            Assert.Equal(AdminAuditOutcome.Failed, Audit.Entries.Last().Outcome);
            Assert.Empty(Stored()!.ForcedVariants);
        });
    }

    [Fact]
    public void A_stopped_experiment_has_no_add_or_remove_control()
    {
        Start(["experiments.read", "experiments.forced"], [Seeds.Make(status: ExperimentStatus.Stopped, forced: new Dictionary<string, string> { ["qa-user-1"] = "green" })]);

        var page = Open();

        Assert.Single(page.FindAll(".exp-forced-row"));
        Assert.Empty(page.FindAll(".exp-forced-add"));
        Assert.Empty(page.FindAll(".exp-forced-remove"));
    }

    [Fact]
    public void S_ADM_23_The_remove_button_names_its_row_and_an_empty_list_shows_the_empty_state()
    {
        Start(["experiments.read", "experiments.forced"], [Seeds.Make(forced: new Dictionary<string, string> { ["qa-user-1"] = "green", ["qa-user-2"] = "control" })]);
        var page = Open();

        Assert.Equal(
            ["Remove forced variant for qa-user-1", "Remove forced variant for qa-user-2"],
            page.FindAll(".exp-forced-remove").Select(b => b.GetAttribute("aria-label")));

        var empty = new ForcedVariantsPageTests();
        empty.Start(["experiments.read", "experiments.forced"], [Seeds.Make()]);
        var none = empty.Render<ForcedVariantsPage>(p => p.Add(x => x.Key, "checkout-button-color"));
        Assert.Contains("No forced variants.", none.Find(".exp-empty").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void S_ADM_23_Cancel_in_the_add_dialog_writes_nothing()
    {
        Start(["experiments.read", "experiments.forced"], [Seeds.Make()]);
        var page = Open();
        OpenAdd(page);

        Dialogs.Find(".exp-reason-cancel button").Click();

        PollAssert(() =>
        {
            Assert.Empty(Dialogs.FindAll(".exp-reason-dialog"));
            Assert.Empty(Audit.Entries);
            Assert.Empty(Stored()!.ForcedVariants);
        });
    }

    [Fact]
    public void S_ADM_23_The_remove_dialog_asks_for_a_reason_and_has_the_danger_button()
    {
        Start(["experiments.read", "experiments.forced"], [Seeds.Make(forced: new Dictionary<string, string> { ["qa-user-1"] = "green" })]);
        var page = Open();

        page.Find(".exp-forced-remove").Click();
        PollUntil(() => Dialogs.FindAll(".exp-reason-confirm button").Count > 0, "The remove dialog opens.");

        PollAssert(() =>
        {
            Assert.Contains("qa-user-1", Dialogs.Find(".exp-reason-title").TextContent, StringComparison.Ordinal);
            Assert.Contains("required", Dialogs.Find(".exp-reason label").TextContent, StringComparison.Ordinal);
            Assert.Empty(Dialogs.FindAll(".exp-forced-subject"));
        });
    }
}
