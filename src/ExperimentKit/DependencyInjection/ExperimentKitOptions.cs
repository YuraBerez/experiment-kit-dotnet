namespace ExperimentKit;

/// <summary>The options of ExperimentKit. They are validated when the host starts.</summary>
public sealed class ExperimentKitOptions
{
    /// <summary>The shortest permitted value of <see cref="ChangeCheckInterval"/>.</summary>
    public static readonly TimeSpan MinChangeCheckInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Gets or sets how old a snapshot of the experiments can be before the next evaluation starts a
    /// check for changes (spec R-50). The default is 10 seconds. The minimum is 1 second.
    /// </summary>
    public TimeSpan ChangeCheckInterval { get; set; } = TimeSpan.FromSeconds(10);
}
