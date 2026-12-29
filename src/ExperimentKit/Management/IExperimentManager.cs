namespace ExperimentKit;

/// <summary>
/// The management operations on experiments (spec R-43). Each write validates the input, checks the
/// status rules, increments the version and saves through <see cref="IExperimentStore"/>. Then it
/// refreshes the snapshot of this process before it returns (spec R-45) and calls the optional
/// <see cref="IAssignmentsChangedNotifier"/> (spec R-52d). Every error is an exception that
/// derives from <see cref="ExperimentKitException"/>.
/// </summary>
/// <remarks>
/// Every operation on one experiment takes an optional expected version. When it is
/// <see langword="null"/>, the operation uses the version that it just read.
/// </remarks>
public interface IExperimentManager
{
    /// <summary>Creates an experiment in the status <see cref="ExperimentStatus.Draft"/> (spec R-8, R-9).</summary>
    /// <param name="definition">The definition. When its salt is <see langword="null"/>, the manager makes a random salt.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The new experiment, with <see cref="Experiment.Version"/> 1 and <see cref="Experiment.Epoch"/> 1.</returns>
    /// <exception cref="ExperimentValidationException">The definition is not valid.</exception>
    /// <exception cref="DuplicateExperimentKeyException">An experiment with the key exists.</exception>
    Task<Experiment> CreateAsync(ExperimentDefinition definition, CancellationToken ct = default);

    /// <summary>Reads one experiment from the store.</summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The experiment, or <see langword="null"/> when it does not exist.</returns>
    Task<Experiment?> GetAsync(string key, CancellationToken ct = default);

    /// <summary>Lists experiments from the store in the order of creation.</summary>
    /// <param name="status">A status filter, or <see langword="null"/> for all experiments.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The experiments.</returns>
    Task<IReadOnlyList<Experiment>> ListAsync(ExperimentStatus? status = null, CancellationToken ct = default);

    /// <summary>
    /// Changes an experiment. The key of the definition identifies it. The salt of the definition is
    /// ignored; use <see cref="ReshuffleAsync"/> to change the salt.
    /// </summary>
    /// <param name="definition">The new definition.</param>
    /// <param name="expectedVersion">The version that the caller read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The changed experiment.</returns>
    /// <exception cref="ExperimentNotFoundException">The experiment does not exist.</exception>
    /// <exception cref="InvalidExperimentStateException">The experiment is stopped.</exception>
    /// <exception cref="ExperimentValidationException">The definition is not valid, or it breaks spec R-13.</exception>
    /// <exception cref="ExperimentConcurrencyException">The version is not the expected version.</exception>
    Task<Experiment> UpdateAsync(ExperimentDefinition definition, int? expectedVersion = null, CancellationToken ct = default);

    /// <summary>Starts a draft experiment (<see cref="ExperimentStatus.Draft"/> to <see cref="ExperimentStatus.Running"/>).</summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="expectedVersion">The version that the caller read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The changed experiment. <see cref="Experiment.StartedAt"/> is the current time.</returns>
    /// <exception cref="ExperimentNotFoundException">The experiment does not exist.</exception>
    /// <exception cref="InvalidExperimentStateException">The experiment is not a draft.</exception>
    /// <exception cref="ExperimentConcurrencyException">The version is not the expected version.</exception>
    Task<Experiment> StartAsync(string key, int? expectedVersion = null, CancellationToken ct = default);

    /// <summary>Pauses a running experiment.</summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="expectedVersion">The version that the caller read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The changed experiment.</returns>
    /// <exception cref="ExperimentNotFoundException">The experiment does not exist.</exception>
    /// <exception cref="InvalidExperimentStateException">The experiment is not running.</exception>
    /// <exception cref="ExperimentConcurrencyException">The version is not the expected version.</exception>
    Task<Experiment> PauseAsync(string key, int? expectedVersion = null, CancellationToken ct = default);

    /// <summary>Resumes a paused experiment. <see cref="Experiment.StartedAt"/> does not change.</summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="expectedVersion">The version that the caller read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The changed experiment.</returns>
    /// <exception cref="ExperimentNotFoundException">The experiment does not exist.</exception>
    /// <exception cref="InvalidExperimentStateException">The experiment is not paused.</exception>
    /// <exception cref="ExperimentConcurrencyException">The version is not the expected version.</exception>
    Task<Experiment> ResumeAsync(string key, int? expectedVersion = null, CancellationToken ct = default);

    /// <summary>Stops a running or paused experiment. The status is final.</summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="expectedVersion">The version that the caller read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The changed experiment. <see cref="Experiment.StoppedAt"/> is the current time.</returns>
    /// <exception cref="ExperimentNotFoundException">The experiment does not exist.</exception>
    /// <exception cref="InvalidExperimentStateException">The experiment is not running or paused.</exception>
    /// <exception cref="ExperimentConcurrencyException">The version is not the expected version.</exception>
    Task<Experiment> StopAsync(string key, int? expectedVersion = null, CancellationToken ct = default);

    /// <summary>Deletes a draft experiment. Its key can be used again.</summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="expectedVersion">The version that the caller read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <exception cref="ExperimentNotFoundException">The experiment does not exist.</exception>
    /// <exception cref="InvalidExperimentStateException">The experiment is not a draft.</exception>
    /// <exception cref="ExperimentConcurrencyException">The version is not the expected version.</exception>
    Task DeleteDraftAsync(string key, int? expectedVersion = null, CancellationToken ct = default);

    /// <summary>Sets the forced variant of one subject (spec R-30), for QA. It replaces an earlier one.</summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="subjectId">The subject ID.</param>
    /// <param name="variantKey">The variant key.</param>
    /// <param name="expectedVersion">The version that the caller read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The changed experiment.</returns>
    /// <exception cref="ExperimentNotFoundException">The experiment does not exist.</exception>
    /// <exception cref="InvalidExperimentStateException">The experiment is stopped.</exception>
    /// <exception cref="ExperimentValidationException">The variant does not exist, the subject ID is not valid, or there are more than 1000 forced variants.</exception>
    /// <exception cref="ExperimentConcurrencyException">The version is not the expected version.</exception>
    Task<Experiment> SetForcedVariantAsync(string key, string subjectId, string variantKey, int? expectedVersion = null, CancellationToken ct = default);

    /// <summary>Removes the forced variant of one subject. When the subject has none, nothing changes and the version stays.</summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="subjectId">The subject ID.</param>
    /// <param name="expectedVersion">The version that the caller read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The experiment.</returns>
    /// <exception cref="ExperimentNotFoundException">The experiment does not exist.</exception>
    /// <exception cref="InvalidExperimentStateException">The experiment is stopped.</exception>
    /// <exception cref="ExperimentConcurrencyException">The version is not the expected version.</exception>
    Task<Experiment> RemoveForcedVariantAsync(string key, string subjectId, int? expectedVersion = null, CancellationToken ct = default);

    /// <summary>
    /// Erases one subject: removes its forced variant from every experiment, in every status
    /// (the right to erasure). The assignment itself is a hash of the subject ID and stores
    /// nothing, so nothing else of the subject is in the store. Each changed experiment gets the
    /// next version, and the snapshot of this process refreshes before the call returns. The
    /// audit entries of AdminKit, exposure events, logs and analytics are not changed; the host
    /// owns them (see the privacy guide).
    /// </summary>
    /// <remarks>
    /// The built-in stores change all experiments in one transaction or under one lock. The call
    /// takes no expected version: an erasure must not fail because an operator saved the
    /// experiment a moment before. The call is idempotent: a second call finds nothing and returns
    /// an empty list. A stopped experiment is changed too, which the other forced-variant methods do not allow.
    /// The <see cref="IAssignmentsChangedNotifier"/> gets one
    /// <see cref="AssignmentsChangeKind.ForcedVariantChanged"/> event for each changed experiment.
    /// </remarks>
    /// <param name="subjectId">The subject ID. It is compared byte for byte, as in the assignment hash.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The keys of the changed experiments in the order of creation. The list is empty when no experiment had a forced variant for the subject.</returns>
    /// <exception cref="ArgumentException"><paramref name="subjectId"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="subjectId"/> is <see langword="null"/>.</exception>
    /// <exception cref="SubjectRemovalIncompleteException">A store that is not atomic failed after it changed some experiments. The manager has already done the log, the snapshot refresh and the hook for the experiments in <see cref="SubjectRemovalIncompleteException.ChangedKeys"/>. Call again to finish.</exception>
    Task<IReadOnlyList<string>> RemoveSubjectAsync(string subjectId, CancellationToken ct = default);

    /// <summary>Gives the experiment a new salt and increments <see cref="Experiment.Epoch"/> (spec R-14). All subjects get new buckets.</summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="expectedVersion">The version that the caller read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The changed experiment.</returns>
    /// <exception cref="ExperimentNotFoundException">The experiment does not exist.</exception>
    /// <exception cref="InvalidExperimentStateException">The experiment is not a draft or paused.</exception>
    /// <exception cref="ExperimentConcurrencyException">The version is not the expected version.</exception>
    Task<Experiment> ReshuffleAsync(string key, int? expectedVersion = null, CancellationToken ct = default);

    /// <summary>
    /// Increments the version of an experiment and changes nothing else (spec R-52a), so the change
    /// token changes. It refreshes the snapshot of this process and calls the changed hook with
    /// <see cref="AssignmentsChangeKind.AppliedNow"/>, so a host broadcast can bring all processes
    /// up to date at once. Without a registered <see cref="IAssignmentsChangedNotifier"/> it does
    /// no more than any other write.
    /// </summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="expectedVersion">The version that the caller read.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The experiment with the new version and <see cref="Experiment.UpdatedAt"/>.</returns>
    /// <exception cref="ExperimentNotFoundException">The experiment does not exist.</exception>
    /// <exception cref="InvalidExperimentStateException">The experiment is stopped.</exception>
    /// <exception cref="ExperimentConcurrencyException">The version is not the expected version.</exception>
    Task<Experiment> ApplyNowAsync(string key, int? expectedVersion = null, CancellationToken ct = default);

    /// <summary>
    /// Gives the assignment that the subject would get, with its buckets (spec R-46). It reads the
    /// store, not the cache, so an operator sees a change at once. It sends no exposure.
    /// </summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="subject">The subject.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The preview.</returns>
    /// <exception cref="ExperimentNotFoundException">The experiment does not exist.</exception>
    /// <exception cref="ArgumentException">The subject ID is empty or too long.</exception>
    Task<ExperimentPreview> PreviewAsync(string key, ExperimentSubject subject, CancellationToken ct = default);

    /// <summary>
    /// Gives, for every experiment that is not stopped, the assignment that the subject would get
    /// with its buckets, ordered by experiment key (spec R-46b). The result includes the reasons
    /// <see cref="AssignmentReason.NotTargeted"/>, <see cref="AssignmentReason.NotInTraffic"/> and
    /// <see cref="AssignmentReason.NotRunning"/>, so it is for operators only. It reads the store,
    /// not the cache, and sends no exposure.
    /// </summary>
    /// <param name="subject">The subject.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The previews, ordered by experiment key.</returns>
    /// <exception cref="ArgumentNullException">The subject is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The subject ID is empty or too long.</exception>
    Task<IReadOnlyList<ExperimentPreview>> PreviewAllAsync(ExperimentSubject subject, CancellationToken ct = default);

    /// <summary>
    /// Estimates how many subjects change variant when <paramref name="current"/> changes to
    /// <paramref name="proposed"/> (spec R-46a). It changes nothing and reads no store.
    /// </summary>
    /// <param name="current">The experiment as the caller read it.</param>
    /// <param name="proposed">The new definition.</param>
    /// <returns>The estimate.</returns>
    /// <exception cref="ExperimentValidationException">The definition is not valid for this experiment.</exception>
    ReassignmentEstimate EstimateReassignment(Experiment current, ExperimentDefinition proposed);
}
