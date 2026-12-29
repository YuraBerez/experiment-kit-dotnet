using System.Globalization;
using AdminKit;
using AdminKit.Components;
using Microsoft.Extensions.Localization;

namespace ExperimentKit.AdminKit.Internal;

/// <summary>Text helpers of the pages: shares, errors and the status label.</summary>
internal static class ExperimentText
{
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

    /// <summary>The tone of the status chip: running is good, paused needs attention, the others are neutral.</summary>
    public static AdminStatusTone StatusTone(ExperimentStatus status) => status switch
    {
        ExperimentStatus.Running => AdminStatusTone.Success,
        ExperimentStatus.Paused => AdminStatusTone.Warning,
        _ => AdminStatusTone.Neutral,
    };

    /// <summary>The tone of the chip of an assignment reason.</summary>
    public static AdminStatusTone ReasonTone(AssignmentReason reason) => reason switch
    {
        AssignmentReason.Assigned or AssignmentReason.Forced => AdminStatusTone.Success,
        AssignmentReason.NotFound or AssignmentReason.Unavailable => AdminStatusTone.Warning,
        _ => AdminStatusTone.Neutral,
    };
}
