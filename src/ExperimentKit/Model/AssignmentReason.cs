namespace ExperimentKit;

/// <summary>Tells why an evaluation gave its result. More values can be added in a minor release.</summary>
public enum AssignmentReason
{
    /// <summary>No experiment has the key, or the experiment is stopped.</summary>
    NotFound = 0,

    /// <summary>An operator set the variant for the subject ID.</summary>
    Forced = 1,

    /// <summary>The experiment is not running.</summary>
    NotRunning = 2,

    /// <summary>The subject does not match the targeting rules.</summary>
    NotTargeted = 3,

    /// <summary>The subject is not in the traffic of the experiment.</summary>
    NotInTraffic = 4,

    /// <summary>The subject got a variant from its bucket.</summary>
    Assigned = 5,

    /// <summary>The experiments could not be loaded. The host shows its default experience.</summary>
    Unavailable = 6,
}
