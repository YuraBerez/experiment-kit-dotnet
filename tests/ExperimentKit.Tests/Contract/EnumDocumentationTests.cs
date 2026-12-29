using System.Text.RegularExpressions;

namespace ExperimentKit.Tests.Contract;

/// <summary>
/// ADR-0010: a new member of a public enum is breaking for a host that switches on it, unless the XML
/// documentation says that more values can be added. Each public enum carries the sentence.
/// </summary>
public static partial class EnumDocumentationTests
{
    private const string Sentence = "More values can be added in a minor release";

    public static TheoryData<string, string> PublicEnums()
    {
        var data = new TheoryData<string, string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(SourceRoot.Find(), "src"), "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                         && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                     .OrderBy(f => f, StringComparer.Ordinal))
        {
            foreach (var name in FindPublicEnums(File.ReadAllText(file)))
            {
                data.Add(Path.GetRelativePath(SourceRoot.Find(), file).Replace('\\', '/'), name);
            }
        }

        return data;
    }

    [Fact]
    public static void The_scan_finds_the_known_public_enums()
    {
        var found = PublicEnums().Select(row => (string)row[1]!).ToHashSet(StringComparer.Ordinal);

        Assert.Superset(
            new HashSet<string>(StringComparer.Ordinal)
            {
                "AssignmentReason", "ExperimentStatus", "TargetingOperator", "AssignmentsChangeKind", "TargetingAttributeKind",
            },
            found);
    }

    [Fact]
    public static void The_scan_reads_the_documentation_block_of_an_enum()
    {
        const string source = """
            /// <summary>Has the sentence.
            /// More values can be added in a minor release.</summary>
            [Flags]
            public enum Good { A }

            /// <summary>Has no sentence.</summary>
            public enum Bad { A }

            public enum Undocumented { A }
            """;

        Assert.Equal(["Good", "Bad", "Undocumented"], FindPublicEnums(source));
        Assert.Contains(Sentence, DocumentationOf(source, "Good"), StringComparison.Ordinal);
        Assert.DoesNotContain(Sentence, DocumentationOf(source, "Bad"), StringComparison.Ordinal);
        Assert.DoesNotContain(Sentence, DocumentationOf(source, "Undocumented"), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(PublicEnums))]
    public static void A_public_enum_says_that_more_values_can_be_added(string file, string name)
    {
        var text = File.ReadAllText(Path.Combine(SourceRoot.Find(), file));

        Assert.True(
            DocumentationOf(text, name).Contains(Sentence, StringComparison.Ordinal),
            $"The XML documentation of the enum {name} in {file} must say \"{Sentence}\" (ADR-0010). A host can switch on the enum, so a new value is breaking without it.");
    }

    internal static IEnumerable<string> FindPublicEnums(string source) =>
        PublicEnumRegex().Matches(source).Select(m => m.Groups["name"].Value);

    /// <summary>Gets the text of the <c>///</c> block above the enum, with the comment markers removed and the lines joined.</summary>
    internal static string DocumentationOf(string source, string name)
    {
        var lines = source.Split('\n');
        var index = Array.FindIndex(lines, l => Regex.IsMatch(l, $@"^\s*public\s+enum\s+{Regex.Escape(name)}\b"));
        var doc = new List<string>();
        for (var i = index - 1; i >= 0; i--)
        {
            var line = lines[i].Trim();
            if (line.StartsWith("///", StringComparison.Ordinal))
            {
                doc.Insert(0, line[3..].Trim());
            }
            else if (!line.StartsWith('[') || doc.Count > 0)
            {
                break;
            }
        }

        return string.Join(' ', doc);
    }

    [GeneratedRegex(@"^\s*public\s+enum\s+(?<name>\w+)", RegexOptions.Multiline)]
    private static partial Regex PublicEnumRegex();
}
