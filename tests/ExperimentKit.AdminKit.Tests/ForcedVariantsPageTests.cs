using AdminKit;
using ExperimentKit.AdminKit.Pages;

namespace ExperimentKit.AdminKit.Tests;

public sealed class ForcedVariantsPageTests : ModuleContext
{
    private IRenderedComponent<ForcedVariantsPage> Open() =>
        Render<ForcedVariantsPage>(p => p.Add(x => x.Key, "checkout-button-color"));

    private static void Submit(IRenderedComponent<ForcedVariantsPage> page, string reason)
    {
        page.Find(".exp-reason textarea").Input(reason);
        page.Find(".exp-reason-confirm").Click();
    }

    [Fact]
    public void S_ADM_15_Add_sets_the_forced_variant_with_the_page_version_and_audits_it_like_the_tab()
    {
        Start(["experiments.read", "experiments.forced"], [Seeds.Make(version: 3)]);
        var page = Open();

        page.Find(".exp-forced-add").Click();
        page.Find(".exp-forced-subject input").Input("qa-user-1");
        page.Find("#exp-forced-variant").Change("green");
        Submit(page, "release check");

        page.WaitForAssertion(() => Assert.Contains("qa-user-1", page.Find(".exp-forced-table").TextContent, StringComparison.Ordinal));
        Assert.Equal(4, Stored()!.Version);
        Assert.Equal(["experiments.forced.set", "experiments.forced.set"], Audit.Entries.Select(e => e.Action));
        Assert.All(Audit.Entries, e => Assert.Equal("release check", e.Reason));
        Assert.Equal("""{"UserId":"qa-user-1","Variant":null}""", Audit.Entries[1].Before);
        Assert.Equal("""{"UserId":"qa-user-1","Variant":"green"}""", Audit.Entries[1].After);
    }

    [Fact]
    public void S_ADM_15_Remove_deletes_the_row_and_audits_the_variant_before_and_none_after()
    {
        Start(["experiments.read", "experiments.forced"], [Seeds.Make(forced: new Dictionary<string, string> { ["qa-user-1"] = "green" })]);
        var page = Open();

        page.Find(".exp-forced-remove").Click();
        Submit(page, "release check done");

        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".exp-forced-row")));
        Assert.Empty(Stored()!.ForcedVariants);
        Assert.Equal(["experiments.forced.remove", "experiments.forced.remove"], Audit.Entries.Select(e => e.Action));
        Assert.Equal("""{"UserId":"qa-user-1","Variant":"green"}""", Audit.Entries[1].Before);
        Assert.Equal("""{"UserId":"qa-user-1","Variant":null}""", Audit.Entries[1].After);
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
        page.Find(".exp-forced-add").Click();
        page.Find(".exp-forced-subject input").Input("qa-user-1");

        Submit(page, "");
        Submit(page, "   ");
        Submit(page, new string('x', 1001));

        Assert.Empty(Audit.Entries);
        Assert.Empty(Stored()!.ForcedVariants);
    }

    [Fact]
    public void S_ADM_16_An_invalid_subject_shows_the_validation_error_and_a_failed_entry()
    {
        Start(["experiments.read", "experiments.forced"], [Seeds.Make()]);
        var page = Open();
        page.Find(".exp-forced-add").Click();
        // The page lists only the real variants, so the service tests cover an unknown variant (S-ADM-12);
        // here the subject ID is empty, which the manager refuses (spec R-29).
        page.Find(".exp-forced-subject input").Input(string.Empty);

        Submit(page, "release check");

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(".exp-forced-error")));
        Assert.Equal(AdminAuditOutcome.Failed, Audit.Entries.Last().Outcome);
        Assert.Empty(Stored()!.ForcedVariants);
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
}
