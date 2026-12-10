namespace ExperimentKit.AdminKit.Internal;

/// <summary>The rule for the reason of a write: 1 to 1000 characters after trimming (spec R-63).</summary>
internal static class ReasonRule
{
    public const int MaxLength = 1000;

    /// <summary>Trims the reason and requires it.</summary>
    /// <exception cref="ExperimentAdminInputException">The reason is empty or too long.</exception>
    public static string Require(string? reason)
    {
        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new ExperimentAdminInputException("ReasonRequired");
        }

        return trimmed.Length > MaxLength ? throw new ExperimentAdminInputException("ReasonTooLong") : trimmed;
    }

    /// <summary>Trims the reason; an empty reason is <see langword="null"/>.</summary>
    /// <exception cref="ExperimentAdminInputException">The reason is too long.</exception>
    public static string? Optional(string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? null : Require(reason);
}
