namespace ExperimentKit.EntityFrameworkCore;

/// <summary>
/// The only row of the table <c>experimentkit_changes</c>. Each write increments the counter, so
/// the change token also changes when a delete returns the table to an earlier state.
/// </summary>
internal sealed class ChangeRow
{
    public const int SingleRowId = 1;

    public int Id { get; set; }

    public long Counter { get; set; }
}
