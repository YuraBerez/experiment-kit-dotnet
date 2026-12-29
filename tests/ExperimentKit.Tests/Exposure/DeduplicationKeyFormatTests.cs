using ExperimentKit.Tests.Fixtures;

namespace ExperimentKit.Tests.Exposure;

/// <summary>ADR-0010: the format of <c>DeduplicationKey</c> is <c>key:epoch:variantKey:subjectId</c> (spec R-39) in every 1.x version.</summary>
public class DeduplicationKeyFormatTests
{
    [Theory]
    [InlineData("user-42", 1)]
    [InlineData("user:42:x", 7)]
    [InlineData("用户-42 \U0001F600", 12)]
    public async Task R_39_An_assigned_exposure_has_the_key_epoch_variant_subject_format(string subject, int epoch)
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running(control: 10000, green: 0) with { Epoch = epoch });

        var assignment = await host.EvaluateAsync(subject);

        var expected = $"checkout-button-color:{epoch}:control:{subject}";
        Assert.Equal(AssignmentReason.Assigned, assignment.Reason);
        Assert.Equal(expected, assignment.DeduplicationKey);
        var exposure = Assert.Single(host.Sink.Events);
        Assert.Equal(expected, exposure.DeduplicationKey);
        Assert.Equal(AssignmentReason.Assigned, exposure.Reason);
    }

    [Fact]
    public async Task R_39_A_forced_exposure_has_the_same_format()
    {
        var experiment = SharedExample.Running() with
        {
            Epoch = 3,
            ForcedVariants = new Dictionary<string, string> { ["qa-1"] = "green" },
        };
        await using var host = await KitHost.WithAsync(experiment);

        var assignment = await host.EvaluateAsync("qa-1");

        Assert.Equal(AssignmentReason.Forced, assignment.Reason);
        Assert.Equal("checkout-button-color:3:green:qa-1", assignment.DeduplicationKey);
        Assert.Equal("checkout-button-color:3:green:qa-1", Assert.Single(host.Sink.Events).DeduplicationKey);
    }

    [Fact]
    public async Task R_39_A_reason_that_does_not_expose_has_no_key_and_sends_no_event()
    {
        await using var host = await KitHost.WithAsync(
            SharedExample.Running(traffic: 0),
            SharedExample.Running() with { Key = "draft-one", Status = ExperimentStatus.Draft });

        var notInTraffic = await host.EvaluateAsync("user-42");
        var notRunning = await host.EvaluateAsync("user-42", "draft-one");

        Assert.Equal(AssignmentReason.NotInTraffic, notInTraffic.Reason);
        Assert.Equal(AssignmentReason.NotRunning, notRunning.Reason);
        Assert.Null(notInTraffic.DeduplicationKey);
        Assert.Null(notRunning.DeduplicationKey);
        Assert.Empty(host.Sink.Events);
    }

    [Fact]
    public async Task R_39_A_new_epoch_gives_a_new_key_for_the_same_subject_and_variant()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running(control: 10000, green: 0));
        var first = await host.EvaluateAsync("user-42");

        var current = await host.Store.GetAsync(SharedExample.Key, CancellationToken.None);
        await host.Store.UpdateAsync(current! with { Epoch = 2, Version = current.Version + 1 }, current.Version, CancellationToken.None);
        await host.Refresher.RefreshAsync(CancellationToken.None);
        var second = await host.EvaluateAsync("user-42");

        Assert.Equal("checkout-button-color:1:control:user-42", first.DeduplicationKey);
        Assert.Equal("checkout-button-color:2:control:user-42", second.DeduplicationKey);
    }
}
