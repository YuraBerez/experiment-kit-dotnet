namespace ExperimentKit;

/// <summary>One condition of a targeting rule.</summary>
/// <remarks>
/// Two conditions are equal when the attribute, the operator and the values (in order, ordinal
/// comparison) are equal.
/// </remarks>
/// <param name="Attribute">
/// The attribute name: <c>country</c>, <c>platform</c>, <c>appVersion</c>, or the name of a custom
/// attribute in <see cref="ExperimentSubject.Attributes"/>.
/// </param>
/// <param name="Operator">The operator.</param>
/// <param name="Values">The values. The operator sets how many values are permitted.</param>
public sealed record TargetingCondition(string Attribute, TargetingOperator Operator, IReadOnlyList<string> Values)
{
    /// <summary>Compares the attribute, the operator and the values.</summary>
    /// <param name="other">The other condition.</param>
    /// <returns><see langword="true"/> when the conditions are equal.</returns>
    public bool Equals(TargetingCondition? other) =>
        other is not null
        && string.Equals(Attribute, other.Attribute, StringComparison.Ordinal)
        && Operator == other.Operator
        && SequenceEqual.Of(Values, other.Values, StringComparer.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode() =>
        HashCode.Combine(StringComparer.Ordinal.GetHashCode(Attribute ?? string.Empty), Operator, Values?.Count ?? 0);
}
