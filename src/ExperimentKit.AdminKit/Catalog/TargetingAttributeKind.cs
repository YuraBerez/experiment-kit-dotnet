namespace ExperimentKit.AdminKit;

/// <summary>
/// The kind of a targeting attribute. The editor of the module uses it to offer the operators that
/// are valid for the attribute (spec R-61f). More values can be added in a minor release.
/// </summary>
public enum TargetingAttributeKind
{
    /// <summary>A text value. The operators are <c>In</c>, <c>NotIn</c>, <c>Exists</c> and <c>NotExists</c>.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "The kind names the value type of a targeting attribute, as the spec and the guide do.")]
    String = 0,

    /// <summary>A decimal number. The operators are <c>NumberAtLeast</c>, <c>NumberBelow</c>, <c>Exists</c> and <c>NotExists</c>.</summary>
    Number = 1,

    /// <summary>An app version such as <c>2.1.0</c>. The operators are <c>VersionAtLeast</c>, <c>VersionBelow</c>, <c>Exists</c> and <c>NotExists</c>.</summary>
    Version = 2,

    /// <summary>The text <c>true</c> or <c>false</c>. The operators are <c>In</c>, <c>NotIn</c>, <c>Exists</c> and <c>NotExists</c>.</summary>
    Boolean = 3,
}
