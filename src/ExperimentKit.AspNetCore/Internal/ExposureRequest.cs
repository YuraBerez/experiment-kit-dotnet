namespace ExperimentKit.AspNetCore;

/// <summary>The body of <c>POST {prefix}/exposures</c> (spec R-55).</summary>
internal sealed record ExposureRequest(string? Experiment, string? Variant);
