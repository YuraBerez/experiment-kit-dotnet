namespace ExperimentKit;

/// <summary>The kind of a management write (spec R-52d). More values can be added in a minor release.</summary>
public enum AssignmentsChangeKind
{
    /// <summary>An experiment was created.</summary>
    Created = 0,

    /// <summary>The definition of an experiment changed.</summary>
    Updated = 1,

    /// <summary>The status changed: start, pause, resume or stop.</summary>
    StatusChanged = 2,

    /// <summary>A forced variant was set or removed. <see cref="AssignmentsChangedEvent.SubjectId"/> tells the subject.</summary>
    ForcedVariantChanged = 3,

    /// <summary>The experiment got a new salt and a new epoch.</summary>
    Reshuffled = 4,

    /// <summary>A draft was deleted.</summary>
    Deleted = 5,

    /// <summary>An operator used Apply now: only the version changed (spec R-52a).</summary>
    AppliedNow = 6,
}

/// <summary>One successful management write (spec R-52d).</summary>
/// <param name="ExperimentKey">The experiment key.</param>
/// <param name="Version">The version after the write. For <see cref="AssignmentsChangeKind.Deleted"/>, the version of the deleted draft.</param>
/// <param name="Kind">The kind of the write.</param>
/// <param name="SubjectId">The subject ID for <see cref="AssignmentsChangeKind.ForcedVariantChanged"/>, else <see langword="null"/>.</param>
public sealed record AssignmentsChangedEvent(string ExperimentKey, int Version, AssignmentsChangeKind Kind, string? SubjectId);
