namespace ExperimentKit;

/// <summary>Estimates the effect of a change of weights, traffic or targeting (spec R-46a).</summary>
public static class ReassignmentEstimator
{
    /// <summary>
    /// Compares two versions of one experiment. <c>MovedShare = 1 − Σ |O_i ∩ N_i| / 10000</c>,
    /// where <c>O_i</c> and <c>N_i</c> are the variant bucket ranges of the variant with the
    /// same key before and after the change.
    /// </summary>
    /// <param name="before">The experiment before the change.</param>
    /// <param name="after">The experiment after the change, with the same key and salt.</param>
    /// <returns>The estimate.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The key or the salt is not the same. A new salt moves all subjects; it is not an estimate case.
    /// </exception>
    public static ReassignmentEstimate Estimate(Experiment before, Experiment after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        if (!string.Equals(before.Key, after.Key, StringComparison.Ordinal))
        {
            throw new ArgumentException("The experiments do not have the same key.", nameof(after));
        }

        if (!string.Equals(before.Salt, after.Salt, StringComparison.Ordinal))
        {
            throw new ArgumentException("The experiments do not have the same salt. A new salt moves all subjects.", nameof(after));
        }

        var oldTraffic = before.TrafficBasisPoints;
        var newTraffic = after.TrafficBasisPoints;

        return new ReassignmentEstimate(
            MovedShare: 1m - (Overlap(before.Variants, after.Variants) / (decimal)BucketHasher.BucketCount),
            LeavingShare: newTraffic < oldTraffic && oldTraffic > 0 ? (oldTraffic - newTraffic) / (decimal)oldTraffic : 0m,
            EnteringShare: newTraffic > oldTraffic ? (newTraffic - oldTraffic) / (decimal)newTraffic : 0m,
            TargetingChanged: !SequenceEqual.Of(before.Targeting, after.Targeting, EqualityComparer<TargetingRule>.Default));
    }

    private static int Overlap(IReadOnlyList<Variant> before, IReadOnlyList<Variant> after)
    {
        var newRanges = new Dictionary<string, (int Start, int End)>(StringComparer.Ordinal);
        foreach (var (variant, range) in Ranges(after))
        {
            newRanges.TryAdd(variant.Key, range);
        }

        var overlap = 0;
        foreach (var (variant, range) in Ranges(before))
        {
            if (newRanges.TryGetValue(variant.Key, out var other))
            {
                overlap += Math.Max(0, Math.Min(range.End, other.End) - Math.Max(range.Start, other.Start));
            }
        }

        return overlap;
    }

    private static IEnumerable<(Variant Variant, (int Start, int End) Range)> Ranges(IReadOnlyList<Variant> variants)
    {
        var start = 0;
        foreach (var variant in variants)
        {
            var end = Math.Min(BucketHasher.BucketCount, start + Math.Max(0, variant.WeightBasisPoints));
            yield return (variant, (start, end));
            start = end;
        }
    }
}
