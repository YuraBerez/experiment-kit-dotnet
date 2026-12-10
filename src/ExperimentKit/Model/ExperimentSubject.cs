namespace ExperimentKit;

/// <summary>The unit that gets a variant: a user or a device, with its attributes.</summary>
/// <param name="Id">
/// The subject ID, 1 to 256 UTF-16 characters. It is used byte for byte (UTF-8) in the hash: no
/// trim, no case change, no Unicode normalization.
/// </param>
public sealed record ExperimentSubject(string Id)
{
    /// <summary>The maximum length of a subject ID, in UTF-16 characters.</summary>
    public const int MaxIdLength = 256;

    /// <summary>The ISO 3166-1 alpha-2 country code (attribute <c>country</c>, compared without case).</summary>
    public string? Country { get; init; }

    /// <summary>The platform, for example <c>ios</c>, <c>android</c> or <c>web</c> (attribute <c>platform</c>, compared without case).</summary>
    public string? Platform { get; init; }

    /// <summary>The app version, for example <c>2.3.0</c> (attribute <c>appVersion</c>).</summary>
    public string? AppVersion { get; init; }

    /// <summary>
    /// Custom attributes. A targeting condition with an attribute name that is not
    /// <c>country</c>, <c>platform</c> or <c>appVersion</c> reads its value here.
    /// </summary>
    public IReadOnlyDictionary<string, string> Attributes { get; init; } = EmptyDictionary.Instance;
}
