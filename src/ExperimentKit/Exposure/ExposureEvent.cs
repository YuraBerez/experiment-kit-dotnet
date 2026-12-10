namespace ExperimentKit;

/// <summary>The event "the subject saw the variant of the experiment" (spec R-38).</summary>
/// <param name="ExperimentKey">The experiment key.</param>
/// <param name="Epoch">The epoch of the experiment. It increments at each reshuffle.</param>
/// <param name="VariantKey">The variant key.</param>
/// <param name="SubjectId">The subject ID.</param>
/// <param name="Reason"><see cref="AssignmentReason.Assigned"/> or <see cref="AssignmentReason.Forced"/>. Remove the forced exposures from the analysis.</param>
/// <param name="OccurredAt">The time of the exposure (UTC), from the <see cref="TimeProvider"/> of the host.</param>
/// <param name="DeduplicationKey">
/// <c>key:epoch:variantKey:subjectId</c> (spec R-39). Give it to the analytics tool as the
/// idempotency key of the event.
/// </param>
public sealed record ExposureEvent(
    string ExperimentKey,
    int Epoch,
    string VariantKey,
    string SubjectId,
    AssignmentReason Reason,
    DateTimeOffset OccurredAt,
    string DeduplicationKey);
