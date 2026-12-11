namespace ExperimentKit.AdminKit;

/// <summary>One allowed value of a <see cref="TargetingAttributeDefinition"/> and its label in the rule editor.</summary>
public sealed class TargetingAttributeValue
{
    /// <summary>Creates an allowed value.</summary>
    /// <param name="value">The value as the application sets it. It has no comma.</param>
    /// <param name="label">The text that the editor shows. When it is <see langword="null"/>, the editor shows <paramref name="value"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public TargetingAttributeValue(string value, string? label = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
        Label = label;
    }

    /// <summary>The value as the application sets it.</summary>
    public string Value { get; }

    /// <summary>The text that the editor shows, or <see langword="null"/> to show <see cref="Value"/>.</summary>
    public string? Label { get; }
}
