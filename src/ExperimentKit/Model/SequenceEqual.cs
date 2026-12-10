namespace ExperimentKit;

/// <summary>Compares two lists by value. Two null lists are equal.</summary>
internal static class SequenceEqual
{
    public static bool Of<T>(IReadOnlyList<T>? left, IReadOnlyList<T>? right, IEqualityComparer<T> comparer)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Count != right.Count)
        {
            return false;
        }

        for (var i = 0; i < left.Count; i++)
        {
            if (!comparer.Equals(left[i], right[i]))
            {
                return false;
            }
        }

        return true;
    }
}
