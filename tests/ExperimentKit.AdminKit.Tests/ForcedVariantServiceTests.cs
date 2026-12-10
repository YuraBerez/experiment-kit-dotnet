using AdminKit;
using ExperimentKit.AdminKit.Internal;

namespace ExperimentKit.AdminKit.Tests;

public class ForcedVariantServiceTests
{
    private static readonly string[] Forced = ["experiments.read", "experiments.forced"];

    [Fact]
    public async Task S_ADM_8_Set_calls_the_manager_with_the_row_version_and_audits_before_and_after()
    {
        var h = new ServiceHarness(Forced, [Seeds.Make(version: 3)]);
        var row = (await h.Manager.GetAsync("checkout-button-color"))!;

        var changed = await h.Forced.SetAsync(row, "user-42", "green", "support case 17", default);

        Assert.Equal(4, changed.Version);
        Assert.Equal("green", changed.ForcedVariants["user-42"]);
        var evaluated = await h.Evaluator.EvaluateAsync("checkout-button-color", new ExperimentSubject("user-42"));
        Assert.Equal("green", evaluated.VariantKey);
        Assert.Equal(AssignmentReason.Forced, evaluated.Reason);
        Assert.Collection(
            h.Audit.Entries,
            attempted =>
            {
                Assert.Equal(("experiments.forced.set", "checkout-button-color", AdminAuditOutcome.Attempted, "support case 17"), (attempted.Action, attempted.TargetId, attempted.Outcome, attempted.Reason));
                Assert.Equal("""{"UserId":"user-42","Variant":null}""", attempted.Before);
            },
            succeeded =>
            {
                Assert.Equal(("experiments.forced.set", "checkout-button-color", AdminAuditOutcome.Succeeded, "support case 17"), (succeeded.Action, succeeded.TargetId, succeeded.Outcome, succeeded.Reason));
                Assert.Equal("""{"UserId":"user-42","Variant":null}""", succeeded.Before);
                Assert.Equal("""{"UserId":"user-42","Variant":"green"}""", succeeded.After);
            });
    }

    [Fact]
    public async Task S_ADM_9_Remove_audits_the_forced_variant_before_and_none_after()
    {
        var h = new ServiceHarness(Forced, [Seeds.Make(forced: new Dictionary<string, string> { ["user-42"] = "green" })]);
        var row = (await h.Manager.GetAsync("checkout-button-color"))!;

        var changed = await h.Forced.RemoveAsync(row, "user-42", " stop the QA run ", default);

        Assert.DoesNotContain("user-42", changed.ForcedVariants.Keys);
        Assert.Collection(
            h.Audit.Entries,
            attempted => Assert.Equal("""{"UserId":"user-42","Variant":"green"}""", attempted.Before),
            succeeded =>
            {
                Assert.Equal(("experiments.forced.remove", AdminAuditOutcome.Succeeded, "stop the QA run"), (succeeded.Action, succeeded.Outcome, succeeded.Reason));
                Assert.Equal("""{"UserId":"user-42","Variant":"green"}""", succeeded.Before);
                Assert.Equal("""{"UserId":"user-42","Variant":null}""", succeeded.After);
            });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    public async Task S_ADM_10_An_empty_reason_runs_nothing_and_writes_no_audit_entry(string? reason)
    {
        var h = new ServiceHarness(Forced, [Seeds.Make(forced: new Dictionary<string, string> { ["user-42"] = "green" })]);
        var row = (await h.Manager.GetAsync("checkout-button-color"))!;

        await Assert.ThrowsAsync<ExperimentAdminInputException>(() => h.Forced.SetAsync(row, "user-1", "green", reason, default));
        await Assert.ThrowsAsync<ExperimentAdminInputException>(() => h.Forced.RemoveAsync(row, "user-42", reason, default));

        Assert.Empty(h.Audit.Entries);
        Assert.Equal(row, await h.Manager.GetAsync("checkout-button-color"));
    }

    [Fact]
    public async Task S_ADM_10_A_reason_of_1001_characters_is_refused_and_1000_is_accepted()
    {
        var h = new ServiceHarness(Forced, [Seeds.Make()]);
        var row = (await h.Manager.GetAsync("checkout-button-color"))!;

        await Assert.ThrowsAsync<ExperimentAdminInputException>(() => h.Forced.SetAsync(row, "user-1", "green", new string('x', 1001), default));
        Assert.Empty(h.Audit.Entries);

        await h.Forced.SetAsync(row, "user-1", "green", new string('x', 1000), default);
        Assert.Equal(2, h.Audit.Entries.Count);
    }

    [Fact]
    public async Task S_ADM_11_Without_the_forced_permission_the_service_throws_and_changes_nothing()
    {
        var h = new ServiceHarness(["experiments.read", "experiments.edit"], [Seeds.Make()]);
        var row = (await h.Manager.GetAsync("checkout-button-color"))!;

        await Assert.ThrowsAsync<AdminForbiddenException>(() => h.Forced.SetAsync(row, "user-1", "green", "a reason", default));
        await Assert.ThrowsAsync<AdminForbiddenException>(() => h.Forced.RemoveAsync(row, "user-1", "a reason", default));

        Assert.Empty(h.Audit.Entries);
        Assert.Equal(row, await h.Manager.GetAsync("checkout-button-color"));
    }

    [Fact]
    public async Task S_ADM_12_An_unknown_variant_is_audited_as_failed_and_changes_nothing()
    {
        var h = new ServiceHarness(Forced, [Seeds.Make()]);
        var row = (await h.Manager.GetAsync("checkout-button-color"))!;

        await Assert.ThrowsAsync<ExperimentValidationException>(() => h.Forced.SetAsync(row, "user-1", "blue", "a reason", default));

        Assert.Equal([AdminAuditOutcome.Attempted, AdminAuditOutcome.Failed], h.Audit.Entries.Select(e => e.Outcome));
        Assert.Equal(row, await h.Manager.GetAsync("checkout-button-color"));
    }

    [Fact]
    public async Task S_ADM_12_The_1001st_forced_variant_is_a_validation_error_and_a_failed_entry()
    {
        var many = Enumerable.Range(0, 1000).ToDictionary(i => "subject-" + i, _ => "green");
        var h = new ServiceHarness(Forced, [Seeds.Make(forced: many)]);
        var row = (await h.Manager.GetAsync("checkout-button-color"))!;

        await Assert.ThrowsAsync<ExperimentValidationException>(() => h.Forced.SetAsync(row, "one-more", "green", "a reason", default));

        Assert.Equal(AdminAuditOutcome.Failed, h.Audit.Entries.Last().Outcome);
        Assert.Equal(1000, (await h.Manager.GetAsync("checkout-button-color"))!.ForcedVariants.Count);
    }

    [Fact]
    public async Task S_ADM_12_A_stale_row_version_is_a_conflict_and_changes_nothing()
    {
        var h = new ServiceHarness(Forced, [Seeds.Make(version: 4)]);
        var stale = Seeds.Make(version: 3);

        await Assert.ThrowsAsync<ExperimentConcurrencyException>(() => h.Forced.SetAsync(stale, "user-1", "green", "a reason", default));

        Assert.Empty((await h.Manager.GetAsync("checkout-button-color"))!.ForcedVariants);
        Assert.Equal(AdminAuditOutcome.Failed, h.Audit.Entries.Last().Outcome);
    }
}
