using System.Globalization;

namespace ExperimentKit;

/// <summary>
/// Matches a subject against targeting rules (spec R-21 to R-27). A missing attribute, or a value
/// that cannot be parsed for the operator, does not match. Only <see cref="TargetingOperator.NotExists"/>
/// matches a missing attribute. It never throws for incorrect rule data.
/// </summary>
internal static class TargetingEvaluator
{
    public const string CountryAttribute = "country";
    public const string PlatformAttribute = "platform";
    public const string AppVersionAttribute = "appVersion";

    private const NumberStyles NumberFormat = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;

    public static bool Matches(IReadOnlyList<TargetingRule>? rules, ExperimentSubject subject)
    {
        if (rules is null || rules.Count == 0)
        {
            return true;
        }

        foreach (var rule in rules)
        {
            if (rule is not null && RuleMatches(rule, subject))
            {
                return true;
            }
        }

        return false;
    }

    public static bool TryParseNumber(string? value, out decimal number) =>
        decimal.TryParse(value, NumberFormat, CultureInfo.InvariantCulture, out number);

    private static bool RuleMatches(TargetingRule rule, ExperimentSubject subject)
    {
        if (rule.Conditions is null)
        {
            return false;
        }

        foreach (var condition in rule.Conditions)
        {
            if (condition is null || !ConditionMatches(condition, subject))
            {
                return false;
            }
        }

        return true;
    }

    private static bool ConditionMatches(TargetingCondition condition, ExperimentSubject subject)
    {
        var value = ReadAttribute(subject, condition.Attribute);
        var values = condition.Values;

        if (condition.Operator == TargetingOperator.NotExists)
        {
            return value is null;
        }

        if (value is null || values is null)
        {
            return false;
        }

        return condition.Operator switch
        {
            TargetingOperator.Exists => true,
            TargetingOperator.In => Contains(values, value),
            TargetingOperator.NotIn => !Contains(values, value),
            TargetingOperator.VersionAtLeast => CompareVersions(value, values) is >= 0,
            TargetingOperator.VersionBelow => CompareVersions(value, values) is < 0,
            TargetingOperator.NumberAtLeast => CompareNumbers(value, values) is >= 0,
            TargetingOperator.NumberBelow => CompareNumbers(value, values) is < 0,
            _ => false,
        };
    }

    private static string? ReadAttribute(ExperimentSubject subject, string? attribute)
    {
        var value = attribute switch
        {
            null => null,
            CountryAttribute => subject.Country,
            PlatformAttribute => subject.Platform,
            AppVersionAttribute => subject.AppVersion,
            _ => subject.Attributes is { } attributes && attributes.TryGetValue(attribute, out var custom) ? custom : null,
        };

        // An empty value is the same as a missing attribute.
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static bool Contains(IReadOnlyList<string> values, string value)
    {
        foreach (var candidate in values)
        {
            if (string.Equals(candidate, value, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static int? CompareVersions(string value, IReadOnlyList<string> values) =>
        values.Count == 1 && AppVersion.TryParse(value, out var actual) && AppVersion.TryParse(values[0], out var expected)
            ? actual.CompareTo(expected)
            : null;

    private static int? CompareNumbers(string value, IReadOnlyList<string> values) =>
        values.Count == 1 && TryParseNumber(value, out var actual) && TryParseNumber(values[0], out var expected)
            ? actual.CompareTo(expected)
            : null;
}
