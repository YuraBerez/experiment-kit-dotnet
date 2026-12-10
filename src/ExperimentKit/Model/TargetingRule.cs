namespace ExperimentKit;

/// <summary>A targeting rule. It matches when all of its conditions match (AND).</summary>
/// <remarks>Two rules are equal when their conditions are equal and in the same order.</remarks>
/// <param name="Conditions">The conditions, 20 or fewer.</param>
public sealed record TargetingRule(IReadOnlyList<TargetingCondition> Conditions)
{
    /// <summary>Compares the conditions in order.</summary>
    /// <param name="other">The other rule.</param>
    /// <returns><see langword="true"/> when the rules are equal.</returns>
    public bool Equals(TargetingRule? other) =>
        other is not null && SequenceEqual.Of(Conditions, other.Conditions, EqualityComparer<TargetingCondition>.Default);

    /// <inheritdoc />
    public override int GetHashCode() => Conditions?.Count ?? 0;
}
