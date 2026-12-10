namespace ExperimentKit;

/// <summary>An experiment definition breaks one or more rules. <see cref="Errors"/> has all of them.</summary>
public sealed class ExperimentValidationException : ExperimentKitException
{
    /// <summary>Initializes a new instance with the errors.</summary>
    /// <param name="errors">The errors. The list must not be empty.</param>
    /// <exception cref="ArgumentException">The list is empty.</exception>
    public ExperimentValidationException(IReadOnlyList<ExperimentValidationError> errors)
        : base(BuildMessage(errors))
    {
        Errors = errors;
    }

    /// <summary>Gets all validation errors.</summary>
    public IReadOnlyList<ExperimentValidationError> Errors { get; }

    private static string BuildMessage(IReadOnlyList<ExperimentValidationError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (errors.Count == 0)
        {
            throw new ArgumentException("The list of errors is empty.", nameof(errors));
        }

        return "The experiment definition is not valid: "
            + string.Join("; ", errors.Select(e => e.Field + ": " + e.Message));
    }
}
