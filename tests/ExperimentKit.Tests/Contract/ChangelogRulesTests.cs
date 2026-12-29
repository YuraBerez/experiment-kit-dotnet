using System.Text;
using System.Text.RegularExpressions;

namespace ExperimentKit.Tests.Contract;

/// <summary>ADR-0010, section "CHANGELOG markers": the rules of the 1.x entries of <c>CHANGELOG.md</c>.</summary>
public static partial class ChangelogRulesTests
{
    private static readonly string[] Headings = ["Added", "Changed", "Deprecated", "Fixed", "Breaking"];

    [Fact]
    public static void The_changelog_follows_the_markers_of_adr_0010()
    {
        var text = File.ReadAllText(Path.Join(SourceRoot.Find(), "CHANGELOG.md"));

        var problems = Check(text);

        Assert.True(problems.Count == 0, "CHANGELOG.md breaks ADR-0010:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public static void A_1x_version_has_no_breaking_section_and_each_entry_ends_with_an_api_statement()
    {
        const string text = """
            ## [Unreleased]

            ## [1.1.0] - 2027-01-01

            ### Added

            - A new option. The public API does not change.
            - A new type `Foo` is added to the public API.
            - An entry without the statement.

            ### Breaking

            - A removal.

            ## [1.0.0] - 2026-12-31

            ### Breaking

            - Allowed here: the 0.x break list ends with 1.0.0.

            ### Fixed

            - A fix. The public API does not change.

            ## [0.9.0] - 2026-12-01

            ### Breaking

            - A 0.x break.

            ### Changed

            - No statement is needed in 0.x.
            """;

        var problems = Check(text);

        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, p => p.Contains("1.1.0", StringComparison.Ordinal) && p.Contains("Breaking", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("An entry without the statement", StringComparison.Ordinal));
    }

    [Fact]
    public static void An_unknown_heading_is_a_problem_and_unreleased_follows_the_latest_release()
    {
        const string text = """
            ## [Unreleased]

            ### Security

            - Something.

            ### Added

            - An entry. No statement.

            ## [1.0.0] - 2026-12-31

            ### Added

            - First. The public API does not change.
            """;

        var problems = Check(text);

        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, p => p.Contains("Security", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("An entry. No statement.", StringComparison.Ordinal));
    }

    /// <summary>Checks the text and gives one message for each problem.</summary>
    internal static List<string> Check(string text)
    {
        var problems = new List<string>();
        var sections = SplitVersions(text);
        var latestRelease = sections.Select(s => s.Major).FirstOrDefault(m => m is not null);
        foreach (var (version, major, body) in sections)
        {
            // The unreleased section follows the rules of the line that it extends.
            var rules1x = (major ?? latestRelease) == 1;
            string? heading = null;
            StringBuilder? entry = null;
            var entryHeading = string.Empty;
            foreach (var raw in body.Split('\n').Append(string.Empty))
            {
                var line = raw.TrimEnd();
                var isHeading = line.StartsWith("### ", StringComparison.Ordinal);
                if (isHeading || line.StartsWith("- ", StringComparison.Ordinal) || line.Length == 0)
                {
                    Close(version, rules1x, entryHeading, entry?.ToString(), problems);
                    entry = null;
                }

                if (isHeading)
                {
                    heading = line[4..].Trim();
                    if (!Headings.Contains(heading))
                    {
                        problems.Add($"{version}: the heading \"{heading}\" is not one of {string.Join(", ", Headings)}.");
                    }
                    else if (heading == "Breaking" && rules1x && version != "1.0.0")
                    {
                        problems.Add($"{version}: a 1.x release has no \"Breaking\" section.");
                    }
                }
                else if (line.StartsWith("- ", StringComparison.Ordinal))
                {
                    entry = new StringBuilder(line[2..]);
                    entryHeading = heading ?? string.Empty;
                }
                else if (entry is not null && line.Length > 0)
                {
                    entry.Append(' ').Append(line.Trim());
                }
            }
        }

        return problems;
    }

    private static void Close(string version, bool rules1x, string heading, string? entry, List<string> problems)
    {
        if (entry is null || !rules1x || !Headings.Contains(heading) || heading == "Breaking")
        {
            return;
        }

        if (!LastSentence(entry).Contains("API", StringComparison.Ordinal))
        {
            problems.Add($"{version}: the entry must end with a statement about the public API: \"{Truncate(entry)}\"");
        }
    }

    private static string LastSentence(string entry)
    {
        var trimmed = entry.TrimEnd().TrimEnd('.');
        var cut = trimmed.LastIndexOf(". ", StringComparison.Ordinal);
        return cut < 0 ? trimmed : trimmed[(cut + 2)..];
    }

    private static string Truncate(string entry) => entry.Length <= 70 ? entry : entry[..70] + "...";

    private static List<(string Version, int? Major, string Body)> SplitVersions(string text)
    {
        var result = new List<(string, int?, string)>();
        var matches = VersionHeading().Matches(text);
        for (var i = 0; i < matches.Count; i++)
        {
            var end = i + 1 < matches.Count ? matches[i + 1].Index : text.Length;
            var start = matches[i].Index + matches[i].Length;
            var version = matches[i].Groups["version"].Value;
            int? major = version == "Unreleased" ? null : int.Parse(version.Split('.')[0], System.Globalization.CultureInfo.InvariantCulture);
            result.Add((version, major, text[start..end]));
        }

        return result;
    }

    [GeneratedRegex(@"^## \[(?<version>Unreleased|\d+\.\d+\.\d+[^\]]*)\].*$", RegexOptions.Multiline)]
    private static partial Regex VersionHeading();
}
