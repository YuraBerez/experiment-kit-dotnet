using AdminKit;

namespace ExperimentKit.AdminKit.Internal;

/// <summary>
/// The writes of the module (spec R-63). Each write checks its permission, checks the reason, then
/// runs the manager call between an <c>attempted</c> and a result audit entry. AdminKit 0.4 actions
/// target users and entities only, so these writes are not AdminKit actions; the dialogs of the
/// pages call this service. The manager commits outside the AdminKit transaction, so the audit
/// entries use <see cref="IAdminAuditLog.WriteAroundAsync{T}(AdminAuditEntry, Func{CancellationToken, Task{T}}, Func{T, AdminAuditResult}, CancellationToken)"/>.
/// </summary>
internal sealed class ExperimentAdminService(
    IAdminAuthorization access,
    IAdminAuditLog audit,
    IExperimentManager manager)
{
    public const string TargetType = "experiment";

    public Task<Experiment> CreateAsync(ExperimentDefinition definition, string? reason, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return RunAsync("experiments.create", ExperimentsPermissions.Edit, definition.Key, reason, false, c => manager.CreateAsync(definition, c), ct);
    }

    public Task<Experiment> UpdateAsync(ExperimentDefinition definition, int expectedVersion, string? reason, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return RunAsync("experiments.update", ExperimentsPermissions.Edit, definition.Key, reason, false, c => manager.UpdateAsync(definition, expectedVersion, c), ct);
    }

    public Task<Experiment> StartAsync(string key, int expectedVersion, string? reason, CancellationToken ct) =>
        RunAsync("experiments.start", ExperimentsPermissions.Lifecycle, key, reason, false, c => manager.StartAsync(key, expectedVersion, c), ct);

    public Task<Experiment> PauseAsync(string key, int expectedVersion, string? reason, CancellationToken ct) =>
        RunAsync("experiments.pause", ExperimentsPermissions.Lifecycle, key, reason, false, c => manager.PauseAsync(key, expectedVersion, c), ct);

    public Task<Experiment> ResumeAsync(string key, int expectedVersion, string? reason, CancellationToken ct) =>
        RunAsync("experiments.resume", ExperimentsPermissions.Lifecycle, key, reason, false, c => manager.ResumeAsync(key, expectedVersion, c), ct);

    public Task<Experiment> StopAsync(string key, int expectedVersion, string? reason, CancellationToken ct) =>
        RunAsync("experiments.stop", ExperimentsPermissions.Lifecycle, key, reason, true, c => manager.StopAsync(key, expectedVersion, c), ct);

    public Task<Experiment> ReshuffleAsync(string key, int expectedVersion, string? reason, CancellationToken ct) =>
        RunAsync("experiments.reshuffle", ExperimentsPermissions.Lifecycle, key, reason, true, c => manager.ReshuffleAsync(key, expectedVersion, c), ct);

    public Task<Experiment> ApplyNowAsync(string key, int expectedVersion, string? reason, CancellationToken ct) =>
        RunAsync("experiments.apply_now", ExperimentsPermissions.Edit, key, reason, true, c => manager.ApplyNowAsync(key, expectedVersion, c), ct);

    public async Task DeleteDraftAsync(string key, int expectedVersion, string? reason, CancellationToken ct)
    {
        await access.EnsurePermissionAsync(ExperimentsPermissions.Lifecycle, ct).ConfigureAwait(false);
        var entry = new AdminAuditEntry("experiments.delete", TargetType, key, Reason: ReasonRule.Optional(reason));
        await audit.WriteAroundAsync(
            entry,
            async c =>
            {
                await manager.DeleteDraftAsync(key, expectedVersion, c).ConfigureAwait(false);
                return true;
            },
            _ => AdminAuditResult.Succeeded(),
            ct).ConfigureAwait(false);
    }

    private async Task<Experiment> RunAsync(
        string action, string permission, string key, string? reason, bool reasonRequired, Func<CancellationToken, Task<Experiment>> write, CancellationToken ct)
    {
        await access.EnsurePermissionAsync(permission, ct).ConfigureAwait(false);
        var entry = new AdminAuditEntry(action, TargetType, key, Reason: reasonRequired ? ReasonRule.Require(reason) : ReasonRule.Optional(reason));
        return await audit.WriteAroundAsync(
            entry,
            write,
            changed => AdminAuditResult.Succeeded(new { Status = changed.Status.ToString(), changed.Version }),
            ct).ConfigureAwait(false);
    }
}
