namespace ExperimentKit;

/// <summary>An experiment with the same key exists. The key of a stopped experiment cannot be used again.</summary>
public sealed class DuplicateExperimentKeyException : ExperimentKitException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="key">The experiment key.</param>
    public DuplicateExperimentKeyException(string key)
        : base($"An experiment with the key '{key}' exists.")
    {
        Key = key;
    }

    /// <summary>Gets the experiment key.</summary>
    public string Key { get; }
}
