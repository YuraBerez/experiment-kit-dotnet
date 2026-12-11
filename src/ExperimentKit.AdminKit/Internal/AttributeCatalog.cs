namespace ExperimentKit.AdminKit.Internal;

/// <summary>The built-in catalog, the check of a catalog and the rules of the editor that depend on it (spec R-61e, R-61f).</summary>
internal static class AttributeCatalog
{
    public const int MaxNameLength = 64;

    private static readonly TargetingOperator[] Presence = [TargetingOperator.Exists, TargetingOperator.NotExists];

    /// <summary>The attributes that the catalog has by default (spec R-23).</summary>
    public static List<TargetingAttributeDefinition> CreateBuiltIns()
    {
        var platform = new TargetingAttributeDefinition("platform") { Label = "Platform" };
        platform.Values.Add(new TargetingAttributeValue("ios", "iOS"));
        platform.Values.Add(new TargetingAttributeValue("android", "Android"));
        platform.Values.Add(new TargetingAttributeValue("web", "Web"));
        return
        [
            new TargetingAttributeDefinition("country") { Label = "Country", Description = "ISO 3166-1 alpha-2 code, for example UA." },
            platform,
            new TargetingAttributeDefinition("appVersion", TargetingAttributeKind.Version) { Label = "App version" },
        ];
    }

    /// <summary>Throws <see cref="InvalidOperationException"/> for a catalog that the editor cannot use.</summary>
    public static void Validate(IEnumerable<TargetingAttributeDefinition> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var attribute in attributes)
        {
            if (attribute is null)
            {
                throw new InvalidOperationException("The attribute catalog has a null entry.");
            }

            if (string.IsNullOrWhiteSpace(attribute.Name) || attribute.Name.Length > MaxNameLength)
            {
                throw new InvalidOperationException($"The attribute name '{attribute.Name}' must have 1 to {MaxNameLength} characters.");
            }

            if (!names.Add(attribute.Name))
            {
                throw new InvalidOperationException($"The attribute '{attribute.Name}' is in the catalog more than once.");
            }

            if (!Enum.IsDefined(attribute.Kind))
            {
                throw new InvalidOperationException($"The attribute '{attribute.Name}' has an unknown kind.");
            }

            ValidateValues(attribute);
        }
    }

    /// <summary>True for the names that the evaluator reads from the subject itself (spec R-23).</summary>
    public static bool IsBuiltIn(string name) => name is "country" or "platform" or "appVersion";

    /// <summary>The attribute with this name, or <see langword="null"/> when the catalog does not have it.</summary>
    public static TargetingAttributeDefinition? Find(IEnumerable<TargetingAttributeDefinition> attributes, string? name) =>
        string.IsNullOrEmpty(name) ? null : attributes.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.Ordinal));

    /// <summary>
    /// The operators that the editor offers, in enum order. A custom attribute (<paramref name="attribute"/>
    /// is <see langword="null"/>) has all of them, and the <paramref name="current"/> operator always stays.
    /// </summary>
    public static IReadOnlyList<TargetingOperator> OperatorsFor(TargetingAttributeDefinition? attribute, TargetingOperator current)
    {
        IEnumerable<TargetingOperator> valid = attribute?.Kind switch
        {
            null => Enum.GetValues<TargetingOperator>(),
            TargetingAttributeKind.Number => [TargetingOperator.NumberAtLeast, TargetingOperator.NumberBelow, .. Presence],
            TargetingAttributeKind.Version => [TargetingOperator.VersionAtLeast, TargetingOperator.VersionBelow, .. Presence],
            _ => [TargetingOperator.In, TargetingOperator.NotIn, .. Presence],
        };
        return [.. Enum.GetValues<TargetingOperator>().Where(op => op == current || valid.Contains(op))];
    }

    /// <summary>The first operator of the list for an attribute, so a new condition is valid for its kind.</summary>
    public static TargetingOperator DefaultOperator(TargetingAttributeDefinition? attribute) =>
        OperatorsFor(attribute, TargetingOperator.Exists)[0];

    /// <summary>The values to choose from, or an empty list when the operator types the value.</summary>
    public static IReadOnlyList<TargetingAttributeValue> Choices(TargetingAttributeDefinition? attribute) => attribute switch
    {
        null => [],
        { Kind: TargetingAttributeKind.Boolean } => [new("true"), new("false")],
        { Kind: TargetingAttributeKind.String } => [.. attribute.Values],
        _ => [],
    };

    /// <summary>True when the operator takes no value.</summary>
    public static bool IsPresence(TargetingOperator op) => Presence.Contains(op);

    /// <summary>True when the operator takes a list of values.</summary>
    public static bool IsSet(TargetingOperator op) => op is TargetingOperator.In or TargetingOperator.NotIn;

    private static void ValidateValues(TargetingAttributeDefinition attribute)
    {
        if (attribute.Values.Count == 0)
        {
            return;
        }

        if (attribute.Kind != TargetingAttributeKind.String)
        {
            throw new InvalidOperationException($"The attribute '{attribute.Name}' has allowed values, but only a String attribute can have them.");
        }

        var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in attribute.Values)
        {
            if (value is null || string.IsNullOrWhiteSpace(value.Value))
            {
                throw new InvalidOperationException($"The attribute '{attribute.Name}' has an empty allowed value.");
            }

            if (value.Value.Contains(',', StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"The allowed value '{value.Value}' of the attribute '{attribute.Name}' has a comma.");
            }

            if (!values.Add(value.Value))
            {
                throw new InvalidOperationException($"The attribute '{attribute.Name}' has the allowed value '{value.Value}' more than once.");
            }
        }
    }
}
