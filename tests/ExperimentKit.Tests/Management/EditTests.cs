using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Management;

public class EditTests
{
    private static ExperimentDefinition Definition(Func<ExperimentDefinition, ExperimentDefinition>? change = null) =>
        change is null ? SharedExample.Definition() : change(SharedExample.Definition());

    [Fact]
    public async Task Update_from_the_stored_experiment_keeps_the_forced_variants()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Running);
        await h.Manager.SetForcedVariantAsync(SharedExample.Key, "qa-user-1", "green");
        var current = (await h.Manager.GetAsync(SharedExample.Key))!;

        var updated = await h.Manager.UpdateAsync(ExperimentDefinition.From(current) with { Name = "New name" });

        Assert.Equal("New name", updated.Name);
        Assert.Equal("green", Assert.Single(updated.ForcedVariants).Value);
        Assert.Equal(current.Salt, updated.Salt);
    }

    [Fact]
    public async Task Update_with_an_empty_forced_variants_map_clears_them()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Running);
        await h.Manager.SetForcedVariantAsync(SharedExample.Key, "qa-user-1", "green");
        var current = (await h.Manager.GetAsync(SharedExample.Key))!;

        var updated = await h.Manager.UpdateAsync(
            ExperimentDefinition.From(current) with { ForcedVariants = new Dictionary<string, string>() });

        Assert.Empty(updated.ForcedVariants);
    }

    [Fact]
    public void From_rejects_a_null_experiment()
    {
        Assert.Throws<ArgumentNullException>(() => ExperimentDefinition.From(null!));
    }

    [Fact]
    public async Task S_LIFE_5_A_running_experiment_rejects_added_removed_and_reordered_variants()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Running);
        var added = Definition(d => d with { Variants = [new Variant("control", 4000), new Variant("green", 4000), new Variant("red", 2000)] });
        var removed = Definition(d => d with { Variants = [new Variant("control", 10000)] });
        var reordered = Definition(d => d with { Variants = [d.Variants[1], d.Variants[0]] });

        foreach (var definition in new[] { added, removed, reordered })
        {
            await Assert.ThrowsAsync<ExperimentValidationException>(() => h.Manager.UpdateAsync(definition));
        }

        Assert.Equal(2, (await h.Manager.GetAsync(SharedExample.Key))!.Variants.Count);
    }

    [Fact]
    public async Task S_LIFE_6_A_running_experiment_accepts_new_weights()
    {
        var h = new ManagerHarness();
        var running = await h.SeedAsync(ExperimentStatus.Running);
        h.Time.Advance(TimeSpan.FromMinutes(1));

        var changed = await h.Manager.UpdateAsync(Definition(d => d with
        {
            TrafficBasisPoints = 5000,
            Variants = [new Variant("control", 2000, "1"), new Variant("green", 8000)],
        }));

        Assert.Equal([2000, 8000], changed.Variants.Select(v => v.WeightBasisPoints));
        Assert.Equal(5000, changed.TrafficBasisPoints);
        Assert.Equal(running.Version + 1, changed.Version);
        Assert.Equal(h.Time.GetUtcNow(), changed.UpdatedAt);
        Assert.Equal(running.StartedAt, changed.StartedAt);
        Assert.Equal(ExperimentStatus.Running, changed.Status);
        Assert.Equal(running.Salt, changed.Salt);
    }

    [Fact]
    public async Task A_draft_accepts_new_variant_keys()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Draft);

        var changed = await h.Manager.UpdateAsync(Definition(d => d with { Variants = [new Variant("a", 3000), new Variant("b", 3000), new Variant("c", 4000)] }));

        Assert.Equal(["a", "b", "c"], changed.Variants.Select(v => v.Key));
    }

    [Fact]
    public async Task Update_ignores_the_salt_of_the_definition()
    {
        var h = new ManagerHarness();
        var draft = await h.SeedAsync(ExperimentStatus.Draft);

        var changed = await h.Manager.UpdateAsync(Definition(d => d with { Salt = "zzzzzzzz" }));

        Assert.Equal(draft.Salt, changed.Salt);
    }

    [Fact]
    public async Task Update_does_not_reject_a_malformed_salt_of_the_definition()
    {
        var h = new ManagerHarness();
        var draft = await h.SeedAsync(ExperimentStatus.Draft);

        var changed = await h.Manager.UpdateAsync(Definition(d => d with { Salt = "bad salt!" }));

        Assert.Equal(draft.Salt, changed.Salt);
        var running = await h.SeedAsync(ExperimentStatus.Running, "exp-running");
        var estimate = h.Manager.EstimateReassignment(running, Definition(d => d with { Key = "exp-running", Salt = "x" }));
        Assert.Equal(0m, estimate.MovedShare);
    }

    [Fact]
    public async Task Update_of_a_stopped_experiment_gives_an_invalid_state_error()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Stopped);

        await Assert.ThrowsAsync<InvalidExperimentStateException>(() => h.Manager.UpdateAsync(Definition()));
    }

    [Fact]
    public async Task Update_with_an_invalid_definition_gives_a_validation_error_and_changes_nothing()
    {
        var h = new ManagerHarness();
        var draft = await h.SeedAsync(ExperimentStatus.Draft);

        await Assert.ThrowsAsync<ExperimentValidationException>(
            () => h.Manager.UpdateAsync(Definition(d => d with { TrafficBasisPoints = 10001 })));

        Assert.Equal(draft, await h.Manager.GetAsync(SharedExample.Key));
    }

    [Fact]
    public async Task S_LIFE_7_Reshuffle_of_a_running_experiment_gives_an_invalid_state_error()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Running);

        await Assert.ThrowsAsync<InvalidExperimentStateException>(() => h.Manager.ReshuffleAsync(SharedExample.Key));
    }

    [Fact]
    public async Task S_LIFE_7_Reshuffle_of_a_paused_experiment_gives_a_new_salt_and_epoch_2()
    {
        var h = new ManagerHarness();
        var paused = await h.SeedAsync(ExperimentStatus.Paused);

        var reshuffled = await h.Manager.ReshuffleAsync(SharedExample.Key);

        Assert.NotEqual(paused.Salt, reshuffled.Salt);
        Assert.Matches("^[0-9a-f]{16}$", reshuffled.Salt);
        Assert.Equal(2, reshuffled.Epoch);
        Assert.Equal(paused.Version + 1, reshuffled.Version);
        Assert.Equal(ExperimentStatus.Paused, reshuffled.Status);
    }

    [Fact]
    public async Task Reshuffle_of_a_draft_is_saved_and_of_a_stopped_experiment_is_rejected()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Draft, "exp-draft");
        await h.SeedAsync(ExperimentStatus.Stopped, "exp-stopped");

        Assert.Equal(2, (await h.Manager.ReshuffleAsync("exp-draft")).Epoch);
        await Assert.ThrowsAsync<InvalidExperimentStateException>(() => h.Manager.ReshuffleAsync("exp-stopped"));
    }

    [Fact]
    public async Task Set_forced_variant_saves_it_in_draft_running_and_paused()
    {
        var h = new ManagerHarness();
        foreach (var status in new[] { ExperimentStatus.Draft, ExperimentStatus.Running, ExperimentStatus.Paused })
        {
            var key = $"exp-{status}".ToUpperInvariant().ToLowerInvariant();
            await h.SeedAsync(status, key);

            var changed = await h.Manager.SetForcedVariantAsync(key, "qa-user-1", "green");

            Assert.Equal("green", changed.ForcedVariants["qa-user-1"]);
        }
    }

    [Fact]
    public async Task Set_forced_variant_replaces_an_earlier_one_and_increments_the_version()
    {
        var h = new ManagerHarness();
        var draft = await h.SeedAsync(ExperimentStatus.Draft);
        await h.Manager.SetForcedVariantAsync(SharedExample.Key, "qa-user-1", "green");

        var changed = await h.Manager.SetForcedVariantAsync(SharedExample.Key, "qa-user-1", "control");

        Assert.Equal("control", Assert.Single(changed.ForcedVariants).Value);
        Assert.Equal(draft.Version + 2, changed.Version);
    }

    [Fact]
    public async Task S_FRC_5_Set_forced_variant_with_an_unknown_variant_gives_a_validation_error()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Draft);

        var error = await Assert.ThrowsAsync<ExperimentValidationException>(
            () => h.Manager.SetForcedVariantAsync(SharedExample.Key, "qa-user-1", "purple"));

        Assert.Contains(error.Errors, e => e.Field.StartsWith("ForcedVariants", StringComparison.Ordinal));
        Assert.Empty((await h.Manager.GetAsync(SharedExample.Key))!.ForcedVariants);
    }

    [Fact]
    public async Task S_FRC_6_The_1001st_forced_variant_is_rejected()
    {
        var h = new ManagerHarness();
        var forced = Enumerable.Range(0, 1000).ToDictionary(i => $"qa-user-{i}", _ => "green");
        await h.Manager.CreateAsync(Definition(d => d with { ForcedVariants = forced }));

        await Assert.ThrowsAsync<ExperimentValidationException>(
            () => h.Manager.SetForcedVariantAsync(SharedExample.Key, "qa-user-1000", "green"));
        var replaced = await h.Manager.SetForcedVariantAsync(SharedExample.Key, "qa-user-0", "control");

        Assert.Equal(1000, replaced.ForcedVariants.Count);
    }

    [Fact]
    public async Task Set_forced_variant_of_a_stopped_experiment_gives_an_invalid_state_error()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Stopped);

        await Assert.ThrowsAsync<InvalidExperimentStateException>(
            () => h.Manager.SetForcedVariantAsync(SharedExample.Key, "qa-user-1", "green"));
        await Assert.ThrowsAsync<InvalidExperimentStateException>(
            () => h.Manager.RemoveForcedVariantAsync(SharedExample.Key, "qa-user-1"));
    }

    [Fact]
    public async Task Remove_forced_variant_deletes_it_and_a_missing_one_changes_nothing()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Running);
        var withForced = await h.Manager.SetForcedVariantAsync(SharedExample.Key, "qa-user-1", "green");

        var removed = await h.Manager.RemoveForcedVariantAsync(SharedExample.Key, "qa-user-1");
        var again = await h.Manager.RemoveForcedVariantAsync(SharedExample.Key, "qa-user-1");

        Assert.Empty(removed.ForcedVariants);
        Assert.Equal(withForced.Version + 1, removed.Version);
        Assert.Equal(removed, again);
        await Assert.ThrowsAsync<ExperimentConcurrencyException>(
            () => h.Manager.RemoveForcedVariantAsync(SharedExample.Key, "qa-user-1", 99));
    }

    [Fact]
    public async Task S_FRC_1_A_forced_variant_set_by_the_manager_applies_in_a_draft()
    {
        var h = new ManagerHarness();
        await h.SeedAsync(ExperimentStatus.Draft);
        await h.Manager.SetForcedVariantAsync(SharedExample.Key, "qa-user-1", "green");

        var preview = await h.Manager.PreviewAsync(SharedExample.Key, SharedExample.Subject("qa-user-1"));

        Assert.Equal("green", preview.Assignment.VariantKey);
        Assert.Equal(AssignmentReason.Forced, preview.Assignment.Reason);
    }
}
