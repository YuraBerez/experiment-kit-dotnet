namespace ExperimentKit.EntityFrameworkCore;

/// <summary>The row of the table <c>experimentkit_experiments</c>.</summary>
internal sealed class ExperimentRow
{
    public int Id { get; set; }

    public string Key { get; set; } = "";

    public string Name { get; set; } = "";

    public string? Description { get; set; }

    public int Status { get; set; }

    public string Salt { get; set; } = "";

    public int Epoch { get; set; }

    public int TrafficBasisPoints { get; set; }

    public string Targeting { get; set; } = "[]";

    public string ForcedVariants { get; set; } = "{}";

    public int Version { get; set; }

    /// <summary>A new value for each write. The store reads it back to know that its own write is saved.</summary>
    public Guid WriteId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? StoppedAt { get; set; }

    public List<VariantRow> Variants { get; set; } = [];
}
