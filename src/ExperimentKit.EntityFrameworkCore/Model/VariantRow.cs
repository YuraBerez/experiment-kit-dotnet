namespace ExperimentKit.EntityFrameworkCore;

/// <summary>The row of the table <c>experimentkit_variants</c>.</summary>
internal sealed class VariantRow
{
    public int ExperimentId { get; set; }

    public int Position { get; set; }

    public string Key { get; set; } = "";

    public int WeightBasisPoints { get; set; }

    public string? Payload { get; set; }
}
