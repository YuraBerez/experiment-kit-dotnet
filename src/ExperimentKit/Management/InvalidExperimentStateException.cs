namespace ExperimentKit;

/// <summary>The operation is not permitted in the current status of the experiment (spec R-11, R-12, R-14).</summary>
public sealed class InvalidExperimentStateException : ExperimentKitException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="key">The experiment key.</param>
    /// <param name="status">The current status.</param>
    /// <param name="operation">The name of the operation, for example <c>start</c>.</param>
    public InvalidExperimentStateException(string key, ExperimentStatus status, string operation)
        : base($"The operation '{operation}' is not permitted for the experiment '{key}' in the status {status}.")
    {
        Key = key;
        Status = status;
        Operation = operation;
    }

    /// <summary>Gets the experiment key.</summary>
    public string Key { get; }

    /// <summary>Gets the current status.</summary>
    public ExperimentStatus Status { get; }

    /// <summary>Gets the name of the operation.</summary>
    public string Operation { get; }
}
