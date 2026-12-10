using AdminKit;

namespace ExperimentKit.AdminKit.Internal;

/// <summary>
/// The reads of the module. Each method checks <c>experiments.read</c> itself, because a page
/// permission only hides the page and the same component can be used elsewhere (AdminKit
/// <c>docs/modules.md</c>, rules 8 and 12).
/// </summary>
internal sealed class ExperimentReadService(
    IAdminAuthorization access,
    IExperimentManager manager,
    ExperimentKitAdminOptions options,
    IServiceProvider services)
{
    /// <summary>True when the host set <see cref="ExperimentKitAdminOptions.ResolveSubjectAsync"/>.</summary>
    public bool HasSubjectCallback => options.ResolveSubjectAsync is not null;

    public async Task<IReadOnlyList<Experiment>> ListAsync(ExperimentStatus? status, CancellationToken ct)
    {
        await access.EnsurePermissionAsync(ExperimentsPermissions.Read, ct).ConfigureAwait(false);
        return await manager.ListAsync(status, ct).ConfigureAwait(false);
    }

    public async Task<Experiment?> GetAsync(string key, CancellationToken ct)
    {
        await access.EnsurePermissionAsync(ExperimentsPermissions.Read, ct).ConfigureAwait(false);
        return await manager.GetAsync(key, ct).ConfigureAwait(false);
    }

    public async Task<ExperimentPreview> PreviewAsync(string key, ExperimentSubject subject, CancellationToken ct)
    {
        await access.EnsurePermissionAsync(ExperimentsPermissions.Read, ct).ConfigureAwait(false);
        return await manager.PreviewAsync(key, subject, ct).ConfigureAwait(false);
    }

    /// <summary>Gives the subject of an AdminKit user (spec R-61c) and its previews of all experiments that are not stopped (spec R-46b).</summary>
    public async Task<UserExperiments> PreviewUserAsync(AdminUserRef user, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        await access.EnsurePermissionAsync(ExperimentsPermissions.Read, ct).ConfigureAwait(false);
        var subject = options.ResolveSubjectAsync is { } resolve
            ? await resolve(user, services, ct).ConfigureAwait(false)
            : new ExperimentSubject(user.UserId);
        var previews = await manager.PreviewAllAsync(subject, ct).ConfigureAwait(false);
        return new UserExperiments(subject, previews);
    }

    /// <summary>The estimate of a change (spec R-46a, R-64). It changes nothing.</summary>
    public async Task<ReassignmentEstimate> EstimateAsync(Experiment current, ExperimentDefinition proposed, CancellationToken ct)
    {
        await access.EnsurePermissionAsync(ExperimentsPermissions.Read, ct).ConfigureAwait(false);
        return manager.EstimateReassignment(current, proposed);
    }
}

/// <summary>The subject of a user and the previews for it.</summary>
internal sealed record UserExperiments(ExperimentSubject Subject, IReadOnlyList<ExperimentPreview> Previews);
