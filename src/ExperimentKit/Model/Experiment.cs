namespace ExperimentKit;

/// <summary>An experiment: its definition and its state. Immutable.</summary>
public sealed record Experiment
{
    /// <summary>The experiment key, for example <c>checkout-button-color</c>.</summary>
    public required string Key { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>An optional description.</summary>
    public string? Description { get; init; }

    /// <summary>The lifecycle status.</summary>
    public ExperimentStatus Status { get; init; }

    /// <summary>The salt of the hash. A new salt gives all subjects a new bucket.</summary>
    public required string Salt { get; init; }

    /// <summary>Starts at 1 and increments at each reshuffle (new salt).</summary>
    public int Epoch { get; init; } = 1;

    /// <summary>The part of the targeted subjects that enter the experiment, from 0 to 10000 basis points.</summary>
    public int TrafficBasisPoints { get; init; }

    /// <summary>The variants in definition order.</summary>
    public required IReadOnlyList<Variant> Variants { get; init; }

    /// <summary>The targeting rules (OR). An empty list matches all subjects.</summary>
    public IReadOnlyList<TargetingRule> Targeting { get; init; } = [];

    /// <summary>Subject ID to variant key, for QA.</summary>
    public IReadOnlyDictionary<string, string> ForcedVariants { get; init; } = EmptyDictionary.Instance;

    /// <summary>Increments at each change. Used for optimistic concurrency.</summary>
    public int Version { get; init; } = 1;

    /// <summary>The time of the create operation (UTC).</summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>The time of the last change (UTC).</summary>
    public DateTimeOffset UpdatedAt { get; init; }

    /// <summary>The time of the first start (UTC), or <see langword="null"/> when the experiment never started.</summary>
    public DateTimeOffset? StartedAt { get; init; }

    /// <summary>The time of the stop (UTC), or <see langword="null"/>.</summary>
    public DateTimeOffset? StoppedAt { get; init; }
}
