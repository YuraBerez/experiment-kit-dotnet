namespace ExperimentKit;

/// <summary>The options of one call of <see cref="IExperimentEvaluator.EvaluateAsync"/>.</summary>
public sealed class EvaluationOptions
{
    /// <summary>
    /// Gets or sets a value that tells the evaluator to send an exposure to the sink when the
    /// subject is in the experiment (spec R-40). The default is <see langword="true"/>. Set it to
    /// <see langword="false"/> when the subject does not see the variant yet, and call
    /// <see cref="IExperimentEvaluator.TrackExposureAsync"/> when it does.
    /// </summary>
    public bool TrackExposure { get; set; } = true;
}
