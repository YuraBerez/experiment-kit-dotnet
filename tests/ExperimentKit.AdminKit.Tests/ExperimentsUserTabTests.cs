using AdminKit;
using ExperimentKit.AdminKit.Internal;
using ExperimentKit.AdminKit.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.AdminKit.Tests;

public sealed class ExperimentsUserTabTests : ModuleContext
{
    private static readonly AdminUserRef User42 = new("customer", "user-42");

    private static readonly TargetingRule[] Ukraine = [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA"])])];

    private static IEnumerable<Experiment> TabSeed() =>
    [
        Seeds.Make("a-assigned", ExperimentStatus.Running),
        Seeds.Make("b-forced", ExperimentStatus.Draft, forced: new Dictionary<string, string> { ["user-42"] = "green" }),
        Seeds.Make("c-targeted", ExperimentStatus.Running, targeting: Ukraine),
        Seeds.Make("d-stopped", ExperimentStatus.Stopped),
    ];

    private IRenderedComponent<ExperimentsUserTab> OpenTab(AdminUserRef? user = null) =>
        Render<ExperimentsUserTab>(p => p.Add(x => x.User, user ?? User42));

    private static AngleSharp.Dom.IElement Row(IRenderedComponent<ExperimentsUserTab> tab, string key) =>
        tab.FindAll(".exp-user-row").Single(r => r.TextContent.Contains(key, StringComparison.Ordinal));

    // Opens the dialog of a row button and waits until the dialog shows.
    private void OpenDialog(IRenderedComponent<ExperimentsUserTab> tab, string key, string button)
    {
        Row(tab, key).QuerySelector(button)!.Click();
        PollUntil(() => Dialogs.FindAll(".exp-reason textarea").Count > 0, "The dialog opens.");
    }

    [Fact]
    public void S_ADM_7_The_tab_lists_the_experiments_where_the_user_has_a_variant()
    {
        Start(["experiments.read"], TabSeed());

        var tab = OpenTab();

        Assert.Equal(2, tab.FindAll(".exp-user-row").Count);
        Assert.Contains("Assigned", Row(tab, "a-assigned").TextContent, StringComparison.Ordinal);
        var forced = Row(tab, "b-forced");
        Assert.Contains("Forced", forced.TextContent, StringComparison.Ordinal);
        Assert.Contains("green", forced.QuerySelector(".exp-user-variant")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void S_ADM_7_Show_all_adds_the_experiments_without_a_variant_and_never_a_stopped_one()
    {
        Start(["experiments.read"], TabSeed());
        var tab = OpenTab();

        tab.Find(".exp-show-all input").Change(true);

        PollAssert(() =>
        {
            Assert.Equal(3, tab.FindAll(".exp-user-row").Count);
            Assert.Contains("Not targeted", Row(tab, "c-targeted").TextContent, StringComparison.Ordinal);
            Assert.DoesNotContain("d-stopped", tab.Markup, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void S_ADM_7_The_tab_is_registered_for_the_read_permission_and_the_user_type()
    {
        // The tab shows only for an admin with experiments.read and only for the user type of the option:
        // AdminKit applies both from the registration (docs/modules.md, rule 9).
        var module = new Internal.ExperimentsModule(new ExperimentKitAdminOptions { UserType = "customer" });
        var builder = new RecordingModuleBuilder();

        module.Configure(builder);

        Assert.Equal(("ExperimentsTab", "experiments.read", "customer"), builder.UserTab);
        var other = new RecordingModuleBuilder();
        new Internal.ExperimentsModule(new ExperimentKitAdminOptions()).Configure(other);
        Assert.Equal(("ExperimentsTab", "experiments.read", null), other.UserTab);
    }

    [Fact]
    public void S_ADM_7_Without_the_read_permission_the_service_denies_the_data()
    {
        Start([], TabSeed());

        Assert.ThrowsAny<Exception>(() => OpenTab());
    }

    [Fact]
    public void S_ADM_8_Set_variant_changes_the_row_and_audits_it()
    {
        Start(["experiments.read", "experiments.forced"], TabSeed());
        var tab = OpenTab();

        OpenDialog(tab, "a-assigned", ".exp-user-set");
        Pick(Dialogs, ".exp-forced-variant", "green");
        Submit("support case 17");

        PollAssert(() =>
        {
            var row = Row(tab, "a-assigned");
            Assert.Contains("Forced", row.TextContent, StringComparison.Ordinal);
            Assert.Contains("green", row.QuerySelector(".exp-user-variant")!.TextContent, StringComparison.Ordinal);
            Assert.Equal("green", Stored("a-assigned")!.ForcedVariants["user-42"]);
            Assert.Equal(4, Stored("a-assigned")!.Version);
            Assert.Equal([AdminAuditOutcome.Attempted, AdminAuditOutcome.Succeeded], Audit.Entries.Select(e => e.Outcome));
            Assert.All(Audit.Entries, e => Assert.Equal("support case 17", e.Reason));
        });
        Assert.Empty(Sink.Events);
    }

    [Fact]
    public void S_ADM_8_An_evaluation_in_the_same_process_gives_the_new_variant_at_once()
    {
        Start(["experiments.read", "experiments.forced"], TabSeed());
        var tab = OpenTab();

        OpenDialog(tab, "a-assigned", ".exp-user-set");
        Pick(Dialogs, ".exp-forced-variant", "green");
        Submit("support case 17");

        var evaluator = Services.GetRequiredService<IExperimentEvaluator>();
        PollAssert(() =>
        {
            var assignment = evaluator.EvaluateAsync("a-assigned", new ExperimentSubject("user-42")).GetAwaiter().GetResult();
            Assert.Equal(("green", AssignmentReason.Forced), (assignment.VariantKey, assignment.Reason));
        });
    }

    [Fact]
    public void S_ADM_9_Remove_forced_variant_shows_the_variant_of_the_normal_rules()
    {
        Start(["experiments.read", "experiments.forced"], TabSeed());
        var tab = OpenTab();

        OpenDialog(tab, "b-forced", ".exp-user-remove");
        Submit("QA is done");

        PollAssert(() =>
        {
            Assert.DoesNotContain("b-forced", string.Join(' ', tab.FindAll(".exp-user-row").Select(r => r.TextContent)), StringComparison.Ordinal);
            Assert.Empty(Stored("b-forced")!.ForcedVariants);
            Assert.Equal("""{"UserId":"user-42","Variant":"green"}""", Audit.Entries[1].Before);
            Assert.Equal("""{"UserId":"user-42","Variant":null}""", Audit.Entries[1].After);
            Assert.Empty(tab.FindAll(".exp-user-remove"));
        });
    }

    [Fact]
    public void S_ADM_10_An_empty_reason_does_not_run_the_action_and_writes_no_audit_entry()
    {
        Start(["experiments.read", "experiments.forced"], TabSeed());
        var tab = OpenTab();

        OpenDialog(tab, "b-forced", ".exp-user-remove");
        Submit("   ");

        PollAssert(() =>
        {
            Assert.Contains("A reason is required.", Dialogs.Find(".exp-reason-error").TextContent, StringComparison.Ordinal);
            Assert.NotEmpty(Stored("b-forced")!.ForcedVariants);
            Assert.Empty(Audit.Entries);
        });

        Submit(new string('x', 1001));
        PollAssert(() =>
        {
            Assert.Contains("more than 1000", Dialogs.Find(".exp-reason-error").TextContent, StringComparison.Ordinal);
            Assert.Empty(Audit.Entries);
        });
    }

    [Fact]
    public void S_ADM_11_Without_the_forced_permission_the_table_shows_and_the_controls_do_not()
    {
        Start(["experiments.read"], TabSeed());

        var tab = OpenTab();

        Assert.Equal(2, tab.FindAll(".exp-user-row").Count);
        Assert.Empty(tab.FindAll(".exp-user-set"));
        Assert.Empty(tab.FindAll(".exp-user-remove"));
    }

    [Fact]
    public void S_ADM_12_The_1001st_forced_variant_shows_the_validation_error_and_a_failed_audit_entry()
    {
        var many = Enumerable.Range(0, 1000).ToDictionary(i => "subject-" + i, _ => "green");
        Start(["experiments.read", "experiments.forced"], [Seeds.Make("full", forced: many)]);
        var tab = OpenTab();

        tab.Find(".exp-user-set").Click();
        Submit("one more");

        PollAssert(() =>
        {
            Assert.NotEmpty(Dialogs.FindAll(".exp-run-error"));
            Assert.Equal(AdminAuditOutcome.Failed, Audit.Entries.Last().Outcome);
            Assert.Equal(1000, Stored("full")!.ForcedVariants.Count);
        });
    }

    [Fact]
    public void S_ADM_12_A_stale_row_shows_the_conflict_message_and_reloads_the_table()
    {
        Start(["experiments.read", "experiments.forced"], [Seeds.Make("alpha", version: 3)]);
        var tab = OpenTab();
        tab.Find(".exp-user-set").Click();
        PollUntil(() => Dialogs.FindAll(".exp-reason textarea").Count > 0, "The dialog opens.");
        PauseBehindThePage("alpha");

        Submit("support case 17");

        PollAssert(() =>
        {
            Assert.Contains("changed since this page read it", tab.Find(".exp-error").TextContent, StringComparison.Ordinal);
            Assert.Empty(Stored("alpha")!.ForcedVariants);
        });
        PollUntil(() => Dialogs.FindAll(".exp-reason-dialog").Count == 0, "The dialog closes on a conflict.");
        // The table was loaded again: the experiment is paused now, so it shows only with "Show all experiments".
        PollAssert(() => Assert.Empty(tab.FindAll(".exp-user-row")));
        tab.Find(".exp-show-all input").Change(true);
        PollAssert(() => Assert.Contains("Paused", tab.Find(".exp-user-row").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void S_ADM_14_Without_a_callback_a_targeted_experiment_is_not_targeted_and_a_note_shows()
    {
        Start(["experiments.read"], TabSeed());
        var tab = OpenTab();

        tab.Find(".exp-show-all input").Change(true);

        PollAssert(() =>
        {
            Assert.Contains("Not targeted", Row(tab, "c-targeted").TextContent, StringComparison.Ordinal);
            Assert.Contains("No subject callback", tab.Find(".exp-subject-note").TextContent, StringComparison.Ordinal);
            Assert.Contains("Forced", Row(tab, "b-forced").TextContent, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void S_ADM_14_The_callback_gives_the_attributes_and_the_subject_id_that_the_tab_uses()
    {
        Start(
            ["experiments.read", "experiments.forced"],
            TabSeed(),
            configure: o => o.ResolveSubjectAsync = (user, _, _) => Task.FromResult(new ExperimentSubject("device-9") { Country = "UA" }));
        var tab = OpenTab();

        Assert.Contains("Assigned", Row(tab, "c-targeted").TextContent, StringComparison.Ordinal);
        Assert.Empty(tab.FindAll(".exp-subject-note"));
        Assert.Contains("device-9", tab.Find(".exp-subject").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("b-forced", tab.Markup, StringComparison.Ordinal);

        OpenDialog(tab, "c-targeted", ".exp-user-set");
        Pick(Dialogs, ".exp-forced-variant", "green");
        Submit("support case 17");

        PollAssert(() =>
        {
            Assert.Equal("green", Stored("c-targeted")!.ForcedVariants["device-9"]);
            Assert.DoesNotContain("user-42", Stored("c-targeted")!.ForcedVariants.Keys);
        });
    }

    [Fact]
    public void S_ADM_14_The_callback_gets_the_service_provider_of_the_request_scope()
    {
        IServiceProvider? received = null;
        Start(
            ["experiments.read", "experiments.forced"],
            TabSeed(),
            configure: o => o.ResolveSubjectAsync = (user, services, _) =>
            {
                received = services;
                return Task.FromResult(new ExperimentSubject(user.UserId));
            });

        OpenTab();

        Assert.NotNull(received);
        Assert.Same(Services.GetRequiredService<ExperimentReadService>(), received.GetRequiredService<ExperimentReadService>());
    }

    [Fact]
    public void S_ADM_23_The_row_buttons_name_the_experiment_and_the_status_is_a_chip()
    {
        Start(["experiments.read", "experiments.forced"], TabSeed());
        var tab = OpenTab();

        var set = Row(tab, "a-assigned").QuerySelector(".exp-user-set")!;
        var remove = Row(tab, "b-forced").QuerySelector(".exp-user-remove")!;

        Assert.Equal("Set variant for a-assigned", set.GetAttribute("aria-label"));
        Assert.Equal("Remove forced variant for b-forced", remove.GetAttribute("aria-label"));
        Assert.NotEmpty(Row(tab, "a-assigned").QuerySelectorAll(".adminkit-status-chip"));
    }

    [Fact]
    public void S_ADM_23_A_user_in_no_experiment_sees_the_empty_state()
    {
        Start(["experiments.read"], [Seeds.Make("only-draft", ExperimentStatus.Draft)]);

        var tab = OpenTab();

        Assert.Contains("in no experiment", tab.Find(".exp-empty").TextContent, StringComparison.Ordinal);
    }
}
