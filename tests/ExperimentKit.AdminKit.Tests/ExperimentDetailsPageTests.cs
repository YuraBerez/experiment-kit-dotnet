using AdminKit;
using ExperimentKit.AdminKit.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.AdminKit.Tests;

public sealed class ExperimentDetailsPageTests : ModuleContext
{
    private IRenderedComponent<ExperimentDetailsPage> Open(string key = "checkout-button-color") =>
        Render<ExperimentDetailsPage>(p => p.Add(x => x.Key, key));

    private void Reason(string text) => Dialogs.Find(".exp-reason textarea").Input(text);

    private void Confirm() => Dialogs.Find(".exp-reason-confirm button").Click();

    private void OpenAction(IRenderedComponent<ExperimentDetailsPage> page, string action)
    {
        page.Find(".exp-action-" + action + " button").Click();
        PollUntil(() => Dialogs.FindAll(".exp-reason-confirm button").Count > 0, "The confirm dialog opens.");
    }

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

        OpenAction(page, "stop");
        Reason("the test is over");
        Confirm();

        PollAssert(() =>
        {
            Assert.Contains("Stopped", page.Find(".exp-status").TextContent, StringComparison.Ordinal);
            Assert.Equal(ExperimentStatus.Stopped, Stored()!.Status);
            Assert.Equal(2, Audit.Entries.Count);
            Assert.Equal("the test is over", Audit.Entries[1].Reason);
            Assert.Empty(page.FindAll(".exp-action"));
        });
    }

    [Fact]
    public void S_ADM_6_Stop_with_an_empty_reason_does_not_run_and_writes_no_audit_entry()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make(status: ExperimentStatus.Paused)]);
        var page = Open();

        OpenAction(page, "stop");
        Reason("   ");
        Confirm();

        PollAssert(() =>
        {
            Assert.Contains("A reason is required.", Dialogs.Find(".exp-reason-error").TextContent, StringComparison.Ordinal);
            Assert.Equal(ExperimentStatus.Paused, Stored()!.Status);
            Assert.Empty(Audit.Entries);
        });
    }

    [Fact]
    public void S_ADM_6_Reshuffle_without_a_reason_does_not_run_and_with_a_reason_runs()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make(status: ExperimentStatus.Paused)]);
        var page = Open();

        OpenAction(page, "reshuffle");
        Confirm();
        PollAssert(() =>
        {
            Assert.NotEmpty(Dialogs.FindAll(".exp-reason-error"));
            Assert.Empty(Audit.Entries);
            Assert.Equal(1, Stored()!.Epoch);
        });

        Reason("new buckets for the next phase");
        Confirm();

        PollAssert(() =>
        {
            Assert.Equal(2, Stored()!.Epoch);
            Assert.Equal(2, Audit.Entries.Count);
        });
    }

    [Fact]
    public void S_ADM_13_Apply_now_shows_with_a_notifier_and_the_edit_permission_and_runs_with_a_reason()
    {
        Start(["experiments.read", "experiments.edit"], [Seeds.Make(version: 3)], notifier: true);
        var page = Open();

        Assert.Contains("about 30 seconds", page.Find(".exp-apply-note").TextContent, StringComparison.Ordinal);
        OpenAction(page, "applynow");
        Confirm();
        PollAssert(() =>
        {
            Assert.NotEmpty(Dialogs.FindAll(".exp-reason-error"));
            Assert.Empty(Changes);
            Assert.Empty(Audit.Entries);
        });

        Reason("broadcast the change");
        Confirm();

        PollAssert(() =>
        {
            Assert.Contains("Version: 4", page.Find(".exp-version").TextContent, StringComparison.Ordinal);
            var change = Assert.Single(Changes);
            Assert.Equal(AssignmentsChangeKind.AppliedNow, change.Kind);
            Assert.Equal([AdminAuditOutcome.Attempted, AdminAuditOutcome.Succeeded], Audit.Entries.Select(e => e.Outcome));
        });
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

        OpenAction(page, "stop");
        Reason("a reason");
        Confirm();

        PollAssert(() =>
        {
            Assert.Contains("changed since this page read it", page.Find(".exp-error").TextContent, StringComparison.Ordinal);
            Assert.Contains("Paused", page.Find(".exp-status").TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Delete_draft_removes_the_experiment_and_goes_back_to_the_list()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make(status: ExperimentStatus.Draft, version: 1)]);
        var page = Open();

        OpenAction(page, "delete");
        Confirm();

        PollAssert(() =>
        {
            Assert.Null(Stored());
            Assert.EndsWith("/experiments", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        });
    }

    private static string[] AllPermissions() => Seeds.AllPermissions;

    [Fact]
    public void S_ADM_23_The_status_shows_as_a_chip_and_the_page_has_no_inline_confirm_panel()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make(status: ExperimentStatus.Paused)]);
        var page = Open();

        Assert.NotEmpty(page.Find(".exp-status .adminkit-status-chip svg").OuterHtml);
        Assert.Equal("Paused", page.Find(".exp-status .adminkit-status-chip").TextContent.Trim());
        OpenAction(page, "stop");

        PollAssert(() =>
        {
            Assert.Empty(page.FindAll(".exp-reason"));
            Assert.Contains("Stop", Dialogs.Find(".exp-reason-confirm").TextContent, StringComparison.Ordinal);
            Assert.NotEmpty(Dialogs.FindAll(".exp-reason-description"));
        });
    }

    [Fact]
    public void S_ADM_23_Cancel_closes_the_confirm_dialog_and_changes_nothing()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make()]);
        var page = Open();
        OpenAction(page, "pause");

        Dialogs.Find(".exp-reason-cancel button").Click();

        PollAssert(() =>
        {
            Assert.Empty(Dialogs.FindAll(".exp-reason-dialog"));
            Assert.Equal(ExperimentStatus.Running, Stored()!.Status);
            Assert.Empty(Audit.Entries);
        });
    }

    [Fact]
    public void S_ADM_23_A_second_click_on_confirm_while_the_write_runs_starts_no_second_write()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make()]);
        var page = Open();
        var release = new TaskCompletionSource();
        Audit.Gate = () => release.Task;
        OpenAction(page, "pause");

        Confirm();
        Confirm();
        release.SetResult();

        PollAssert(() =>
        {
            Assert.Contains("Paused", page.Find(".exp-status").TextContent, StringComparison.Ordinal);
            Assert.Equal(ExperimentStatus.Paused, Stored()!.Status);
            Assert.Equal([AdminAuditOutcome.Attempted, AdminAuditOutcome.Succeeded], Audit.Entries.Select(e => e.Outcome));
        });
    }

    [Fact]
    public void S_ADM_23_While_a_write_runs_the_dialog_has_no_close_button_and_a_later_failure_still_shows_in_it()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make()]);
        var page = Open();
        var release = new TaskCompletionSource();
        var failure = new InvalidExperimentStateException("checkout-button-color", ExperimentStatus.Running, "pause");
        Audit.Gate = async () =>
        {
            await release.Task;
            throw failure;
        };
        OpenAction(page, "pause");
        PollAssert(() => Assert.Single(Dialogs.FindAll(".mud-button-close")));

        Confirm();

        PollAssert(() => Assert.Empty(Dialogs.FindAll(".mud-button-close")));
        release.SetResult();
        PollAssert(() =>
        {
            Assert.Equal(failure.Message, Dialogs.Find(".exp-run-error").TextContent.Trim());
            Assert.Single(Dialogs.FindAll(".exp-reason-dialog"));
            Assert.Single(Dialogs.FindAll(".mud-button-close"));
            Assert.Equal(ExperimentStatus.Running, Stored()!.Status);
        });
    }

    [Fact]
    public void S_ADM_23_Pause_takes_an_optional_reason_and_runs_without_one()
    {
        Start(["experiments.read", "experiments.lifecycle"], [Seeds.Make()]);
        var page = Open();

        OpenAction(page, "pause");
        Confirm();

        PollAssert(() =>
        {
            Assert.Contains("Paused", page.Find(".exp-status").TextContent, StringComparison.Ordinal);
            Assert.Equal(ExperimentStatus.Paused, Stored()!.Status);
        });
    }

    [Fact]
    public void S_ADM_23_An_unknown_experiment_shows_the_empty_state_with_a_way_back()
    {
        Start(["experiments.read"], [Seeds.Make()]);

        var page = Open("missing-key");

        Assert.Contains("does not exist", page.Find(".exp-empty").TextContent, StringComparison.Ordinal);
        Assert.EndsWith("experiments", page.Find(".exp-empty a").GetAttribute("href"), StringComparison.Ordinal);
    }

    [Fact]
    public void S_ADM_23_The_variants_table_has_row_headers_for_the_small_screen_cards()
    {
        Start(["experiments.read"], [Seeds.Make()]);

        var page = Open();

        Assert.Equal(["control", "green"], page.FindAll(".exp-variant-row th[scope=row]").Select(h => h.TextContent.Trim()));
        Assert.All(page.FindAll(".exp-variant-row td"), td => Assert.False(string.IsNullOrEmpty(td.GetAttribute("data-label"))));
    }
}
