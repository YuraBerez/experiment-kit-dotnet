namespace ExperimentKit.EntityFrameworkCore.Internal;

/// <summary>Maps between <see cref="Experiment"/> and the rows.</summary>
internal static class ExperimentMapper
{
    public static Experiment ToExperiment(ExperimentRow row) => new()
    {
        Key = row.Key,
        Name = row.Name,
        Description = row.Description,
        Status = (ExperimentStatus)row.Status,
        Salt = row.Salt,
        Epoch = row.Epoch,
        TrafficBasisPoints = row.TrafficBasisPoints,
        Variants = [.. row.Variants.OrderBy(v => v.Position).Select(v => new Variant(v.Key, v.WeightBasisPoints, v.Payload))],
        Targeting = ExperimentJson.ReadTargeting(row.Targeting),
        ForcedVariants = ExperimentJson.ReadForcedVariants(row.ForcedVariants),
        Version = row.Version,
        CreatedAt = row.CreatedAt,
        UpdatedAt = row.UpdatedAt,
        StartedAt = row.StartedAt,
        StoppedAt = row.StoppedAt,
    };

    /// <summary>Copies every field except the key, the id and the variants to the row.</summary>
    public static void CopyTo(Experiment experiment, ExperimentRow row)
    {
        row.Key = experiment.Key;
        row.Name = experiment.Name;
        row.Description = experiment.Description;
        row.Status = (int)experiment.Status;
        row.Salt = experiment.Salt;
        row.Epoch = experiment.Epoch;
        row.TrafficBasisPoints = experiment.TrafficBasisPoints;
        row.Targeting = ExperimentJson.WriteTargeting(experiment.Targeting);
        row.ForcedVariants = ExperimentJson.WriteForcedVariants(experiment.ForcedVariants);
        row.Version = experiment.Version;
        // Times are stored in UTC: PostgreSQL (timestamptz) accepts only the zero offset.
        row.CreatedAt = experiment.CreatedAt.ToUniversalTime();
        row.UpdatedAt = experiment.UpdatedAt.ToUniversalTime();
        row.StartedAt = experiment.StartedAt?.ToUniversalTime();
        row.StoppedAt = experiment.StoppedAt?.ToUniversalTime();
    }

    public static List<VariantRow> ToVariantRows(Experiment experiment, int experimentId) =>
        [.. experiment.Variants.Select((v, i) => new VariantRow
        {
            ExperimentId = experimentId,
            Position = i,
            Key = v.Key,
            WeightBasisPoints = v.WeightBasisPoints,
            Payload = v.Payload,
        })];
}
