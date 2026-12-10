namespace ExperimentKit;

/// <summary>The result of an evaluation.</summary>
/// <param name="ExperimentKey">The experiment key.</param>
/// <param name="VariantKey">The variant key, or <see langword="null"/> when the subject is not in the experiment.</param>
/// <param name="Payload">The JSON payload of the variant, or <see langword="null"/>.</param>
/// <param name="Reason">Why the evaluation gave this result.</param>
/// <param name="DeduplicationKey">
/// <c>key:epoch:variantKey:subjectId</c>, or <see langword="null"/> when the subject is not in the
/// experiment. Give it to the analytics tool as the idempotency key of the exposure.
/// </param>
public sealed record ExperimentAssignment(
    string ExperimentKey,
    string? VariantKey,
    string? Payload,
    AssignmentReason Reason,
    string? DeduplicationKey)
{
    /// <summary>Gets a value that is <see langword="true"/> when the subject has a variant.</summary>
    public bool InExperiment => VariantKey is not null;
}
