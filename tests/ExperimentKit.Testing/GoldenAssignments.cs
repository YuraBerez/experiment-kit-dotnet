using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ExperimentKit.Testing;

/// <summary>
/// The frozen assignment fixture (ADR-0003, ADR-0010). The file <c>Golden/assignments.tsv</c> has one row
/// for each experiment and subject: the two buckets, the reason, the variant and the deduplication key.
/// A test re-computes each row and pins the SHA-256 of the file. A change of the file moves subjects
/// between variants and needs a new major version.
/// </summary>
public static class GoldenAssignments
{
    /// <summary>The header line of the file, with the column names.</summary>
    public const string Header = "experiment\tsubjectId\tallocationBucket\tvariantBucket\treason\tvariantKey\tdedupKey";

    private const string Salt = "a1b2c3d4e5f60708";
    private const string ResourceName = "ExperimentKit.Testing.Golden.assignments.tsv";

    /// <summary>The four experiments of the fixture.</summary>
    public static IReadOnlyList<Experiment> Experiments { get; } =
    [
        Create("checkout-button-color", 1, 10000, new Variant("control", 5000), new Variant("green", 5000)),
        Create("onboarding-flow", 1, 2500, new Variant("a", 3334), new Variant("b", 3333), new Variant("c", 3333)),
        Create("edge-weights", 1, 10000, new Variant("zero", 0), new Variant("one", 1), new Variant("rest", 9999)),
        Create("pricing-page", 3, 10000, new Variant("control", 5000), new Variant("higher", 5000)),
    ];

    /// <summary>The subject IDs of the fixture: generated IDs, Unicode, emoji and IDs that differ only in case.</summary>
    public static IReadOnlyList<string> Subjects { get; } = BuildSubjects();

    /// <summary>Reads the bytes of the committed file from the assembly.</summary>
    /// <returns>The bytes of the file.</returns>
    public static byte[] ReadFile()
    {
        using var stream = typeof(GoldenAssignments).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The resource {ResourceName} is missing.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    /// <summary>Gets the SHA-256 of a file as lower-case hexadecimal text.</summary>
    /// <param name="bytes">The bytes of the file.</param>
    /// <returns>The hash.</returns>
    public static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>Computes one row of the file from the experiment and the subject.</summary>
    /// <param name="experiment">The experiment.</param>
    /// <param name="subjectId">The subject ID.</param>
    /// <returns>The row, without the line break.</returns>
    public static string Row(Experiment experiment, string subjectId)
    {
        ArgumentNullException.ThrowIfNull(experiment);
        var allocation = BucketHasher.GetBucket(experiment.Salt, experiment.Key, BucketHasher.AllocationPurpose, subjectId);
        var variant = BucketHasher.GetBucket(experiment.Salt, experiment.Key, BucketHasher.VariantPurpose, subjectId);
        var assignment = ExperimentAssigner.Assign(experiment, new ExperimentSubject(subjectId));
        return string.Join(
            '\t',
            experiment.Key,
            subjectId,
            allocation.ToString(CultureInfo.InvariantCulture),
            variant.ToString(CultureInfo.InvariantCulture),
            assignment.Reason.ToString(),
            assignment.VariantKey ?? string.Empty,
            assignment.DeduplicationKey ?? string.Empty);
    }

    /// <summary>Computes the whole file text with the current code. Only a deliberate major-version change writes it.</summary>
    /// <returns>The file text with <c>\n</c> line breaks.</returns>
    public static string Compute()
    {
        var text = new StringBuilder(Header).Append('\n');
        foreach (var experiment in Experiments)
        {
            foreach (var subject in Subjects)
            {
                text.Append(Row(experiment, subject)).Append('\n');
            }
        }

        return text.ToString();
    }

    private static Experiment Create(string key, int epoch, int traffic, params Variant[] variants) => new()
    {
        Key = key,
        Name = key,
        Status = ExperimentStatus.Running,
        Salt = Salt,
        Epoch = epoch,
        TrafficBasisPoints = traffic,
        Variants = variants,
    };

    private static List<string> BuildSubjects()
    {
        var subjects = new List<string>();
        for (var i = 1; i <= 477; i++)
        {
            subjects.Add($"user-{i:D4}");
        }

        for (var i = 0; i < 20; i++)
        {
            subjects.Add($"anon-{i * 7919 + 104729:x8}");
        }

        subjects.AddRange(
        [
            "user-42",
            "User-42",
            "USER-42",
            "Ünïcödé-user",
            "用户-42",
            "user-\U0001F600",
            "\U0001F469‍\U0001F4BB-dev",
            "Straße",
        ]);
        return subjects;
    }
}
