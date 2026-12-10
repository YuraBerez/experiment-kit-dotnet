namespace ExperimentKit;

/// <summary>The experiment does not exist.</summary>
public sealed class ExperimentNotFoundException : ExperimentKitException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="key">The experiment key.</param>
    public ExperimentNotFoundException(string key)
        : base($"The experiment '{key}' does not exist.")
    {
        Key = key;
    }

    /// <summary>Gets the experiment key.</summary>
    public string Key { get; }
}
