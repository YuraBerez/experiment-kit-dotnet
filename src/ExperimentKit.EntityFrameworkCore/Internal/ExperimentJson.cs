using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ExperimentKit.EntityFrameworkCore.Internal;

/// <summary>
/// The JSON of the <c>targeting</c> and <c>forced_variants</c> columns. Own document types, so a
/// change of a public record does not change the stored format. Source generated, no reflection.
/// </summary>
internal static class ExperimentJson
{
    public static string WriteTargeting(IReadOnlyList<TargetingRule> rules) =>
        JsonSerializer.Serialize(
            rules.Select(r => new RuleDocument
            {
                Conditions = [.. r.Conditions.Select(c => new ConditionDocument
                {
                    Attribute = c.Attribute,
                    Operator = (int)c.Operator,
                    Values = [.. c.Values],
                })],
            }).ToList(),
            ExperimentJsonContext.Default.ListRuleDocument);

    public static IReadOnlyList<TargetingRule> ReadTargeting(string json) =>
        [.. (JsonSerializer.Deserialize(json, ExperimentJsonContext.Default.ListRuleDocument) ?? [])
            .Select(r => new TargetingRule([.. r.Conditions.Select(c => new TargetingCondition(c.Attribute, (TargetingOperator)c.Operator, c.Values))]))];

    public static string WriteForcedVariants(IReadOnlyDictionary<string, string> forced) =>
        JsonSerializer.Serialize(
            forced.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
            ExperimentJsonContext.Default.DictionaryStringString);

    public static IReadOnlyDictionary<string, string> ReadForcedVariants(string json) =>
        JsonSerializer.Deserialize(json, ExperimentJsonContext.Default.DictionaryStringString)
        ?? new Dictionary<string, string>(StringComparer.Ordinal);

    public static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}

internal sealed class RuleDocument
{
    public List<ConditionDocument> Conditions { get; set; } = [];
}

internal sealed class ConditionDocument
{
    public string Attribute { get; set; } = "";

    public int Operator { get; set; }

    public List<string> Values { get; set; } = [];
}

[JsonSerializable(typeof(List<RuleDocument>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal sealed partial class ExperimentJsonContext : JsonSerializerContext
{
}
