using AdminKit;
using ExperimentKit.AdminKit.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.AdminKit.Tests;

public sealed class ExperimentDetailsPageTests : ModuleContext
{
    private IRenderedComponent<ExperimentDetailsPage> Open(string key = "checkout-button-color") =>
        Render<ExperimentDetailsPage>(p => p.Add(x => x.Key, key));

    private static void Reason(IRenderedComponent<ExperimentDetailsPage> page, string text) =>
        page.Find(".exp-reason textarea").Input(text);

    [Fact]
    public void S_ADM_5_The_page_shows_the_summary_the_variants_and_the_targeting()
    {
        Start(["experiments.read"], [Seeds.Make(targeting: [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA", "PL"])])])]);

        var page = Open();

        Assert.Contains("Running", page.Find(".exp-status").TextContent, StringComparison.Ordinal);
        Assert.Equal(2, page.FindAll(".exp-variant-row").Count);
        Assert.Contains("country In [UA, PL]", page.Find(".exp-rule").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void S_ADM_1_A_read_only_admin_sees_no_status_action()
    {
        Start(["experiments.read"], [Seeds.Make()]);

        var page = Open();

        Assert.Empty(page.FindAll(".exp-action"));
        Assert.Empty(page.FindAll(".exp-edit"));
    }

    [Fact]
    public void S_ADM_2_Stop_with_a_reason_stops_the_experiment_and_audits_it()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make()]);
        var page = Open();

        page.Find(".exp-action-stop").Click();
        Reason(page, "the test is over");
        page.Find(".exp-reason-confirm").Click();

        page.WaitForAssertion(() => Assert.Contains("Stopped", page.Find(".exp-status").TextContent, StringComparison.Ordinal));
        Assert.Equal(ExperimentStatus.Stopped, Stored()!.Status);
        Assert.Equal(2, Audit.Entries.Count);
        Assert.Equal("the test is over", Audit.Entries[1].Reason);
        Assert.Empty(page.FindAll(".exp-action"));
    }

    [Fact]
    public void S_ADM_6_Stop_with_an_empty_reason_does_not_run_and_writes_no_audit_entry()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make(status: ExperimentStatus.Paused)]);
        var page = Open();

        page.Find(".exp-action-stop").Click();
        Reason(page, "   ");
        page.Find(".exp-reason-confirm").Click();

        Assert.Contains("A reason is required.", page.Find(".exp-reason-error").TextContent, StringComparison.Ordinal);
        Assert.Equal(ExperimentStatus.Paused, Stored()!.Status);
        Assert.Empty(Audit.Entries);
    }

    [Fact]
    public void S_ADM_6_Reshuffle_without_a_reason_does_not_run_and_with_a_reason_runs()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make(status: ExperimentStatus.Paused)]);
        var page = Open();

        page.Find(".exp-action-reshuffle").Click();
        page.Find(".exp-reason-confirm").Click();
        Assert.Empty(Audit.Entries);
        Assert.Equal(1, Stored()!.Epoch);

        Reason(page, "new buckets for the next phase");
        page.Find(".exp-reason-confirm").Click();

        page.WaitForAssertion(() => Assert.Equal(2, Stored()!.Epoch));
        Assert.Equal(2, Audit.Entries.Count);
    }

    [Fact]
    public void S_ADM_13_Apply_now_shows_with_a_notifier_and_the_edit_permission_and_runs_with_a_reason()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(version: 3)], notifier: true);
        var page = Open();

        Assert.Contains("about 30 seconds", page.Find(".exp-apply-note").TextContent, StringComparison.Ordinal);
        page.Find(".exp-action-applynow").Click();
        page.Find(".exp-reason-confirm").Click();
        Assert.Empty(Changes);
        Assert.Empty(Audit.Entries);

        Reason(page, "broadcast the change");
        page.Find(".exp-reason-confirm").Click();

        page.WaitForAssertion(() => Assert.Contains("Version: 4", page.Find(".exp-version").TextContent, StringComparison.Ordinal));
        var change = Assert.Single(Changes);
        Assert.Equal(AssignmentsChangeKind.AppliedNow, change.Kind);
        Assert.Equal([AdminAuditOutcome.Attempted, AdminAuditOutcome.Succeeded], Audit.Entries.Select(e => e.Outcome));
    }

    [Fact]
    public void S_ADM_13_Apply_now_does_not_show_without_a_notifier_or_without_the_edit_permission()
    {
        Start(AllPermissions(), [Seeds.Make()], notifier: false);
        Assert.Empty(Open().FindAll(".exp-action-applynow"));
        Assert.Empty(Open().FindAll(".exp-apply-note"));
    }

    [Fact]
    public void S_ADM_13_Apply_now_does_not_show_to_an_admin_without_the_edit_permission()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make()], notifier: true);

        Assert.Empty(Open().FindAll(".exp-action-applynow"));
    }

    [Fact]
    public void A_stale_page_shows_the_conflict_message_and_reloads()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make(version: 3)]);
        var page = Open();
        PauseBehindThePage();

        page.Find(".exp-action-stop").Click();
        Reason(page, "a reason");
        page.Find(".exp-reason-confirm").Click();

        page.WaitForAssertion(() => Assert.Contains("changed since this page read it", page.Find(".exp-error").TextContent, StringComparison.Ordinal));
        Assert.Contains("Paused", page.Find(".exp-status").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Delete_draft_removes_the_experiment_and_goes_back_to_the_list()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make(status: ExperimentStatus.Draft, version: 1)]);
        var page = Open();

        page.Find(".exp-action-delete").Click();
        page.Find(".exp-reason-confirm").Click();

        page.WaitForAssertion(() => Assert.Null(Stored()));
        Assert.EndsWith("/experiments", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    private static string[] AllPermissions() => Seeds.AllPermissions;
}
