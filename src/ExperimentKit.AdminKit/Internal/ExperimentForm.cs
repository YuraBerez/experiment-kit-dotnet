namespace ExperimentKit.AdminKit.Internal;

/// <summary>The editable state of the create and edit pages, and its conversion to a definition.</summary>
internal sealed class ExperimentForm
{
    public string Key { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public int TrafficBasisPoints { get; set; } = 10000;

    /// <summary>The traffic in percent (<c>20.5</c> is 2050 basis points). The editor uses it; the stored value stays in basis points.</summary>
    public decimal TrafficPercent
    {
        get => TrafficBasisPoints / 100m;
        set => TrafficBasisPoints = ToBasisPoints(value);
    }

    /// <summary>The sum of the variant weights in basis points. A valid experiment has 10000.</summary>
    public int WeightTotalBasisPoints => Variants.Sum(v => v.WeightBasisPoints);

    /// <summary>The percent value as basis points, rounded to a whole basis point.</summary>
    public static int ToBasisPoints(decimal percent) =>
        (int)Math.Round(Math.Clamp(percent, 0m, 100m) * 100m, MidpointRounding.AwayFromZero);

    /// <summary>Shares 100 % between the variants as evenly as basis points allow. The first variants get the extra basis points.</summary>
    public void SplitEvenly()
    {
        if (Variants.Count == 0)
        {
            return;
        }

        var share = 10000 / Variants.Count;
        var extra = 10000 % Variants.Count;
        for (var i = 0; i < Variants.Count; i++)
        {
            Variants[i].WeightBasisPoints = share + (i < extra ? 1 : 0);
        }
    }

    /// <summary>A text that changes when any edited value changes. The page compares it with the loaded one to find unsaved changes.</summary>
    public string Snapshot() => string.Join(
        '\u001f',
        Key,
        Name,
        Description,
        TrafficBasisPoints,
        string.Join('\u001e', Variants.Select(v => $"{v.Key}\u001d{v.WeightBasisPoints}\u001d{v.Payload}")),
        string.Join('\u001e', Rules.Select(r => string.Join('\u001d', r.Conditions.Select(c => $"{c.Attribute}\u001c{c.Operator}\u001c{c.ValuesText}")))));

    /// <summary>
    /// The resource key of the first reason why the form cannot save yet, or <see langword="null"/>. It only checks what
    /// the admin can fix on the page; the service still validates every field.
    /// </summary>
    public string? BlockingReasonKey(bool creating)
    {
        if (creating && string.IsNullOrWhiteSpace(Key))
        {
            return "ExperimentsNeedKey";
        }

        if (string.IsNullOrWhiteSpace(Name))
        {
            return "ExperimentsNeedName";
        }

        if (Variants.Count == 0)
        {
            return "ExperimentsNeedVariants";
        }

        var keys = Variants.Select(v => v.Key.Trim()).ToList();
        if (keys.Any(string.IsNullOrEmpty) || keys.Distinct(StringComparer.Ordinal).Count() != keys.Count)
        {
            return "ExperimentsNeedVariantKeys";
        }

        return WeightTotalBasisPoints == 10000 ? null : "ExperimentsWeightsMismatch";
    }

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

        /// <summary>The weight in percent (<c>33.33</c> is 3333 basis points).</summary>
        public decimal WeightPercent
        {
            get => WeightBasisPoints / 100m;
            set => WeightBasisPoints = ToBasisPoints(value);
        }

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
