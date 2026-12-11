namespace ExperimentKit.AdminKit.Internal;

/// <summary>The editable state of the create and edit pages, and its conversion to a definition.</summary>
internal sealed class ExperimentForm
{
    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public int TrafficBasisPoints { get; set; } = 10000;

    public List<VariantRow> Variants { get; } = [];

    public List<RuleRow> Rules { get; } = [];

    /// <summary>A new experiment with two variants of 50 % each.</summary>
    public static ExperimentForm CreateNew()
    {
        var form = new ExperimentForm();
        form.Variants.Add(new VariantRow { Key = "control", WeightBasisPoints = 5000 });
        form.Variants.Add(new VariantRow { Key = "treatment", WeightBasisPoints = 5000 });
        return form;
    }

    public static ExperimentForm From(Experiment experiment)
    {
        ArgumentNullException.ThrowIfNull(experiment);
        var form = new ExperimentForm
        {
            Key = experiment.Key,
            Name = experiment.Name,
            Description = experiment.Description,
            TrafficBasisPoints = experiment.TrafficBasisPoints,
        };
        form.Variants.AddRange(experiment.Variants.Select(v => new VariantRow { Key = v.Key, WeightBasisPoints = v.WeightBasisPoints, Payload = v.Payload }));
        form.Rules.AddRange(experiment.Targeting.Select(rule =>
        {
            var row = new RuleRow();
            row.Conditions.AddRange(rule.Conditions.Select(c => new ConditionRow
            {
                Attribute = c.Attribute,
                Operator = c.Operator,
                ValuesText = string.Join(", ", c.Values),
            }));
            return row;
        }));
        return form;
    }

    /// <summary>Builds the definition. The forced variants are not edited here, so the caller passes the current ones.</summary>
    public ExperimentDefinition ToDefinition(IReadOnlyDictionary<string, string>? forcedVariants = null) => new()
    {
        Key = Key.Trim(),
        Name = Name.Trim(),
        Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
        TrafficBasisPoints = TrafficBasisPoints,
        Variants = [.. Variants.Select(v => new Variant(v.Key.Trim(), v.WeightBasisPoints, string.IsNullOrEmpty(v.Payload) ? null : v.Payload))],
        Targeting = [.. Rules.Select(rule => new TargetingRule([.. rule.Conditions.Select(c => new TargetingCondition(c.Attribute.Trim(), c.Operator, c.Values()))]))],
        ForcedVariants = forcedVariants ?? new Dictionary<string, string>(),
    };

    public sealed class VariantRow
    {
        public string Key { get; set; } = string.Empty;

        public int WeightBasisPoints { get; set; }

        public string? Payload { get; set; }
    }

    public sealed class RuleRow
    {
        public List<ConditionRow> Conditions { get; } = [];
    }

    public sealed class ConditionRow
    {
        public string Attribute { get; set; } = string.Empty;

        public TargetingOperator Operator { get; set; }

        /// <summary>The values as one text, separated by commas.</summary>
        public string ValuesText { get; set; } = string.Empty;

        /// <summary>True when the editor shows the free text of the attribute name ("Custom...", spec R-61f).</summary>
        public bool Custom { get; set; }

        public IReadOnlyList<string> Values() =>
            [.. ValuesText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    }
}
