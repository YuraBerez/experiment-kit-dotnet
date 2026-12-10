using System.Diagnostics.Metrics;

namespace ExperimentKit;

/// <summary>
/// The meter <c>ExperimentKit</c> and its counters (spec R-66). One instance for each service
/// provider; the provider disposes it.
/// </summary>
internal sealed class ExperimentKitMetrics : IDisposable
{
    public const string MeterName = "ExperimentKit";

    /// <summary>The <c>experiment</c> tag of an evaluation whose key is not in the snapshot.</summary>
    public const string UnknownExperiment = "unknown";

    private readonly Counter<long> evaluations;
    private readonly Counter<long> exposures;

    public ExperimentKitMetrics()
    {
        Meter = new Meter(MeterName);
        evaluations = Meter.CreateCounter<long>("experimentkit.evaluations", description: "Evaluations, by experiment and reason.");
        exposures = Meter.CreateCounter<long>("experimentkit.exposures", description: "Exposures that go to the sink, by experiment and variant.");
    }

    public Meter Meter { get; }

    public void Evaluated(string key, AssignmentReason reason) =>
        evaluations.Add(1, new KeyValuePair<string, object?>("experiment", key), new KeyValuePair<string, object?>("reason", ToWire(reason)));

    public void Exposed(string key, string variantKey) =>
        exposures.Add(1, new KeyValuePair<string, object?>("experiment", key), new KeyValuePair<string, object?>("variant", variantKey));

    public void Dispose() => Meter.Dispose();

    /// <summary>The camelCase string of a reason (spec R-60).</summary>
    internal static string ToWire(AssignmentReason reason) => reason switch
    {
        AssignmentReason.NotFound => "notFound",
        AssignmentReason.Forced => "forced",
        AssignmentReason.NotRunning => "notRunning",
        AssignmentReason.NotTargeted => "notTargeted",
        AssignmentReason.NotInTraffic => "notInTraffic",
        AssignmentReason.Assigned => "assigned",
        AssignmentReason.Unavailable => "unavailable",
        _ => "unknown",
    };
}
