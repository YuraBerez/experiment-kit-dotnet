namespace ExperimentKit;

/// <summary>The operator of a targeting condition. More values can be added in a minor release.</summary>
public enum TargetingOperator
{
    /// <summary>The attribute value is equal to one of the values (1 to 500 values, ordinal, without case).</summary>
    In = 0,

    /// <summary>The attribute value is not equal to any of the values (1 to 500 values). A missing attribute does not match.</summary>
    NotIn = 1,

    /// <summary>The version is greater than or equal to the value (1 value).</summary>
    VersionAtLeast = 2,

    /// <summary>The version is less than the value (1 value).</summary>
    VersionBelow = 3,

    /// <summary>The number is greater than or equal to the value (1 value, invariant culture).</summary>
    NumberAtLeast = 4,

    /// <summary>The number is less than the value (1 value, invariant culture).</summary>
    NumberBelow = 5,

    /// <summary>The subject has the attribute (no values).</summary>
    Exists = 6,

    /// <summary>The subject does not have the attribute (no values).</summary>
    NotExists = 7,
}
