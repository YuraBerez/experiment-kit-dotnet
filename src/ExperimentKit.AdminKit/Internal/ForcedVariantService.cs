using AdminKit;

namespace ExperimentKit.AdminKit.Internal;

/// <summary>
/// Sets or removes a forced variant (spec R-61b, R-63). It checks <c>experiments.forced</c>, checks the
/// reason, and writes the audit entries around the manager call. The user tab and the forced-variants
/// page use it, so both write the same action names. The audit entry has the reason, the experiment key
/// (the target), the user ID, and the forced variant key before and after (<see langword="null"/> for none).
/// </summary>
internal sealed class ForcedVariantService(
    IAdminAuthorization access,
    IAdminAuditLog audit,
    IExperimentManager manager)
{
    public const string SetAction = "experiments.forced.set";

    public const string RemoveAction = "experiments.forced.remove";

    /// <summary>Sets the forced variant of a subject.</summary>
    /// <param name="experiment">The experiment as the caller read it: its <see cref="Experiment.Version"/> is the expected version.</param>
    /// <param name="subjectId">The subject ID.</param>
    /// <param name="variantKey">The variant key.</param>
    /// <param name="reason">The reason (1 to 1000 characters after trimming).</param>
    /// <param name="ct">The cancellation token.</param>
    /// <exception cref="AdminForbiddenException">The admin does not have <c>experiments.forced</c>.</exception>
    /// <exception cref="ExperimentAdminInputException">The reason is not valid. Nothing runs and no audit entry is written.</exception>
    public async Task<Experiment> SetAsync(Experiment experiment, string subjectId, string variantKey, string? reason, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(experiment);
        await access.EnsurePermissionAsync(ExperimentsPermissions.Forced, ct).ConfigureAwait(false);
        var checkedReason = ReasonRule.Require(reason);
        var before = Before(experiment, subjectId);
        var entry = new AdminAuditEntry(SetAction, ExperimentAdminService.TargetType, experiment.Key, new { UserId = subjectId, Variant = before }, null, checkedReason);
        return await audit.WriteAroundAsync(
            entry,
            c => manager.SetForcedVariantAsync(experiment.Key, subjectId, variantKey, experiment.Version, c),
            _ => AdminAuditResult.Succeeded(new { UserId = subjectId, Variant = variantKey }),
            ct).ConfigureAwait(false);
    }

    /// <summary>Removes the forced variant of a subject.</summary>
    /// <inheritdoc cref="SetAsync"/>
    public async Task<Experiment> RemoveAsync(Experiment experiment, string subjectId, string? reason, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(experiment);
        await access.EnsurePermissionAsync(ExperimentsPermissions.Forced, ct).ConfigureAwait(false);
        var checkedReason = ReasonRule.Require(reason);
        var before = Before(experiment, subjectId);
        var entry = new AdminAuditEntry(RemoveAction, ExperimentAdminService.TargetType, experiment.Key, new { UserId = subjectId, Variant = before }, null, checkedReason);
        return await audit.WriteAroundAsync(
            entry,
            c => manager.RemoveForcedVariantAsync(experiment.Key, subjectId, experiment.Version, c),
            _ => AdminAuditResult.Succeeded(new { UserId = subjectId, Variant = (string?)null }),
            ct).ConfigureAwait(false);
    }

    private static string? Before(Experiment experiment, string subjectId) =>
        experiment.ForcedVariants.TryGetValue(subjectId, out var variant) ? variant : null;
}
