using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ExperimentKit;

/// <summary>
/// Checks an experiment definition (spec R-2 to R-8, R-13, R-28, R-29) and gives all errors, not
/// only the first one (R-9).
/// </summary>
internal static class ExperimentValidator
{
    public const int MaxKeyLength = 64;
    public const int MaxNameLength = 200;
    public const int MaxDescriptionLength = 2000;
    public const int MinVariants = 2;
    public const int MaxVariants = 20;
    public const int MaxPayloadBytes = 8192;
    public const int MinSaltLength = 8;
    public const int MaxSaltLength = 32;
    public const int MaxRules = 50;
    public const int MaxConditions = 20;
    public const int MaxValues = 500;
    public const int MaxForcedVariants = 1000;

    public static IReadOnlyList<ExperimentValidationError> Validate(ExperimentDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        var errors = new List<ExperimentValidationError>();
        if (!IsKey(definition.Key))
        {
            errors.Add(new("Key", $"The key must match ^[a-z0-9][a-z0-9._-]{{0,{MaxKeyLength - 1}}}$."));
        }

        if (string.IsNullOrEmpty(definition.Name) || definition.Name.Length > MaxNameLength)
        {
            errors.Add(new("Name", $"The name must have 1 to {MaxNameLength} characters."));
        }

        if (definition.Description is { Length: > MaxDescriptionLength })
        {
            errors.Add(new("Description", $"The description must have {MaxDescriptionLength} characters or fewer."));
        }

        if (definition.TrafficBasisPoints is < 0 or > BucketHasher.BucketCount)
        {
            errors.Add(new("TrafficBasisPoints", $"The traffic must be from 0 to {BucketHasher.BucketCount} basis points."));
        }

        if (definition.Salt is not null && !IsSalt(definition.Salt))
        {
            errors.Add(new("Salt", $"The salt must match ^[A-Za-z0-9]{{{MinSaltLength},{MaxSaltLength}}}$."));
        }

        ValidateVariants(definition.Variants, errors);
        ValidateTargeting(definition.Targeting, errors);
        ValidateForcedVariants(definition.ForcedVariants, definition.Variants, errors);
        return errors;
    }

    /// <summary>
    /// Checks a change of an existing experiment: the definition rules, and the rules of R-13
    /// (the key never changes; the variant keys and their order do not change after the first start).
    /// </summary>
    public static IReadOnlyList<ExperimentValidationError> ValidateUpdate(Experiment current, ExperimentDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(current);

        var errors = new List<ExperimentValidationError>(Validate(definition));
        if (!string.Equals(current.Key, definition.Key, StringComparison.Ordinal))
        {
            errors.Add(new("Key", "The key cannot change."));
        }

        if (current.StartedAt is not null && !SameVariantKeys(current.Variants, definition.Variants))
        {
            errors.Add(new("Variants", "The variant keys and their order cannot change after the first start."));
        }

        return errors;
    }

    public static void ThrowIfInvalid(ExperimentDefinition definition) => ThrowIfAny(Validate(definition));

    public static void ThrowIfInvalidUpdate(Experiment current, ExperimentDefinition definition) =>
        ThrowIfAny(ValidateUpdate(current, definition));

    private static void ThrowIfAny(IReadOnlyList<ExperimentValidationError> errors)
    {
        if (errors.Count > 0)
        {
            throw new ExperimentValidationException(errors);
        }
    }

    private static void ValidateVariants(IReadOnlyList<Variant>? variants, List<ExperimentValidationError> errors)
    {
        if (variants is null || variants.Count is < MinVariants or > MaxVariants)
        {
            errors.Add(new("Variants", $"An experiment must have {MinVariants} to {MaxVariants} variants."));
        }

        if (variants is null)
        {
            return;
        }

        var keys = new HashSet<string>(StringComparer.Ordinal);
        long sum = 0;
        for (var i = 0; i < variants.Count; i++)
        {
            var field = Index("Variants", i);
            var variant = variants[i];
            if (variant is null)
            {
                errors.Add(new(field, "The variant is missing."));
                continue;
            }

            if (!IsKey(variant.Key))
            {
                errors.Add(new(field + ".Key", $"The variant key must match ^[a-z0-9][a-z0-9._-]{{0,{MaxKeyLength - 1}}}$."));
            }
            else if (!keys.Add(variant.Key))
            {
                errors.Add(new(field + ".Key", $"The variant key '{variant.Key}' is not unique."));
            }

            if (variant.WeightBasisPoints is < 0 or > BucketHasher.BucketCount)
            {
                errors.Add(new(field + ".WeightBasisPoints", $"The weight must be from 0 to {BucketHasher.BucketCount}."));
            }

            sum += variant.WeightBasisPoints;
            if (variant.Payload is not null && !IsPayload(variant.Payload, out var payloadError))
            {
                errors.Add(new(field + ".Payload", payloadError));
            }
        }

        if (sum != BucketHasher.BucketCount)
        {
            errors.Add(new("Variants", string.Create(
                CultureInfo.InvariantCulture,
                $"The weights must add up to {BucketHasher.BucketCount}; they add up to {sum}.")));
        }
    }

    private static void ValidateTargeting(IReadOnlyList<TargetingRule>? rules, List<ExperimentValidationError> errors)
    {
        if (rules is null || rules.Count > MaxRules)
        {
            errors.Add(new("Targeting", $"An experiment must have {MaxRules} targeting rules or fewer."));
        }

        if (rules is null)
        {
            return;
        }

        for (var r = 0; r < rules.Count; r++)
        {
            var ruleField = Index("Targeting", r);
            var conditions = rules[r]?.Conditions;
            if (rules[r] is null)
            {
                errors.Add(new(ruleField, "The rule is missing."));
                continue;
            }

            if (conditions is null || conditions.Count > MaxConditions)
            {
                errors.Add(new(ruleField + ".Conditions", $"A rule must have {MaxConditions} conditions or fewer."));
            }

            if (conditions is null)
            {
                continue;
            }

            for (var c = 0; c < conditions.Count; c++)
            {
                ValidateCondition(conditions[c], Index(ruleField + ".Conditions", c), errors);
            }
        }
    }

    private static void ValidateCondition(TargetingCondition? condition, string field, List<ExperimentValidationError> errors)
    {
        if (condition is null)
        {
            errors.Add(new(field, "The condition is missing."));
            return;
        }

        if (string.IsNullOrEmpty(condition.Attribute))
        {
            errors.Add(new(field + ".Attribute", "The attribute name is missing."));
        }

        if (!Enum.IsDefined(condition.Operator))
        {
            errors.Add(new(field + ".Operator", "The operator is not known."));
            return;
        }

        var values = condition.Values;
        var valuesField = field + ".Values";
        if (values is null || values.Any(v => v is null))
        {
            errors.Add(new(valuesField, "The values must not be null."));
            return;
        }

        var (min, max) = condition.Operator switch
        {
            TargetingOperator.In or TargetingOperator.NotIn => (1, MaxValues),
            TargetingOperator.Exists or TargetingOperator.NotExists => (0, 0),
            _ => (1, 1),
        };
        if (values.Count < min || values.Count > max)
        {
            errors.Add(new(valuesField, string.Create(
                CultureInfo.InvariantCulture,
                $"The operator {condition.Operator} needs {(min == max ? $"{min}" : $"{min} to {max}")} values.")));
            return;
        }

        if (condition.Operator is TargetingOperator.VersionAtLeast or TargetingOperator.VersionBelow
            && !AppVersion.TryParse(values[0], out _))
        {
            errors.Add(new(valuesField, $"'{values[0]}' is not a version (1 to 4 numeric parts)."));
        }

        if (condition.Operator is TargetingOperator.NumberAtLeast or TargetingOperator.NumberBelow
            && !TargetingEvaluator.TryParseNumber(values[0], out _))
        {
            errors.Add(new(valuesField, $"'{values[0]}' is not a number (invariant culture)."));
        }
    }

    private static void ValidateForcedVariants(
        IReadOnlyDictionary<string, string>? forced,
        IReadOnlyList<Variant>? variants,
        List<ExperimentValidationError> errors)
    {
        if (forced is null || forced.Count > MaxForcedVariants)
        {
            errors.Add(new("ForcedVariants", $"An experiment must have {MaxForcedVariants} forced variants or fewer."));
        }

        if (forced is null)
        {
            return;
        }

        foreach (var (subjectId, variantKey) in forced)
        {
            var field = $"ForcedVariants[{subjectId}]";
            if (subjectId.Length is 0 or > ExperimentSubject.MaxIdLength)
            {
                errors.Add(new(field, $"The subject ID must have 1 to {ExperimentSubject.MaxIdLength} characters."));
            }

            if (variants is not null && !variants.Any(v => v is not null && string.Equals(v.Key, variantKey, StringComparison.Ordinal)))
            {
                errors.Add(new(field, $"The experiment has no variant '{variantKey}'."));
            }
        }
    }

    private static bool SameVariantKeys(IReadOnlyList<Variant>? current, IReadOnlyList<Variant>? next) =>
        current is not null
        && next is not null
        && current.Count == next.Count
        && current.Zip(next).All(p => string.Equals(p.First?.Key, p.Second?.Key, StringComparison.Ordinal));

    private static bool IsKey(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxKeyLength || !IsLowerOrDigit(value[0]))
        {
            return false;
        }

        foreach (var c in value)
        {
            if (!IsLowerOrDigit(c) && c is not ('.' or '_' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsLowerOrDigit(char c) => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c);

    private static bool IsSalt(string value) =>
        value.Length is >= MinSaltLength and <= MaxSaltLength && value.All(char.IsAsciiLetterOrDigit);

    private static bool IsPayload(string payload, out string error)
    {
        if (Encoding.UTF8.GetByteCount(payload) > MaxPayloadBytes)
        {
            error = $"The payload must have {MaxPayloadBytes} UTF-8 bytes or fewer.";
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(payload);
            error = string.Empty;
            return true;
        }
        catch (JsonException)
        {
            error = "The payload is not a valid JSON value.";
            return false;
        }
    }

    private static string Index(string field, int index) =>
        string.Create(CultureInfo.InvariantCulture, $"{field}[{index}]");
}
