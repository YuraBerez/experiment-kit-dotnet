using ExperimentKit.Testing;

namespace ExperimentKit.Tests.Assignment;

/// <summary>
/// ADR-0010 and ADR-0003: the assignment contract. The committed file <c>Golden/assignments.tsv</c> is the
/// expected result of every experiment for every subject. The tests re-compute each row with the
/// current code and pin the SHA-256 of the file.
/// </summary>
public class GoldenAssignmentTests
{
    /// <summary>
    /// The SHA-256 of <c>tests/ExperimentKit.Testing/Golden/assignments.tsv</c>. A change of this value
    /// moves subjects between variants or analytics keys. It needs a new major version (ADR-0003, ADR-0010).
    /// </summary>
    private const string FileSha256 = "096f0e3c6f20bdba130c1fdfd655476cca4aac0af43a6d566f7b0489479431a6";

    private const string UpdateVariable = "EXPERIMENTKIT_UPDATE_GOLDEN";

    [Fact]
    public void The_golden_file_is_the_pinned_file()
    {
        Assert.Equal(FileSha256, GoldenAssignments.Sha256(GoldenAssignments.ReadFile()));
    }

    [Fact]
    public void Every_row_of_the_golden_file_is_the_result_of_the_current_code()
    {
        var lines = Lines();

        Assert.Equal(GoldenAssignments.Header, lines[0]);
        var expected = GoldenAssignments.Experiments
            .SelectMany(e => GoldenAssignments.Subjects.Select(s => GoldenAssignments.Row(e, s)))
            .ToList();
        Assert.Equal(expected.Count, lines.Count - 1);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.True(
                expected[i] == lines[i + 1],
                $"Row {i + 1} differs. Golden: {lines[i + 1]} Computed: {expected[i]}. A change of the assignment moves subjects between variants and needs a new major version (ADR-0010).");
        }
    }

    [Fact]
    public void The_fixture_covers_the_edge_cases_the_contract_needs()
    {
        var rows = Lines().Skip(1).Select(l => l.Split('\t')).ToList();

        Assert.Equal(4, GoldenAssignments.Experiments.Count);
        Assert.InRange(GoldenAssignments.Subjects.Count, 500, 510);
        Assert.Equal(GoldenAssignments.Subjects.Count, GoldenAssignments.Subjects.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains(GoldenAssignments.Subjects, s => s.Any(char.IsSurrogate));
        Assert.Contains(GoldenAssignments.Subjects, s => s.Any(c => c > 0x7f && !char.IsSurrogate(c)));
        Assert.Contains("user-42", GoldenAssignments.Subjects);
        Assert.Contains("User-42", GoldenAssignments.Subjects);
        Assert.Contains(GoldenAssignments.Experiments, e => e.Epoch > 1);
        Assert.Contains(GoldenAssignments.Experiments, e => e.TrafficBasisPoints is > 0 and < 10000);
        Assert.Contains(GoldenAssignments.Experiments, e => e.Variants.Any(v => v.WeightBasisPoints == 0));
        Assert.Contains(GoldenAssignments.Experiments, e => e.Variants.Any(v => v.WeightBasisPoints == 1));
        Assert.Contains(GoldenAssignments.Experiments, e => e.Variants.Any(v => v.WeightBasisPoints == 9999));
        Assert.Contains(rows, r => r[4] == nameof(AssignmentReason.Assigned));
        Assert.Contains(rows, r => r[4] == nameof(AssignmentReason.NotInTraffic));
        Assert.DoesNotContain(rows, r => r[5] == "zero");
        Assert.All(rows.Where(r => r[4] == nameof(AssignmentReason.Assigned)), r =>
            Assert.Equal($"{r[0]}:{GoldenAssignments.Experiments.Single(e => e.Key == r[0]).Epoch}:{r[5]}:{r[1]}", r[6]));
    }

    [Fact]
    public void Update_the_golden_file_on_request()
    {
        if (Environment.GetEnvironmentVariable(UpdateVariable) != "1")
        {
            return;
        }

        var path = Path.Combine(SourceRoot.Find(), "tests", "ExperimentKit.Testing", "Golden", "assignments.tsv");
        File.WriteAllText(path, GoldenAssignments.Compute(), new System.Text.UTF8Encoding(false));
        Assert.Fail($"Written {path}. SHA-256: {GoldenAssignments.Sha256(File.ReadAllBytes(path))}. Set FileSha256 to it. This is a breaking change (ADR-0010).");
    }

    private static List<string> Lines()
    {
        var text = System.Text.Encoding.UTF8.GetString(GoldenAssignments.ReadFile());
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain('\r', text);
        return [.. text[..^1].Split('\n')];
    }
}
