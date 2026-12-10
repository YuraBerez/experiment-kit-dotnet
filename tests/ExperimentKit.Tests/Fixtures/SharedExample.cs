namespace ExperimentKit.Tests.Fixtures;

/// <summary>The shared example of spec section 5.</summary>
internal static class SharedExample
{
    public const string Key = "checkout-button-color";
    public const string Salt = "a1b2c3d4e5f60708";

    public static Experiment Running(int control = 5000, int green = 5000, int traffic = 10000) => new()
    {
        Key = Key,
        Name = "Checkout button color",
        Status = ExperimentStatus.Running,
        Salt = Salt,
        Epoch = 1,
        TrafficBasisPoints = traffic,
        Variants =
        [
            new Variant("control", control, """{"color":"blue"}"""),
            new Variant("green", green, """{"color":"green"}"""),
        ],
    };

    public static Experiment WithWeights(params int[] weights) => Running() with
    {
        Variants = [.. weights.Select((w, i) => new Variant($"v{i}", w))],
    };

    public static ExperimentDefinition Definition() => new()
    {
        Key = Key,
        Name = "Checkout button color",
        TrafficBasisPoints = 10000,
        Variants =
        [
            new Variant("control", 5000, """{"color":"blue"}"""),
            new Variant("green", 5000, """{"color":"green"}"""),
        ],
    };

    public static ExperimentSubject Subject(string id) => new(id);
}
