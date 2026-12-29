using ExperimentKit.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.Tests.Management;

/// <summary>S-PRIV-2 and S-PRIV-3: <c>IExperimentManager.RemoveSubjectAsync</c> (spec R-31c).</summary>
public class RemoveSubjectTests
{
    private const string Subject = "user-42";

    [Fact]
    public async Task S_PRIV_2_The_subject_is_removed_from_every_experiment_including_a_stopped_one_and_the_snapshot_refreshes()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Running, "exp-run");
        await h.SeedAsync(ExperimentStatus.Draft, "exp-draft");
        await h.SeedAsync(ExperimentStatus.Running, "exp-stopped");
        await h.Manager.SetForcedVariantAsync("exp-run", Subject, "green");
        await h.Manager.SetForcedVariantAsync("exp-draft", Subject, "green");
        await h.Manager.SetForcedVariantAsync("exp-stopped", Subject, "green");
        await h.Manager.SetForcedVariantAsync("exp-run", "user-7", "green");
        await h.Manager.StopAsync("exp-stopped");
        var refreshes = h.Refresher.Calls;
        h.Time.Advance(TimeSpan.FromHours(1));

        var keys = await h.Manager.RemoveSubjectAsync(Subject);

        Assert.Equal(["exp-run", "exp-draft", "exp-stopped"], keys);
        foreach (var key in keys)
        {
            var experiment = (await h.Manager.GetAsync(key))!;
            Assert.DoesNotContain(Subject, experiment.ForcedVariants.Keys);
            Assert.Equal(h.Time.GetUtcNow(), experiment.UpdatedAt);
        }

        Assert.Contains("user-7", (await h.Manager.GetAsync("exp-run"))!.ForcedVariants.Keys);
        Assert.Equal(3, h.Refresher.Calls - refreshes);
    }

    [Fact]
    public async Task S_PRIV_2_A_second_call_and_an_unknown_subject_return_an_empty_list_and_write_nothing()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Running);
        await h.Manager.SetForcedVariantAsync(SharedExample.Key, Subject, "green");
        await h.Manager.RemoveSubjectAsync(Subject);
        var version = (await h.Manager.GetAsync(SharedExample.Key))!.Version;
        var refreshes = h.Refresher.Calls;

        var again = await h.Manager.RemoveSubjectAsync(Subject);
        var unknown = await h.Manager.RemoveSubjectAsync("nobody");

        Assert.Empty(again);
        Assert.Empty(unknown);
        Assert.Equal(version, (await h.Manager.GetAsync(SharedExample.Key))!.Version);
        Assert.Equal(refreshes, h.Refresher.Calls);
    }

    [Fact]
    public async Task S_PRIV_2_An_empty_subject_id_gives_an_argument_error()
    {
        var h = new ManagerHarness();

        await Assert.ThrowsAsync<ArgumentException>(() => h.Manager.RemoveSubjectAsync(""));
        await Assert.ThrowsAsync<ArgumentNullException>(() => h.Manager.RemoveSubjectAsync(null!));
    }

    [Fact]
    public async Task S_PRIV_3_The_forced_assignment_ends_in_the_evaluator_and_the_hook_gets_one_event_for_each_changed_experiment()
    {
        var log = new NotifierLog();
        await using var host = KitHost.Create(configure: b =>
        {
            b.Services.AddSingleton(log);
            b.AddAssignmentsChangedNotifier<RecordingNotifier>();
        });
        await host.Store.InsertAsync(SharedExample.Running(), CancellationToken.None);
        await host.Store.InsertAsync(SharedExample.Running() with { Key = "second" }, CancellationToken.None);
        await host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, Subject, "green"));
        await host.ManageAsync(m => m.SetForcedVariantAsync("second", Subject, "green"));
        Assert.Equal(AssignmentReason.Forced, (await host.EvaluateAsync(Subject)).Reason);
        var before = log.Events.Count;

        var keys = await host.ManageAsync(m => m.RemoveSubjectAsync(Subject));

        Assert.NotEqual(AssignmentReason.Forced, (await host.EvaluateAsync(Subject)).Reason);
        Assert.Equal(2, keys.Count);
        Assert.Equal(
            [(SharedExample.Key, AssignmentsChangeKind.ForcedVariantChanged, Subject), ("second", AssignmentsChangeKind.ForcedVariantChanged, Subject)],
            log.Events.Skip(before).Select(e => (e.ExperimentKey, e.Kind, e.SubjectId)));
    }

    [Fact]
    public async Task S_PRIV_3_A_hook_that_throws_does_not_undo_the_erasure()
    {
        var log = new NotifierLog { Throw = true };
        await using var host = KitHost.Create(configure: b =>
        {
            b.Services.AddSingleton(log);
            b.AddAssignmentsChangedNotifier<RecordingNotifier>();
        });
        await host.Store.InsertAsync(SharedExample.Running(), CancellationToken.None);
        await host.ManageAsync(m => m.SetForcedVariantAsync(SharedExample.Key, Subject, "green"));

        var keys = await host.ManageAsync(m => m.RemoveSubjectAsync(Subject));

        Assert.Equal([SharedExample.Key], keys);
        Assert.DoesNotContain(Subject, (await host.Store.GetAsync(SharedExample.Key, CancellationToken.None))!.ForcedVariants.Keys);
    }

    [Fact]
    public async Task S_PRIV_3_A_store_that_conflicts_for_good_on_the_third_experiment_still_gives_the_first_two_their_side_effects()
    {
        var log = new NotifierLog();
        var conflicting = new ConflictingStore(new InMemoryExperimentStore(), "third");
        await using var host = KitHost.Create(shared: conflicting, configure: b =>
        {
            b.Services.AddSingleton(log);
            b.AddAssignmentsChangedNotifier<RecordingNotifier>();
        });
        foreach (var key in new[] { "first", "second", "third" })
        {
            await host.Store.InsertAsync(SharedExample.Running() with { Key = key }, CancellationToken.None);
            await host.ManageAsync(m => m.SetForcedVariantAsync(key, Subject, "green"));
        }

        Assert.Equal(AssignmentReason.Forced, (await host.EvaluateAsync(Subject, "first")).Reason);
        var before = log.Events.Count;
        conflicting.Conflict = true;

        var error = await Assert.ThrowsAsync<SubjectRemovalIncompleteException>(() => host.ManageAsync(m => m.RemoveSubjectAsync(Subject)));

        Assert.Equal(["first", "second"], error.ChangedKeys);
        Assert.IsType<ExperimentConcurrencyException>(error.InnerException);
        Assert.Equal(
            [("first", AssignmentsChangeKind.ForcedVariantChanged, Subject), ("second", AssignmentsChangeKind.ForcedVariantChanged, Subject)],
            log.Events.Skip(before).Select(e => (e.ExperimentKey, e.Kind, e.SubjectId)));
        Assert.NotEqual(AssignmentReason.Forced, (await host.EvaluateAsync(Subject, "first")).Reason);
        Assert.NotEqual(AssignmentReason.Forced, (await host.EvaluateAsync(Subject, "second")).Reason);
        Assert.Equal(AssignmentReason.Forced, (await host.EvaluateAsync(Subject, "third")).Reason);
    }

    /// <summary>Uses the default store member and always has a version conflict for one key.</summary>
    private sealed class ConflictingStore(InMemoryExperimentStore inner, string conflictKey) : IExperimentStore
    {
        public bool Conflict { get; set; }

        public Task<IReadOnlyList<Experiment>> ListAsync(ExperimentStatus? status, CancellationToken ct) => inner.ListAsync(status, ct);

        public Task<Experiment?> GetAsync(string key, CancellationToken ct) => inner.GetAsync(key, ct);

        public Task<string> GetChangeTokenAsync(CancellationToken ct) => inner.GetChangeTokenAsync(ct);

        public Task InsertAsync(Experiment experiment, CancellationToken ct) => inner.InsertAsync(experiment, ct);

        public Task UpdateAsync(Experiment experiment, int expectedVersion, CancellationToken ct) =>
            Conflict && experiment.Key == conflictKey
                ? throw new ExperimentConcurrencyException(experiment.Key, expectedVersion)
                : inner.UpdateAsync(experiment, expectedVersion, ct);

        public Task DeleteAsync(string key, int expectedVersion, CancellationToken ct) => inner.DeleteAsync(key, expectedVersion, ct);
    }
}
