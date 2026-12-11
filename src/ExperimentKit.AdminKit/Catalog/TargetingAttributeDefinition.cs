namespace ExperimentKit.AdminKit;

/// <summary>
/// A targeting attribute that the host declares for the rule editor and the preview page (spec R-61e).
/// The catalog only helps the operator to pick a name and a value. It does not change how the
/// evaluator matches a rule, and a rule can still name an attribute that the catalog does not have.
/// </summary>
public sealed class TargetingAttributeDefinition
{
    /// <summary>Creates an attribute.</summary>
    /// <param name="name">The name in <c>ExperimentSubject.Attributes</c>, or a built-in name such as <c>country</c>.</param>
    /// <param name="kind">The kind of the attribute.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public TargetingAttributeDefinition(string name, TargetingAttributeKind kind = TargetingAttributeKind.String)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
        Kind = kind;
    }

    /// <summary>The attribute name, as a rule stores it. It has 1 to 64 characters.</summary>
    public string Name { get; }

    /// <summary>The kind of the attribute.</summary>
    public TargetingAttributeKind Kind { get; set; }

    /// <summary>The text that the editor shows for the attribute, or <see langword="null"/> to show <see cref="Name"/>.</summary>
    public string? Label { get; set; }

    /// <summary>A hint that the editor shows next to the attribute, or <see langword="null"/> for none.</summary>
    public string? Description { get; set; }

    /// <summary>
    /// True (the default) when a rule can list several values for <c>In</c> and <c>NotIn</c>. When it is
    /// <see langword="false"/>, the editor takes one value from the list of allowed values. It has an effect
    /// only for an attribute that has allowed values or has the kind <see cref="TargetingAttributeKind.Boolean"/>.
    /// </summary>
    public bool MultiValue { get; set; } = true;

    /// <summary>
    /// The allowed values. Only a <see cref="TargetingAttributeKind.String"/> attribute can have them. An
    /// empty list means that the operator types the value. A <see cref="TargetingAttributeKind.Boolean"/>
    /// attribute always offers <c>true</c> and <c>false</c>.
    /// </summary>
    public IList<TargetingAttributeValue> Values { get; } = [];

    internal string DisplayLabel => string.IsNullOrWhiteSpace(Label) ? Name : Label;
}
