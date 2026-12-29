namespace ExperimentKit;

/// <summary>
/// <c>RemoveSubjectAsync</c> changed some experiments and then failed on another one (for example a
/// version conflict that did not stop after the retries of the default store member). The experiments
/// in <see cref="ChangedKeys"/> no longer have the subject. Call the operation again to finish.
/// </summary>
public sealed class SubjectRemovalIncompleteException : ExperimentKitException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="changedExperiments">The experiments that were changed before the failure, as they are now stored.</param>
    /// <param name="innerException">The failure.</param>
    public SubjectRemovalIncompleteException(IReadOnlyList<Experiment> changedExperiments, Exception innerException)
        : base(
            $"The subject was removed from {changedExperiments?.Count ?? 0} experiment(s) before the operation failed: {innerException?.Message}",
            innerException)
    {
        ArgumentNullException.ThrowIfNull(changedExperiments);
        ChangedExperiments = changedExperiments;
        ChangedKeys = [.. changedExperiments.Select(e => e.Key)];
    }

    /// <summary>Gets the experiments that were changed before the failure, as they are now stored.</summary>
    public IReadOnlyList<Experiment> ChangedExperiments { get; }

    /// <summary>Gets the keys of the experiments that were changed before the failure.</summary>
    public IReadOnlyList<string> ChangedKeys { get; }
}
