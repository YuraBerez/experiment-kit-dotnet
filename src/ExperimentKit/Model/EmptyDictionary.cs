using System.Collections.ObjectModel;

namespace ExperimentKit;

/// <summary>The shared empty dictionary of the model defaults.</summary>
internal static class EmptyDictionary
{
    public static readonly IReadOnlyDictionary<string, string> Instance =
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(StringComparer.Ordinal));
}
