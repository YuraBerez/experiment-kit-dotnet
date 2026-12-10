namespace ExperimentKit;

/// <summary>The lifecycle status of an experiment.</summary>
public enum ExperimentStatus
{
    /// <summary>The experiment is not started. Only forced variants apply.</summary>
    Draft = 0,

    /// <summary>The experiment gives variants to subjects.</summary>
    Running = 1,

    /// <summary>The experiment is paused. Only forced variants apply.</summary>
    Paused = 2,

    /// <summary>The experiment is stopped. This status is final.</summary>
    Stopped = 3,
}
