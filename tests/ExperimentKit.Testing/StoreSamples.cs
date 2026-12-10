namespace ExperimentKit.Testing;

/// <summary>Experiments for the store tests. Every field has a value, so a round trip checks all of them.</summary>
internal static class StoreSamples
{
    private static readonly DateTimeOffset createdAt = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);

    public static Experiment Create(string key = "checkout-button-color", ExperimentStatus status = ExperimentStatus.Draft, int version = 1) => new()
    {
        Key = key,
        Name = "Checkout button color",
        Description = "Tests the color of the checkout button.",
        Status = status,
        Salt = "a1b2c3d4e5f60708",
        Epoch = 2,
        TrafficBasisPoints = 7500,
        Variants =
        [
            new Variant("control", 5000, """{"color":"blue"}"""),
            new Variant("green", 3000, """{"color":"green"}"""),
            new Variant("red", 2000),
        ],
        Targeting =
        [
            new TargetingRule(
            [
                new TargetingCondition("country", TargetingOperator.In, ["UA", "PL"]),
                new TargetingCondition("appVersion", TargetingOperator.VersionAtLeast, ["2.1.0"]),
            ]),
        ],
        ForcedVariants = new Dictionary<string, string> { ["qa-user-1"] = "green", ["qa-user-2"] = "red" },
        Version = version,
        CreatedAt = createdAt,
        UpdatedAt = createdAt.AddMinutes(version),
        StartedAt = status == ExperimentStatus.Draft ? null : createdAt.AddHours(1),
        StoppedAt = status == ExperimentStatus.Stopped ? createdAt.AddDays(1) : null,
    };
}
