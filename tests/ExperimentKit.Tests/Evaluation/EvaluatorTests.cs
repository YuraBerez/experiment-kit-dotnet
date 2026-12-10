using ExperimentKit.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ExperimentKit.Tests.Evaluation;

public class EvaluatorTests
{
    private static readonly TargetingRule[] uaOnly = [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA"])])];

    [Fact]
    public async Task S_EVAL_1_An_unknown_key_gives_NotFound_and_no_exposure()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());

        var assignment = await host.EvaluateAsync("user-42", "unknown");

        Assert.Equal(AssignmentReason.NotFound, assignment.Reason);
        Assert.Null(assignment.VariantKey);
        Assert.Equal("unknown", assignment.ExperimentKey);
        Assert.Empty(host.Sink.Events);
    }

    [Fact]
    public async Task S_EVAL_2_A_paused_experiment_gives_NotRunning()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running() with { Status = ExperimentStatus.Paused });

        var assignment = await host.EvaluateAsync("user-42");

        Assert.Equal(AssignmentReason.NotRunning, assignment.Reason);
        Assert.Empty(host.Sink.Events);
    }

    [Fact]
    public async Task S_EVAL_3_EvaluateAll_gives_only_the_experiments_of_the_subject_and_sends_no_exposure()
    {
        await using var host = await KitHost.WithAsync(
            SharedExample.Running() with { Key = "a" },
            SharedExample.Running() with { Key = "b", Targeting = uaOnly },
            SharedExample.Running() with { Key = "c" });

        var all = await host.Evaluator.EvaluateAllAsync(SharedExample.Subject("user-42") with { Country = "DE" });

        Assert.Equal(["a", "c"], all.Select(a => a.ExperimentKey));
        Assert.All(all, a => Assert.Equal(AssignmentReason.Assigned, a.Reason));
        Assert.Empty(host.Sink.Events);
    }

    [Fact]
    public async Task EvaluateAll_includes_a_forced_draft_and_not_a_stopped_experiment()
    {
        await using var host = await KitHost.WithAsync(
            SharedExample.Running() with
            {
                Key = "draft",
                Status = ExperimentStatus.Draft,
                ForcedVariants = new Dictionary<string, string> { ["user-42"] = "green" },
            },
            SharedExample.Running() with { Key = "stopped", Status = ExperimentStatus.Stopped });

        var all = await host.Evaluator.EvaluateAllAsync(SharedExample.Subject("user-42"));

        var only = Assert.Single(all);
        Assert.Equal(("draft", "green", AssignmentReason.Forced), (only.ExperimentKey, only.VariantKey, only.Reason));
    }

    [Fact]
    public async Task S_EVAL_4_A_failing_store_without_a_snapshot_gives_Unavailable_and_logs_7004()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        host.Store.FailToken = true;

        var assignment = await host.EvaluateAsync("user-42");
        var all = await host.Evaluator.EvaluateAllAsync(SharedExample.Subject("user-42"));

        Assert.Equal(AssignmentReason.Unavailable, assignment.Reason);
        Assert.Null(assignment.VariantKey);
        Assert.Empty(all);
        Assert.True(host.Logs.Has(LogLevel.Error, 7004));
    }

    [Fact]
    public async Task S_EVAL_4_A_failing_first_load_also_gives_Unavailable_and_7004()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        host.Store.FailList = true;

        Assert.Equal(AssignmentReason.Unavailable, (await host.EvaluateAsync("user-42")).Reason);
        Assert.True(host.Logs.Has(LogLevel.Error, 7004));
    }

    [Fact]
    public async Task After_a_failed_first_load_the_next_load_waits_for_the_interval()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        host.Store.FailToken = true;
        await host.EvaluateAsync("user-42");
        host.Store.FailToken = false;

        Assert.Equal(AssignmentReason.Unavailable, (await host.EvaluateAsync("user-42")).Reason);
        Assert.Equal(1, host.Store.TokenReads);

        host.Time.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(AssignmentReason.Assigned, (await host.EvaluateAsync("user-42")).Reason);
    }

    [Fact]
    public async Task S_EVAL_5_A_null_or_empty_argument_gives_an_ArgumentException()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        var evaluator = host.Evaluator;

        await Assert.ThrowsAsync<ArgumentNullException>(() => evaluator.EvaluateAsync(SharedExample.Key, null!));
        await Assert.ThrowsAsync<ArgumentException>(() => evaluator.EvaluateAsync(SharedExample.Key, SharedExample.Subject(string.Empty)));
        await Assert.ThrowsAsync<ArgumentNullException>(() => evaluator.EvaluateAsync(null!, SharedExample.Subject("user-42")));
        await Assert.ThrowsAsync<ArgumentException>(() => evaluator.EvaluateAsync(string.Empty, SharedExample.Subject("user-42")));
        await Assert.ThrowsAsync<ArgumentNullException>(() => evaluator.EvaluateAllAsync(null!));
        await Assert.ThrowsAsync<ArgumentException>(() => evaluator.EvaluateAllAsync(SharedExample.Subject(string.Empty)));
    }

    [Fact]
    public async Task S_EVAL_6_The_assignment_fields_follow_the_targeting()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running() with { Targeting = uaOnly });

        var outside = await host.Evaluator.EvaluateAsync(SharedExample.Key, SharedExample.Subject("user-42") with { Country = "DE" });
        var inside = await host.Evaluator.EvaluateAsync(SharedExample.Key, SharedExample.Subject("user-42") with { Country = "UA" });

        Assert.Equal(AssignmentReason.NotTargeted, outside.Reason);
        Assert.Null(outside.VariantKey);
        Assert.Null(outside.Payload);
        Assert.Null(outside.DeduplicationKey);
        Assert.False(outside.InExperiment);
        Assert.Equal("control", inside.VariantKey);
        Assert.Equal("""{"color":"blue"}""", inside.Payload);
        Assert.Equal("checkout-button-color:1:control:user-42", inside.DeduplicationKey);
        Assert.True(inside.InExperiment);
    }

    [Fact]
    public async Task S_EVAL_7_A_subject_ID_of_256_characters_works_and_257_throws()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());

        var ok = await host.EvaluateAsync(new string('a', 256));

        Assert.True(ok.InExperiment);
        await Assert.ThrowsAsync<ArgumentException>(() => host.EvaluateAsync(new string('a', 257)));
    }

    [Fact]
    public async Task S_FRC_3_A_stopped_experiment_with_a_forced_variant_gives_NotFound()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running() with
        {
            Status = ExperimentStatus.Stopped,
            ForcedVariants = new Dictionary<string, string> { ["qa-user-1"] = "green" },
        });

        var assignment = await host.EvaluateAsync("qa-user-1");

        Assert.Equal(AssignmentReason.NotFound, assignment.Reason);
        Assert.Empty(host.Sink.Events);
    }

    [Fact]
    public async Task S_FRC_4_The_exposure_of_a_forced_variant_has_the_reason_Forced()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running() with
        {
            ForcedVariants = new Dictionary<string, string> { ["qa-user-1"] = "green" },
        });

        await host.EvaluateAsync("qa-user-1");

        var exposure = Assert.Single(host.Sink.Events);
        Assert.Equal(AssignmentReason.Forced, exposure.Reason);
        Assert.Equal("green", exposure.VariantKey);
    }

    [Fact]
    public async Task Without_a_store_resolving_the_evaluator_gives_a_clear_message()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddExperimentKit();
        await using var provider = services.BuildServiceProvider();

        var error = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IExperimentEvaluator>());

        Assert.Contains("UseInMemoryStore", error.Message, StringComparison.Ordinal);
    }
}
