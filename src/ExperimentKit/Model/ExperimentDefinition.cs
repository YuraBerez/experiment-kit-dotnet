namespace ExperimentKit;

/// <summary>The input of the create and update operations. It has no state fields.</summary>
public sealed record ExperimentDefinition
{
    /// <summary>The experiment key. It matches <c>^[a-z0-9][a-z0-9._-]{0,63}$</c> and does not change after the create operation.</summary>
    public required string Key { get; init; }

    /// <summary>The name, 1 to 200 characters.</summary>
    public required string Name { get; init; }

    /// <summary>An optional description, 2000 characters or fewer.</summary>
    public string? Description { get; init; }

    /// <summary>The part of the targeted subjects that enter the experiment, from 0 to 10000 basis points.</summary>
    public int TrafficBasisPoints { get; init; }

    /// <summary>The variants, 2 to 20, in definition order. The weights add up to 10000.</summary>
    public required IReadOnlyList<Variant> Variants { get; init; }

    /// <summary>The targeting rules (OR), 50 or fewer. An empty list matches all subjects.</summary>
    public IReadOnlyList<TargetingRule> Targeting { get; init; } = [];

    /// <summary>Subject ID to variant key, 1000 or fewer.</summary>
    public IReadOnlyDictionary<string, string> ForcedVariants { get; init; } = EmptyDictionary.Instance;

    /// <summary>
    /// The salt (<c>^[A-Za-z0-9]{8,32}$</c>). When it is <see langword="null"/>, the create
    /// operation makes a random salt. The update operation does not change the salt.
    /// </summary>
    public string? Salt { get; init; }

    /// <summary>
    /// Builds an editable definition from a stored experiment. It copies every field, the forced
    /// variants too. Change it with <c>with</c>, then pass it to <c>UpdateAsync</c>. The update
    /// replaces the forced variants with the ones in the definition, so a definition that you
    /// build by hand without <see cref="ForcedVariants"/> removes them.
    /// </summary>
    /// <param name="experiment">The stored experiment.</param>
    public static ExperimentDefinition From(Experiment experiment)
    {
        ArgumentNullException.ThrowIfNull(experiment);
        return new ExperimentDefinition
        {
            Key = experiment.Key,
            Name = experiment.Name,
            Description = experiment.Description,
            TrafficBasisPoints = experiment.TrafficBasisPoints,
            Variants = experiment.Variants,
            Targeting = experiment.Targeting,
            ForcedVariants = experiment.ForcedVariants,
            Salt = experiment.Salt,
        };
    }
}
