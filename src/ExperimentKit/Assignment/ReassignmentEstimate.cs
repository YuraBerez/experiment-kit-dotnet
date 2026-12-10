namespace ExperimentKit;

/// <summary>The effect of a change of a running or paused experiment on its subjects (spec R-46a).</summary>
/// <param name="MovedShare">
/// The part of the subjects that are in the experiment before and after the change and get another
/// variant, from 0 to 1.
/// </param>
/// <param name="LeavingShare">The part of the current participants that leave because the traffic decreases, from 0 to 1.</param>
/// <param name="EnteringShare">The part of the participants after the change that are new because the traffic increases, from 0 to 1.</param>
/// <param name="TargetingChanged">
/// <see langword="true"/> when the targeting rules are not equal. The effect depends on the
/// population, so the estimate gives no share for it.
/// </param>
public sealed record ReassignmentEstimate(decimal MovedShare, decimal LeavingShare, decimal EnteringShare, bool TargetingChanged)
{
    /// <summary>An estimate for a change that moves no subject.</summary>
    public static ReassignmentEstimate None { get; } = new(0m, 0m, 0m, false);
}
