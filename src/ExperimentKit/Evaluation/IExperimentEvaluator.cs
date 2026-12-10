namespace ExperimentKit;

/// <summary>
/// Gives subjects their variants (spec R-32 to R-40). It reads only the in-memory snapshot of the
/// experiments, and it never throws for a problem with the data or the store (spec R-35).
/// </summary>
public interface IExperimentEvaluator
{
    /// <summary>
    /// Evaluates one experiment for a subject. When the subject is in the experiment, it sends an
    /// exposure to the sink, unless <see cref="EvaluationOptions.TrackExposure"/> is
    /// <see langword="false"/>.
    /// </summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="subject">The subject.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The cancellation token. It stops only the wait for the first load.</param>
    /// <returns>
    /// The assignment. When the experiments cannot be loaded and no snapshot exists, the reason is
    /// <see cref="AssignmentReason.Unavailable"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">The key or the subject is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The key is empty, or the subject ID is empty or longer than 256 characters.</exception>
    Task<ExperimentAssignment> EvaluateAsync(
        string key, ExperimentSubject subject, EvaluationOptions? options = null, CancellationToken ct = default);

    /// <summary>
    /// Gives the assignments of all experiments in which the subject has a variant
    /// (<see cref="AssignmentReason.Assigned"/> or <see cref="AssignmentReason.Forced"/>), ordered by
    /// experiment key (spec R-34). It sends no exposure.
    /// </summary>
    /// <param name="subject">The subject.</param>
    /// <param name="ct">The cancellation token. It stops only the wait for the first load.</param>
    /// <returns>The assignments. The list is empty when the experiments cannot be loaded.</returns>
    /// <exception cref="ArgumentNullException">The subject is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The subject ID is empty or longer than 256 characters.</exception>
    Task<IReadOnlyList<ExperimentAssignment>> EvaluateAllAsync(ExperimentSubject subject, CancellationToken ct = default);

    /// <summary>
    /// Sends the exposure of an assignment to the sink, when the subject sees the variant. An
    /// assignment without a variant sends nothing.
    /// </summary>
    /// <param name="assignment">An assignment that the evaluator gave for <paramref name="subject"/>.</param>
    /// <param name="subject">The subject.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the sink accepted the exposure.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The deduplication key of the assignment is not for this experiment, variant and subject.</exception>
    Task TrackExposureAsync(ExperimentAssignment assignment, ExperimentSubject subject, CancellationToken ct = default);
}
