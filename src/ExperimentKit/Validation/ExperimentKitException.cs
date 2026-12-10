namespace ExperimentKit;

/// <summary>The base class of the exceptions of the management operations (spec R-44).</summary>
public abstract class ExperimentKitException : Exception
{
    /// <summary>Initializes a new instance with a message.</summary>
    /// <param name="message">The message.</param>
    protected ExperimentKitException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance with a message and the inner exception.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The exception that caused this exception.</param>
    protected ExperimentKitException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
