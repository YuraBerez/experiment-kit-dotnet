using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace ExperimentKit.AspNetCore;

/// <summary>Registration of the ExperimentKit endpoints and of the subject resolver.</summary>
public static class ExperimentKitEndpointExtensions
{
    /// <summary>
    /// Registers the endpoint options and <see cref="ClaimsSubjectResolver"/> as the default
    /// <see cref="ISubjectResolver"/> (spec R-57). A resolver that the host registered before stays.
    /// The call can be repeated.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="configure">An optional action that sets the options.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static ExperimentKitBuilder AddEndpoints(this ExperimentKitBuilder builder, Action<ExperimentKitEndpointOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var options = builder.Services.AddOptions<ExperimentKitEndpointOptions>();
        if (configure is not null)
        {
            options.Configure(configure);
        }

        builder.Services.TryAddScoped<ISubjectResolver, ClaimsSubjectResolver>();
        return builder;
    }

    /// <summary>
    /// Registers the resolver of the host as a scoped <see cref="ISubjectResolver"/> (spec R-57a).
    /// It replaces the default resolver and a resolver that was registered before. Use it for
    /// anonymous subjects, with <c>AllowAnonymous()</c> on the endpoint group.
    /// </summary>
    /// <typeparam name="TResolver">The resolver type.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    public static ExperimentKitBuilder AddSubjectResolver<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TResolver>(this ExperimentKitBuilder builder)
        where TResolver : class, ISubjectResolver
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.RemoveAll<ISubjectResolver>();
        builder.Services.AddScoped<ISubjectResolver, TResolver>();
        return builder;
    }

    /// <summary>
    /// Maps the endpoints of spec R-55 under <paramref name="prefix"/> and returns the route group.
    /// The group requires authorization with the default policy (spec R-56). Call
    /// <c>AllowAnonymous()</c> on the group to permit anonymous calls. Call
    /// <see cref="AddEndpoints"/> first.
    /// </summary>
    /// <param name="endpoints">The route builder.</param>
    /// <param name="prefix">The path prefix. The default is <c>/experiments</c>.</param>
    /// <returns>The route group.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No <see cref="ISubjectResolver"/> is registered. Call <see cref="AddEndpoints"/>.</exception>
    public static RouteGroupBuilder MapExperimentKit(this IEndpointRouteBuilder endpoints, string prefix = "/experiments")
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(prefix);

        var services = endpoints.ServiceProvider;
        if (!IsResolverRegistered(services))
        {
            throw new InvalidOperationException("No ISubjectResolver is registered. Call AddEndpoints() on the builder that AddExperimentKit returns.");
        }

        var group = endpoints.MapGroup(prefix);
        group.RequireAuthorization();
        group.AddEndpointFilter(ExperimentEndpoints.NoStoreAsync);
        group.MapGet("/assignments", ExperimentEndpoints.GetAssignmentsAsync);
        group.MapGet("/assignments/{key}", ExperimentEndpoints.GetAssignmentAsync);
        if (services.GetRequiredService<IOptions<ExperimentKitEndpointOptions>>().Value.MapExposureEndpoint)
        {
            group.MapPost("/exposures", ExperimentEndpoints.PostExposureAsync);
        }

        return group;
    }

    private static bool IsResolverRegistered(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        return scope.ServiceProvider.GetService<ISubjectResolver>() is not null;
    }
}
