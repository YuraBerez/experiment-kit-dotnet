using Microsoft.Extensions.Options;

namespace ExperimentKit;

/// <summary>Checks <see cref="ExperimentKitOptions"/> (spec R-50).</summary>
internal sealed class ExperimentKitOptionsValidator : IValidateOptions<ExperimentKitOptions>
{
    public ValidateOptionsResult Validate(string? name, ExperimentKitOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.ChangeCheckInterval < ExperimentKitOptions.MinChangeCheckInterval
            ? ValidateOptionsResult.Fail(
                $"{nameof(ExperimentKitOptions.ChangeCheckInterval)} must be at least {ExperimentKitOptions.MinChangeCheckInterval.TotalSeconds} second.")
            : ValidateOptionsResult.Success;
    }
}
