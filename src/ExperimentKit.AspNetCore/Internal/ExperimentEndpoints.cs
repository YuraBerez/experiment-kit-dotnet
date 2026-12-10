using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace ExperimentKit.AspNetCore;

/// <summary>The handlers of the endpoints. They only bind, call the evaluator and write the result.</summary>
internal static class ExperimentEndpoints
{
    private const string NoSubjectDetail = "The request has no experiment subject.";

    public static async Task<IResult> GetAssignmentsAsync(
        HttpContext http, ISubjectResolver resolver, IExperimentEvaluator evaluator, CancellationToken ct)
    {
        var subject = await ResolveAsync(http, resolver, ct).ConfigureAwait(false);
        if (subject is null)
        {
            return NoSubject();
        }

        var assignments = await evaluator.EvaluateAllAsync(subject, ct).ConfigureAwait(false);
        var body = AssignmentJson.WriteList(assignments);
        var tag = EntityTag.Compute(body);
        http.Response.Headers.ETag = tag;

        return EntityTag.Matches(http.Request.Headers.IfNoneMatch, tag)
            ? Results.StatusCode(StatusCodes.Status304NotModified)
            : Results.Bytes(body, "application/json");
    }

    public static async Task<IResult> GetAssignmentAsync(
        string key, string? track, HttpContext http, ISubjectResolver resolver, IExperimentEvaluator evaluator, CancellationToken ct)
    {
        var subject = await ResolveAsync(http, resolver, ct).ConfigureAwait(false);
        if (subject is null)
        {
            return NoSubject();
        }

        var options = new EvaluationOptions { TrackExposure = !string.Equals(track, "false", StringComparison.OrdinalIgnoreCase) };
        var assignment = await evaluator.EvaluateAsync(key, subject, options, ct).ConfigureAwait(false);
        return Results.Bytes(AssignmentJson.WriteSingle(assignment), "application/json");
    }

    public static async Task<IResult> PostExposureAsync(
        HttpContext http, ISubjectResolver resolver, IExperimentEvaluator evaluator, CancellationToken ct)
    {
        var request = await ReadExposureAsync(http.Request, ct).ConfigureAwait(false);
        if (string.IsNullOrEmpty(request?.Experiment) || string.IsNullOrEmpty(request.Variant))
        {
            return Results.Problem(
                title: "The exposure is not valid.",
                detail: "The body needs the properties experiment and variant.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var subject = await ResolveAsync(http, resolver, ct).ConfigureAwait(false);
        if (subject is null)
        {
            return NoSubject();
        }

        var assignment = await evaluator
            .EvaluateAsync(request.Experiment, subject, new EvaluationOptions { TrackExposure = false }, ct)
            .ConfigureAwait(false);
        if (!string.Equals(assignment.VariantKey, request.Variant, StringComparison.Ordinal))
        {
            return Results.Problem(
                title: "The variant is not the assigned variant.",
                detail: "The subject has another variant of this experiment, or none.",
                statusCode: StatusCodes.Status409Conflict);
        }

        await evaluator.TrackExposureAsync(assignment, subject, ct).ConfigureAwait(false);
        return Results.NoContent();
    }

    /// <summary>Sets <c>Cache-Control: no-store</c> on each response of the group (spec R-59).</summary>
    public static async ValueTask<object?> NoStoreAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        return await next(context).ConfigureAwait(false);
    }

    /// <summary>
    /// Reads the body here, not with parameter binding, so that a body that is not JSON gives the
    /// documented problem details with <c>no-store</c> (spec R-59) and not a bare framework 400.
    /// </summary>
    private static async Task<ExposureRequest?> ReadExposureAsync(HttpRequest request, CancellationToken ct)
    {
        if (!request.HasJsonContentType())
        {
            return null;
        }

        try
        {
            return await request.ReadFromJsonAsync<ExposureRequest>(ct).ConfigureAwait(false);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private static async Task<ExperimentSubject?> ResolveAsync(HttpContext http, ISubjectResolver resolver, CancellationToken ct)
    {
        var subject = await resolver.ResolveAsync(http, ct).ConfigureAwait(false);
        if (subject is null || subject.Id.Length == 0 || subject.Id.Length > ExperimentSubject.MaxIdLength)
        {
            return null;
        }

        return subject;
    }

    private static IResult NoSubject() => Results.Problem(
        title: "No experiment subject.",
        detail: NoSubjectDetail,
        statusCode: StatusCodes.Status400BadRequest);
}
