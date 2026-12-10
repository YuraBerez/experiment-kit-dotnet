namespace ExperimentKit;

/// <summary>The experiment changed after the caller read it. The write changed nothing.</summary>
public sealed class ExperimentConcurrencyException : ExperimentKitException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="expectedVersion">The version that the caller expected.</param>
    public ExperimentConcurrencyException(string key, int expectedVersion)
        : base($"The experiment '{key}' is not at version {expectedVersion} any more.")
    {
        Key = key;
        ExpectedVersion = expectedVersion;
    }

    /// <summary>Gets the experiment key.</summary>
    public string Key { get; }

    /// <summary>Gets the version that the caller expected.</summary>
    public int ExpectedVersion { get; }
}
