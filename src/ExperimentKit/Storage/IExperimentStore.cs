namespace ExperimentKit;

/// <summary>
/// The port to the storage of experiments. A store saves and loads; it has no business rules.
/// <see cref="IExperimentManager"/> decides (validation, status transitions, version increment) and
/// gives the store the new <see cref="Experiment"/>. A stopped experiment stays in the store, so its
/// key cannot be used again.
/// </summary>
public interface IExperimentStore
{
    /// <summary>Lists experiments in the order of creation.</summary>
    /// <param name="status">A status filter, or <see langword="null"/> for all experiments.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The experiments.</returns>
    Task<IReadOnlyList<Experiment>> ListAsync(ExperimentStatus? status, CancellationToken ct);

    /// <summary>Gets one experiment.</summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The experiment, or <see langword="null"/> when it does not exist.</returns>
    Task<Experiment?> GetAsync(string key, CancellationToken ct);

    /// <summary>
    /// Gets an opaque string that changes when any experiment is created, changed or deleted. It is
    /// cheap to read (spec R-48).
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The change token.</returns>
    Task<string> GetChangeTokenAsync(CancellationToken ct);

    /// <summary>Saves a new experiment.</summary>
    /// <param name="experiment">The experiment.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <exception cref="DuplicateExperimentKeyException">An experiment with this key exists.</exception>
    Task InsertAsync(Experiment experiment, CancellationToken ct);

    /// <summary>Saves a changed experiment when the stored version is the expected version.</summary>
    /// <param name="experiment">The new state. Its key identifies the stored experiment.</param>
    /// <param name="expectedVersion">The version that the stored experiment must have.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <exception cref="ExperimentNotFoundException">The experiment does not exist.</exception>
    /// <exception cref="ExperimentConcurrencyException">The stored version is not the expected version. Nothing changes.</exception>
    Task UpdateAsync(Experiment experiment, int expectedVersion, CancellationToken ct);

    /// <summary>Deletes an experiment when the stored version is the expected version.</summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="expectedVersion">The version that the stored experiment must have.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <exception cref="ExperimentNotFoundException">The experiment does not exist.</exception>
    /// <exception cref="ExperimentConcurrencyException">The stored version is not the expected version. Nothing changes.</exception>
    Task DeleteAsync(string key, int expectedVersion, CancellationToken ct);

    /// <summary>
    /// Removes a subject ID from the forced variants of every experiment, whatever its status, and
    /// gives each changed experiment the next version and the update time <paramref name="now"/>
    /// (the right to erasure; see the privacy guide). Experiments that do not have the subject do
    /// not change.
    /// </summary>
    /// <remarks>
    /// The built-in stores do this in one transaction (EF Core) or under one lock (in memory): every
    /// experiment changes or none does. The default implementation of this member, for a custom
    /// store, changes one experiment at a time with <see cref="UpdateAsync"/> and retries a version
    /// conflict up to five times. It is not atomic across experiments. Override it when the storage
    /// can do better. When it fails after it changed some experiments, it throws a
    /// <see cref="SubjectRemovalIncompleteException"/> that lists them.
    /// </remarks>
    /// <param name="subjectId">The subject ID. It is compared byte for byte.</param>
    /// <param name="now">The update time of each changed experiment.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The changed experiments in the order of creation, as they are now stored. It is empty when no experiment had the subject.</returns>
    async Task<IReadOnlyList<Experiment>> RemoveSubjectAsync(string subjectId, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(subjectId);
        const int attempts = 5;
        var changed = new List<Experiment>();
        try
        {
            await RemoveSubjectCoreAsync(subjectId, now, changed, attempts, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (changed.Count > 0 && ex is not OperationCanceledException)
        {
            throw new SubjectRemovalIncompleteException(changed, ex);
        }

        return changed;
    }

    private async Task RemoveSubjectCoreAsync(string subjectId, DateTimeOffset now, List<Experiment> changed, int attempts, CancellationToken ct)
    {
        foreach (var listed in await ListAsync(null, ct).ConfigureAwait(false))
        {
            var current = listed;
            for (var attempt = 1; current.ForcedVariants.ContainsKey(subjectId); attempt++)
            {
                var forced = new Dictionary<string, string>(current.ForcedVariants, StringComparer.Ordinal);
                forced.Remove(subjectId);
                var next = current with { ForcedVariants = forced, Version = current.Version + 1, UpdatedAt = now };
                try
                {
                    await UpdateAsync(next, current.Version, ct).ConfigureAwait(false);
                    changed.Add(next);
                    break;
                }
                catch (ExperimentNotFoundException)
                {
                    // A draft was deleted since the list. The subject went with it.
                    break;
                }
                catch (ExperimentConcurrencyException) when (attempt < attempts)
                {
                    var reloaded = await GetAsync(current.Key, ct).ConfigureAwait(false);
                    if (reloaded is null)
                    {
                        break;
                    }

                    current = reloaded;
                }
            }
        }
    }
}
