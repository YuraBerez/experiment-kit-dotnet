namespace ExperimentKit.AdminKit.Internal;

/// <summary>
/// The maximum lengths of the text fields of the module pages. AdminKit 1.2.0 renders <c>maxlength="0"</c> when a
/// field has no explicit limit, so each field sets one. The first two follow the limits of the core validator.
/// </summary>
internal static class FieldLimits
{
    /// <summary>A variant key: the same limit as the experiment key (64).</summary>
    public const int VariantKey = 64;

    /// <summary>A payload: 8192 UTF-8 bytes at most, so 8192 characters at most.</summary>
    public const int Payload = 8192;

    /// <summary>The values of a free-text condition: up to 500 values, separated by commas (no limit in the core).</summary>
    public const int ConditionValues = 8192;

    /// <summary>The value of one subject attribute in the preview (no limit in the core).</summary>
    public const int AttributeValue = 1024;

    /// <summary>The free lines "name=value" of the preview (no limit in the core).</summary>
    public const int AttributeLines = 8192;
}
