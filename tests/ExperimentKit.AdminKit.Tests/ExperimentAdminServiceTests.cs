using AdminKit;
using ExperimentKit.AdminKit.Internal;

namespace ExperimentKit.AdminKit.Tests;

public class ExperimentAdminServiceTests
{
    private static readonly string[] Lifecycle = ["experiments.read", "experiments.lifecycle"];

    [Fact]
    public async Task S_ADM_2_Stop_with_a_reason_stops_the_experiment_and_writes_one_audit_entry_with_the_reason()
    {
        var h = new ServiceHarness(Lifecycle, [Seeds.Make(version: 3)]);

        var stopped = await h.Admin.StopAsync("checkout-button-color", 3, "  the test is over  ", default);

        Assert.Equal(ExperimentStatus.Stopped, stopped.Status);
        Assert.Collection(
            h.Audit.Entries,
            attempted => Assert.Equal(("experiments.stop", AdminAuditOutcome.Attempted, "the test is over"), (attempted.Action, attempted.Outcome, attempted.Reason)),
            succeeded =>
            {
                Assert.Equal(("experiments.stop", AdminAuditOutcome.Succeeded, "the test is over"), (succeeded.Action, succeeded.Outcome, succeeded.Reason));
                Assert.Equal("checkout-button-color", succeeded.TargetId);
            });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task S_ADM_6_Stop_and_reshuffle_without_a_reason_do_not_run_and_write_no_audit_entry(string? reason)
    {
        var h = new ServiceHarness(Lifecycle, [Seeds.Make(status: ExperimentStatus.Paused, version: 3)]);

        await Assert.ThrowsAsync<ExperimentAdminInputException>(() => h.Admin.StopAsync("checkout-button-color", 3, reason, default));
        await Assert.ThrowsAsync<ExperimentAdminInputException>(() => h.Admin.ReshuffleAsync("checkout-button-color", 3, reason, default));

        Assert.Empty(h.Audit.Entries);
        var unchanged = (await h.Manager.GetAsync("checkout-button-color"))!;
        Assert.Equal((ExperimentStatus.Paused, 3, 1), (unchanged.Status, unchanged.Version, unchanged.Epoch));
    }

    [Fact]
    public async Task S_ADM_6_Start_needs_no_reason_and_is_still_audited()
    {
        var h = new ServiceHarness(Lifecycle, [Seeds.Make(status: ExperimentStatus.Draft, version: 1)]);

        var started = await h.Admin.StartAsync("checkout-button-color", 1, null, default);

        Assert.Equal(ExperimentStatus.Running, started.Status);
        Assert.Equal(2, h.Audit.Entries.Count);
        Assert.All(h.Audit.Entries, e => Assert.Null(e.Reason));
    }

    [Fact]
    public async Task S_ADM_2_Without_the_lifecycle_permission_the_service_throws_and_changes_nothing()
    {
        var h = new ServiceHarness(["experiments.read", "experiments.edit"], [Seeds.Make()]);

        await Assert.ThrowsAsync<AdminForbiddenException>(() => h.Admin.StopAsync("checkout-button-color", 3, "a reason", default));

        Assert.Empty(h.Audit.Entries);
        Assert.Equal(ExperimentStatus.Running, (await h.Manager.GetAsync("checkout-button-color"))!.Status);
    }

    [Fact]
    public async Task S_ADM_13_Apply_now_increments_the_version_calls_the_notifier_once_and_audits_with_the_reason()
    {
        var h = new ServiceHarness(["experiments.read", "experiments.edit"], [Seeds.Make(version: 3)], notifier: true);

        var applied = await h.Admin.ApplyNowAsync("checkout-button-color", 3, "broadcast the change", default);

        Assert.Equal(4, applied.Version);
        var change = Assert.Single(h.Log.Events);
        Assert.Equal(AssignmentsChangeKind.AppliedNow, change.Kind);
        Assert.Equal([AdminAuditOutcome.Attempted, AdminAuditOutcome.Succeeded], h.Audit.Entries.Select(e => e.Outcome));
        Assert.All(h.Audit.Entries, e => Assert.Equal(("experiments.apply_now", "broadcast the change"), (e.Action, e.Reason)));
    }

    [Fact]
    public async Task S_ADM_13_Apply_now_with_an_empty_reason_does_not_run_and_does_not_call_the_notifier()
    {
        var h = new ServiceHarness(["experiments.edit"], [Seeds.Make(version: 3)], notifier: true);

        await Assert.ThrowsAsync<ExperimentAdminInputException>(() => h.Admin.ApplyNowAsync("checkout-button-color", 3, " ", default));

        Assert.Empty(h.Log.Events);
        Assert.Empty(h.Audit.Entries);
        Assert.Equal(3, (await h.Manager.GetAsync("checkout-button-color"))!.Version);
    }

    [Fact]
    public async Task S_ADM_13_Apply_now_needs_the_edit_permission()
    {
        var h = new ServiceHarness(["experiments.read", "experiments.lifecycle"], [Seeds.Make()], notifier: true);

        await Assert.ThrowsAsync<AdminForbiddenException>(() => h.Admin.ApplyNowAsync("checkout-button-color", 3, "a reason", default));

        Assert.Empty(h.Log.Events);
        Assert.Empty(h.Audit.Entries);
    }

    [Fact]
    public async Task Create_update_and_delete_draft_are_audited_with_their_permission()
    {
        var h = new ServiceHarness(["experiments.edit", "experiments.lifecycle"]);
        var definition = new ExperimentDefinition
        {
            Key = "new-flow",
            Name = "New flow",
            TrafficBasisPoints = 10000,
            Variants = [new Variant("control", 5000), new Variant("treatment", 5000)],
        };

        var created = await h.Admin.CreateAsync(definition, null, default);
        var updated = await h.Admin.UpdateAsync(definition with { Name = "New flow v2" }, created.Version, null, default);
        await h.Admin.DeleteDraftAsync("new-flow", updated.Version, null, default);

        Assert.Equal(["experiments.create", "experiments.create", "experiments.update", "experiments.update", "experiments.delete", "experiments.delete"], h.Audit.Entries.Select(e => e.Action));
        Assert.Null(await h.Manager.GetAsync("new-flow"));
    }

    [Fact]
    public async Task S_ADM_6_Create_and_update_take_an_optional_reason_that_goes_into_the_audit_entries()
    {
        var h = new ServiceHarness(["experiments.edit"]);
        var definition = new ExperimentDefinition
        {
            Key = "new-flow",
            Name = "New flow",
            TrafficBasisPoints = 10000,
            Variants = [new Variant("control", 5000), new Variant("treatment", 5000)],
        };

        var created = await h.Admin.CreateAsync(definition, " ticket 5 ", default);
        await h.Admin.UpdateAsync(definition with { Name = "v2" }, created.Version, null, default);

        Assert.Equal(["ticket 5", "ticket 5", null, null], h.Audit.Entries.Select(e => e.Reason));
        await Assert.ThrowsAsync<ExperimentAdminInputException>(() => h.Admin.UpdateAsync(definition, 2, new string('x', 1001), default));
        Assert.Equal(4, h.Audit.Entries.Count);
    }
}
