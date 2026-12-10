using System.Diagnostics.Metrics;
using ExperimentKit.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace ExperimentKit.Tests.Evaluation;

public class MetricsTests
{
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
        await host.EvaluateAsync("user-42", "unknown");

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
            });
    }
}
