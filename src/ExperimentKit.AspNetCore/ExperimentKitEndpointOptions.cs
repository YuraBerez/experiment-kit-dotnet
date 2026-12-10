using Microsoft.AspNetCore.Http;

namespace ExperimentKit.AspNetCore;

/// <summary>
/// The options of the endpoints and of <see cref="ClaimsSubjectResolver"/> (spec R-57, R-58).
/// </summary>
public sealed class ExperimentKitEndpointOptions
{
    /// <summary>
    /// Gets or sets the name of the header that has the client-reported <c>platform</c>. The
    /// default is <c>X-Client-Platform</c>. A client can set this value to anything.
    /// </summary>
    public string PlatformHeader { get; set; } = "X-Client-Platform";

    /// <summary>
    /// Gets or sets the name of the header that has the client-reported <c>appVersion</c>. The
    /// default is <c>X-Client-Version</c>. A client can set this value to anything.
    /// </summary>
    public string AppVersionHeader { get; set; } = "X-Client-Version";

    /// <summary>
    /// Gets or sets the name of the header that has the <c>country</c>. The default is
    /// <see langword="null"/>: no header is read. Set it only for a header that your own proxy or
    /// GeoIP step writes and that the proxy removes from client requests.
    /// </summary>
    public string? TrustedCountryHeader { get; set; }

    /// <summary>
    /// Gets or sets a callback that adds trusted attributes to the subject, for example
    /// <c>plan=premium</c>. It runs last and can replace any attribute. It is the only way to set a
    /// custom attribute.
    /// </summary>
    public Func<HttpContext, ExperimentSubjectBuilder, CancellationToken, ValueTask>? EnrichSubject { get; set; }

    /// <summary>
    /// Gets or sets a value that tells <c>MapExperimentKit</c> to map <c>POST {prefix}/exposures</c>
    /// (spec R-36b). The default is <see langword="false"/>: the client sends the exposure to the
    /// analytics tool (spec R-36a).
    /// </summary>
    public bool MapExposureEndpoint { get; set; }
}
