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
}
