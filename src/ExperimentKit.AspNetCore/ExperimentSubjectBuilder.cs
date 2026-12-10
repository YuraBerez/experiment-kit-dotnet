namespace ExperimentKit.AspNetCore;

/// <summary>
/// Builds an <see cref="ExperimentSubject"/>. <see cref="ExperimentKitEndpointOptions.EnrichSubject"/>
/// gets one to add trusted attributes (spec R-57).
/// </summary>
public sealed class ExperimentSubjectBuilder
{
    private readonly Dictionary<string, string> attributes = new(StringComparer.Ordinal);

    /// <summary>Initializes a new instance.</summary>
    /// <param name="id">The subject ID.</param>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    public ExperimentSubjectBuilder(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        Id = id;
    }

    /// <summary>Gets or sets the subject ID.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets the country (attribute <c>country</c>).</summary>
    public string? Country { get; set; }

    /// <summary>Gets or sets the platform (attribute <c>platform</c>).</summary>
    public string? Platform { get; set; }

    /// <summary>Gets or sets the app version (attribute <c>appVersion</c>).</summary>
    public string? AppVersion { get; set; }

    /// <summary>
    /// Sets an attribute by name. The names <c>country</c>, <c>platform</c> and <c>appVersion</c> set
    /// the matching property. Another name is a custom attribute. A <see langword="null"/> value
    /// removes the attribute.
    /// </summary>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The value, or <see langword="null"/> to remove it.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty.</exception>
    public ExperimentSubjectBuilder SetAttribute(string name, string? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        switch (name)
        {
            case "country":
                Country = value;
                break;
            case "platform":
                Platform = value;
                break;
            case "appVersion":
                AppVersion = value;
                break;
            default:
                if (value is null)
                {
                    attributes.Remove(name);
                }
                else
                {
                    attributes[name] = value;
                }

                break;
        }

        return this;
    }

    /// <summary>Makes the subject.</summary>
    /// <returns>The subject with a copy of the custom attributes.</returns>
    public ExperimentSubject Build() => new(Id)
    {
        Country = Country,
        Platform = Platform,
        AppVersion = AppVersion,
        Attributes = new Dictionary<string, string>(attributes, StringComparer.Ordinal),
    };
}
