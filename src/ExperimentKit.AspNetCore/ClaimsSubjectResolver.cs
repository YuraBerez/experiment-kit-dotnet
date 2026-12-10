using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace ExperimentKit.AspNetCore;

/// <summary>
/// The default <see cref="ISubjectResolver"/> (spec R-57). The subject ID comes from the
/// <c>sub</c> claim, or else from the <see cref="ClaimTypes.NameIdentifier"/> claim, of the
/// authenticated user. An anonymous request has no subject.
/// </summary>
public sealed class ClaimsSubjectResolver : ISubjectResolver
{
    private readonly ExperimentKitEndpointOptions options;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="options">The endpoint options.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public ClaimsSubjectResolver(IOptions<ExperimentKitEndpointOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        this.options = options.Value;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    public async ValueTask<ExperimentSubject?> ResolveAsync(HttpContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);

        var user = context.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var id = user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }

        var builder = new ExperimentSubjectBuilder(id)
        {
            Platform = ReadHeader(context, options.PlatformHeader),
            AppVersion = ReadHeader(context, options.AppVersionHeader),
            Country = ReadHeader(context, options.TrustedCountryHeader),
        };

        if (options.EnrichSubject is { } enrich)
        {
            await enrich(context, builder, ct).ConfigureAwait(false);
        }

        return builder.Build();
    }

    private static string? ReadHeader(HttpContext context, string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        var value = context.Request.Headers[name].ToString();
        return value.Length == 0 ? null : value;
    }
}
