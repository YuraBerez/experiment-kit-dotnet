using ExperimentKit.Tests.Fixtures;
using Microsoft.Extensions.Logging;

namespace ExperimentKit.Tests.Exposure;

public class ExposureTests
{
    private static KitHost Deduplicating(TimeSpan window, int capacity) =>
        KitHost.Create(configure: b => b.AddExposureDeduplication(window, capacity));

    [Fact]
    public async Task S_EXP_1_The_sink_gets_one_exposure_with_all_fields()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());

        await host.EvaluateAsync("user-42");

        var exposure = Assert.Single(host.Sink.Events);
        Assert.Equal(SharedExample.Key, exposure.ExperimentKey);
        Assert.Equal(1, exposure.Epoch);
        Assert.Equal("control", exposure.VariantKey);
        Assert.Equal("user-42", exposure.SubjectId);
        Assert.Equal(AssignmentReason.Assigned, exposure.Reason);
        Assert.Equal(KitHost.Start, exposure.OccurredAt);
        Assert.Equal("checkout-button-color:1:control:user-42", exposure.DeduplicationKey);
    }

    [Fact]
    public async Task S_EXP_1a_Without_a_registered_sink_the_evaluation_succeeds()
    {
        await using var host = KitHost.Create(withSink: false);
        await host.Store.InsertAsync(SharedExample.Running(), CancellationToken.None);

        var assignment = await host.EvaluateAsync("user-42");
        await host.Evaluator.TrackExposureAsync(assignment, SharedExample.Subject("user-42"));

        Assert.Equal("control", assignment.VariantKey);
        Assert.IsType<NullExposureSink>(Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<IExposureSink>(host.Provider));
    }

    [Fact]
    public async Task S_EXP_2_TrackExposure_false_sends_nothing_until_TrackExposureAsync()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());

        var assignment = await host.EvaluateAsync("user-42", options: new EvaluationOptions { TrackExposure = false });

        Assert.Empty(host.Sink.Events);

        await host.Evaluator.TrackExposureAsync(assignment, SharedExample.Subject("user-42"));

        var exposure = Assert.Single(host.Sink.Events);
        Assert.Equal(1, exposure.Epoch);
        Assert.Equal(assignment.DeduplicationKey, exposure.DeduplicationKey);
    }

    [Fact]
    public async Task TrackExposureAsync_ignores_an_assignment_without_a_variant_and_rejects_another_subject()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        var evaluator = host.Evaluator;
        var assignment = await host.EvaluateAsync("user-42", options: new EvaluationOptions { TrackExposure = false });

        await evaluator.TrackExposureAsync(new ExperimentAssignment("x", null, null, AssignmentReason.NotTargeted, null), SharedExample.Subject("user-42"));

        Assert.Empty(host.Sink.Events);
        await Assert.ThrowsAsync<ArgumentException>(() => evaluator.TrackExposureAsync(assignment, SharedExample.Subject("user-43")));
        await Assert.ThrowsAsync<ArgumentException>(() => evaluator.TrackExposureAsync(
            assignment with { DeduplicationKey = "checkout-button-color:x:control:user-42" }, SharedExample.Subject("user-42")));
        await Assert.ThrowsAsync<ArgumentNullException>(() => evaluator.TrackExposureAsync(null!, SharedExample.Subject("user-42")));
        await Assert.ThrowsAsync<ArgumentNullException>(() => evaluator.TrackExposureAsync(assignment, null!));
        Assert.Empty(host.Sink.Events);
    }

    [Fact]
    public async Task S_EXP_3_A_subject_that_is_not_targeted_sends_no_exposure()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running() with
        {
            Targeting = [new TargetingRule([new TargetingCondition("country", TargetingOperator.In, ["UA"])])],
        });

        await host.Evaluator.EvaluateAsync(SharedExample.Key, SharedExample.Subject("user-42") with { Country = "DE" });

        Assert.Empty(host.Sink.Events);
    }

    [Fact]
    public async Task S_EXP_4_A_sink_that_throws_does_not_break_the_evaluation_and_logs_7001()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        host.Sink.Throw = true;

        var assignment = await host.EvaluateAsync("user-42");
        await host.Evaluator.TrackExposureAsync(assignment, SharedExample.Subject("user-42"));

        Assert.Equal("control", assignment.VariantKey);
        Assert.Equal(2, host.Logs.Entries.Count(e => e == (LogLevel.Warning, 7001)));
    }

    [Fact]
    public async Task S_EXP_5_Deduplication_drops_a_repeat_in_the_window()
    {
        await using var host = Deduplicating(TimeSpan.FromHours(1), 100000);
        await host.Store.InsertAsync(SharedExample.Running(), CancellationToken.None);

        await host.EvaluateAsync("user-42");
        host.Time.Advance(TimeSpan.FromMinutes(5));
        await host.EvaluateAsync("user-42");
        host.Time.Advance(TimeSpan.FromMinutes(5));
        await host.EvaluateAsync("user-42");

        Assert.Single(host.Sink.Events);

        host.Time.Advance(TimeSpan.FromMinutes(51));
        await host.EvaluateAsync("user-42");

        Assert.Equal(2, host.Sink.Events.Count);
    }

    [Fact]
    public async Task S_EXP_6_Deduplication_removes_the_oldest_key_at_the_capacity()
    {
        await using var host = Deduplicating(TimeSpan.FromHours(1), 2);
        await host.Store.InsertAsync(SharedExample.Running(), CancellationToken.None);

        foreach (var id in new[] { "user-1", "user-2", "user-3", "user-1" })
        {
            await host.EvaluateAsync(id);
        }

        Assert.Equal(4, host.Sink.Events.Count);
    }

    [Fact]
    public async Task S_EXP_7_A_reshuffle_gives_a_new_deduplication_key()
    {
        await using var host = KitHost.Create(configure: b => b.AddExposureDeduplication());
        await host.ManageAsync(m => m.CreateAsync(SharedExample.Definition() with { Salt = SharedExample.Salt }));
        await host.ManageAsync(m => m.StartAsync(SharedExample.Key));
        await host.EvaluateAsync("user-42");

        await host.ManageAsync(m => m.PauseAsync(SharedExample.Key));
        await host.ManageAsync(m => m.ReshuffleAsync(SharedExample.Key));
        await host.ManageAsync(m => m.ResumeAsync(SharedExample.Key));
        var after = await host.EvaluateAsync("user-42");

        Assert.Equal(2, host.Sink.Events.Count);
        Assert.Equal(2, host.Sink.Events[1].Epoch);
        Assert.Equal($"checkout-button-color:2:{after.VariantKey}:user-42", host.Sink.Events[1].DeduplicationKey);
    }

    [Fact]
    public void Deduplication_rejects_a_window_or_a_capacity_that_is_not_positive()
    {
        var builder = new ExperimentKitBuilder(new Microsoft.Extensions.DependencyInjection.ServiceCollection());

        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddExposureDeduplication(TimeSpan.Zero, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddExposureDeduplication(TimeSpan.FromHours(1), 0));
        Assert.Throws<ArgumentNullException>(() => ExperimentKitBuilderExtensions.AddExposureDeduplication(null!));
        Assert.Throws<ArgumentNullException>(() => ExperimentKitBuilderExtensions.AddExposureSink<RecordingSink>(null!));
        Assert.Throws<ArgumentNullException>(() => ExperimentKitBuilderExtensions.AddAssignmentsChangedNotifier<RecordingNotifier>(null!));
    }
}
