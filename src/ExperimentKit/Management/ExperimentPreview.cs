namespace ExperimentKit;

/// <summary>The result of <see cref="IExperimentManager.PreviewAsync"/>: the assignment and the buckets behind it.</summary>
/// <param name="Assignment">The assignment that the subject would get. No exposure is sent for it.</param>
/// <param name="AllocationBucket">The allocation bucket of the subject, from 0 to 9999 (compare it with the traffic).</param>
/// <param name="VariantBucket">The variant bucket of the subject, from 0 to 9999 (compare it with the weight ranges).</param>
public sealed record ExperimentPreview(ExperimentAssignment Assignment, int AllocationBucket, int VariantBucket);
