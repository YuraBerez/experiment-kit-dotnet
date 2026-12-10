namespace ExperimentKit;

/// <summary>
/// Gives a subject its variant of one experiment. A pure function of the experiment and the
/// subject: it stores nothing and reads no store (ADR-0004).
/// </summary>
public static class ExperimentAssigner
{
    /// <summary>
    /// Runs the assignment steps of spec R-32: a stopped experiment gives
    /// <see cref="AssignmentReason.NotFound"/>, then the forced variant, the status, the
    /// targeting, the traffic and the variant bucket. The first step that gives a result stops
    /// the assignment.
    /// </summary>
    /// <param name="experiment">The experiment.</param>
    /// <param name="subject">The subject.</param>
    /// <returns>The assignment. It does not throw for incorrect experiment data.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The subject ID is empty or longer than <see cref="ExperimentSubject.MaxIdLength"/> characters.
    /// </exception>
    public static ExperimentAssignment Assign(Experiment experiment, ExperimentSubject subject)
    {
        ArgumentNullException.ThrowIfNull(experiment);
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentException.ThrowIfNullOrEmpty(subject.Id, nameof(subject));
        if (subject.Id.Length > ExperimentSubject.MaxIdLength)
        {
            throw new ArgumentException(
                $"The subject ID is longer than {ExperimentSubject.MaxIdLength} characters.", nameof(subject));
        }

        if (experiment.Status == ExperimentStatus.Stopped)
        {
            return NotIn(experiment, AssignmentReason.NotFound);
        }

        if (experiment.ForcedVariants is { } forced
            && forced.TryGetValue(subject.Id, out var forcedKey)
            && FindVariant(experiment, forcedKey) is { } forcedVariant)
        {
            return In(experiment, forcedVariant, subject, AssignmentReason.Forced);
        }

        if (experiment.Status != ExperimentStatus.Running)
        {
            return NotIn(experiment, AssignmentReason.NotRunning);
        }

        if (!TargetingEvaluator.Matches(experiment.Targeting, subject))
        {
            return NotIn(experiment, AssignmentReason.NotTargeted);
        }

        var allocation = BucketHasher.GetBucket(experiment.Salt, experiment.Key, BucketHasher.AllocationPurpose, subject.Id);
        if (allocation >= experiment.TrafficBasisPoints)
        {
            return NotIn(experiment, AssignmentReason.NotInTraffic);
        }

        var bucket = BucketHasher.GetBucket(experiment.Salt, experiment.Key, BucketHasher.VariantPurpose, subject.Id);
        var variant = SelectVariant(experiment.Variants, bucket);

        // Weights that do not cover the bucket are incorrect data. The subject is then not in the experiment.
        return variant is null
            ? NotIn(experiment, AssignmentReason.NotInTraffic)
            : In(experiment, variant, subject, AssignmentReason.Assigned);
    }

    private static Variant? SelectVariant(IReadOnlyList<Variant>? variants, int bucket)
    {
        if (variants is null)
        {
            return null;
        }

        var upper = 0;
        foreach (var variant in variants)
        {
            if (variant is null)
            {
                continue;
            }

            upper += variant.WeightBasisPoints;
            if (bucket < upper)
            {
                return variant;
            }
        }

        return null;
    }

    private static Variant? FindVariant(Experiment experiment, string variantKey)
    {
        if (experiment.Variants is null)
        {
            return null;
        }

        foreach (var variant in experiment.Variants)
        {
            if (variant is not null && string.Equals(variant.Key, variantKey, StringComparison.Ordinal))
            {
                return variant;
            }
        }

        return null;
    }

    private static ExperimentAssignment NotIn(Experiment experiment, AssignmentReason reason) =>
        new(experiment.Key, null, null, reason, null);

    private static ExperimentAssignment In(Experiment experiment, Variant variant, ExperimentSubject subject, AssignmentReason reason) =>
        new(
            experiment.Key,
            variant.Key,
            variant.Payload,
            reason,
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{experiment.Key}:{experiment.Epoch}:{variant.Key}:{subject.Id}"));
}
