namespace ExperimentKit;

/// <summary>One validation error of an experiment definition.</summary>
/// <param name="Field">
/// The path of the field, for example <c>Key</c>, <c>Variants[1].Key</c> or
/// <c>Targeting[0].Conditions[2].Values</c>.
/// </param>
/// <param name="Message">The error text.</param>
public sealed record ExperimentValidationError(string Field, string Message);
