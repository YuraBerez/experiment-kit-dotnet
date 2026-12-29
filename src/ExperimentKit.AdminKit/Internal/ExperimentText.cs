using System.Globalization;
using AdminKit;
using Microsoft.Extensions.Localization;

namespace ExperimentKit.AdminKit.Internal;

/// <summary>Text helpers of the pages: shares, errors and the status label.</summary>
internal static class ExperimentText
{
    /// <summary>
    /// The style of a native select on the pages that still use one. The module ships no stylesheet (the shell
    /// loads only the AdminKit one), so the border and the colours come from the MudBlazor theme variables.
    /// </summary>
    public const string SelectStyle = "border: 1px solid var(--mud-palette-lines-inputs); border-radius: 4px; padding: 8px 12px; min-height: 40px; max-width: 100%; background: var(--mud-palette-surface); color: var(--mud-palette-text-primary); font: inherit";

    /// <summary>A share from 0 to 1 as a percent with at most two decimals, for example <c>20.01 %</c>.</summary>
    public static string Share(decimal share) =>
        (share * 100m).ToString("0.##", CultureInfo.InvariantCulture) + " %";

    /// <summary>Basis points as a percent, for example <c>2000</c> gives <c>20 %</c>.</summary>
    public static string BasisPoints(int basisPoints) =>
        Share(basisPoints / 10000m);

    /// <summary>The text that the admin sees for a failed write. No secret and no stack trace.</summary>
    public static string ForException(Exception exception, IStringLocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(localizer);
        return exception switch
        {
            ExperimentAdminInputException input => localizer[input.MessageKey],
            ExperimentConcurrencyException => localizer["ExperimentsConflict"],
            ExperimentNotFoundException => localizer["ExperimentsNotFound"],
            ExperimentValidationException validation => string.Join(" ", validation.Errors.Select(e => e.Field + ": " + e.Message)),
            InvalidExperimentStateException state => state.Message,
            DuplicateExperimentKeyException => localizer["ExperimentsDuplicateKey"],
            AdminForbiddenException => localizer["ExperimentsForbidden"],
            ArgumentException => localizer["ExperimentsInvalidSubject"],
            _ => localizer["ExperimentsFailed"],
        };
    }

    /// <summary>True when the exception means that the experiment changed since the page read it.</summary>
    public static bool IsConflict(Exception exception) => exception is ExperimentConcurrencyException or ExperimentNotFoundException;

    /// <summary>The operator name as the localized text, for example <c>In</c> as "is one of".</summary>
    public static string Operator(TargetingOperator op, IStringLocalizer localizer) =>
        localizer["ExperimentsOperator" + op];

    /// <summary>The status name as the localized label.</summary>
    public static string Status(ExperimentStatus status, IStringLocalizer localizer) =>
        localizer["ExperimentsStatus" + status];

    /// <summary>The reason name as the localized label.</summary>
    public static string Reason(AssignmentReason reason, IStringLocalizer localizer) =>
        localizer["ExperimentsReason" + reason];
}
