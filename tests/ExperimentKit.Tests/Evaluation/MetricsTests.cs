using System.Diagnostics.Metrics;
using ExperimentKit.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.Tests.Evaluation;

public class MetricsTests
{
    [Fact]
    public async Task An_Unavailable_evaluation_has_the_tag_unknown()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        host.Store.FailToken = true;
        var meter = host.Provider.GetRequiredService<ExperimentKitMetrics>().Meter;
        var tags = new List<object?>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (ReferenceEquals(instrument.Meter, meter))
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, _, t, _) => tags.Add(t.ToArray().ToDictionary(x => x.Key, x => x.Value)["experiment"]));
        listener.Start();

        await host.EvaluateAsync("user-42", "any-key");

        Assert.Equal(["unknown"], tags);
    }

    [Fact]
    public async Task S_OBS_1_Evaluations_and_exposures_are_counted_with_their_tags()
    {
        await using var host = await KitHost.WithAsync(SharedExample.Running());
        var meter = host.Provider.GetRequiredService<ExperimentKitMetrics>().Meter;
        var measurements = new List<(string Instrument, long Value, Dictionary<string, object?> Tags)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (ReferenceEquals(instrument.Meter, meter))
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            lock (measurements)
            {
                measurements.Add((instrument.Name, value, tags.ToArray().ToDictionary(t => t.Key, t => t.Value)));
            }
        });
        listener.Start();

        await host.EvaluateAsync("user-42");
        await host.EvaluateAsync("user-42", "no-such-key-1");
        await host.EvaluateAsync("user-42", "no-such-key-2");

        Assert.Equal("ExperimentKit", meter.Name);
        Assert.Collection(
            measurements,
            m =>
            {
                Assert.Equal(("experimentkit.evaluations", 1L), (m.Instrument, m.Value));
                Assert.Equal(SharedExample.Key, m.Tags["experiment"]);
                Assert.Equal("assigned", m.Tags["reason"]);
            },
            m =>
            {
                Assert.Equal(("experimentkit.exposures", 1L), (m.Instrument, m.Value));
                Assert.Equal(SharedExample.Key, m.Tags["experiment"]);
                Assert.Equal("control", m.Tags["variant"]);
            },
            m =>
            {
                Assert.Equal(("experimentkit.evaluations", 1L), (m.Instrument, m.Value));
                Assert.Equal("unknown", m.Tags["experiment"]);
                Assert.Equal("notFound", m.Tags["reason"]);
            },
            m =>
            {
                // A key that is not in the snapshot never becomes a tag value (bounded cardinality).
                Assert.Equal("unknown", m.Tags["experiment"]);
                Assert.Equal("notFound", m.Tags["reason"]);
            });
    }
}
