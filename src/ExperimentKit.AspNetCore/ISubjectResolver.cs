using Microsoft.AspNetCore.Http;

namespace ExperimentKit.AspNetCore;

/// <summary>
/// Makes the <see cref="ExperimentSubject"/> from a request (spec R-57). The default is
/// <see cref="ClaimsSubjectResolver"/>. A host that needs anonymous subjects registers its own
/// resolver with <see cref="ExperimentKitEndpointExtensions.AddSubjectResolver{TResolver}"/>. The
/// library ships no anonymous resolver (spec R-57a).
/// </summary>
/// <remarks>
/// The endpoints resolve the resolver from the request scope. A subject ID that the client chooses
/// lets the client choose its variant: use such an ID only for low-stakes tests of the user
/// interface.
/// </remarks>
public interface ISubjectResolver
{
    /// <summary>Makes the subject of the request.</summary>
    /// <param name="context">The HTTP context of the request.</param>
    /// <param name="ct">The cancellation token of the request.</param>
    /// <returns>
    /// The subject, or <see langword="null"/> when the request has no subject. The endpoint then
    /// gives <c>400</c> (spec R-59).
    /// </returns>
    ValueTask<ExperimentSubject?> ResolveAsync(HttpContext context, CancellationToken ct);
}
