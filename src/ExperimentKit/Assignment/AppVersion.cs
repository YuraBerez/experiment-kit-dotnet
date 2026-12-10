using System.Globalization;

namespace ExperimentKit;

/// <summary>
/// A version with 1 to 4 numeric parts (spec R-25). Missing parts are 0. A suffix that starts
/// with <c>-</c> or <c>+</c> is ignored.
/// </summary>
internal readonly record struct AppVersion(int Major, int Minor, int Build, int Revision) : IComparable<AppVersion>
{
    private const int MaxParts = 4;

    public static bool TryParse(string? value, out AppVersion version)
    {
        version = default;
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        var text = value.AsSpan();
        var suffix = text.IndexOfAny('-', '+');
        if (suffix >= 0)
        {
            text = text[..suffix];
        }

        Span<int> parts = stackalloc int[MaxParts];
        var count = 0;
        while (true)
        {
            if (count == MaxParts)
            {
                return false;
            }

            var dot = text.IndexOf('.');
            var part = dot >= 0 ? text[..dot] : text;
            if (!TryParsePart(part, out parts[count]))
            {
                return false;
            }

            count++;
            if (dot < 0)
            {
                break;
            }

            text = text[(dot + 1)..];
        }

        version = new AppVersion(parts[0], parts[1], parts[2], parts[3]);
        return true;
    }

    public int CompareTo(AppVersion other)
    {
        var result = Major.CompareTo(other.Major);
        if (result == 0)
        {
            result = Minor.CompareTo(other.Minor);
        }

        if (result == 0)
        {
            result = Build.CompareTo(other.Build);
        }

        return result == 0 ? Revision.CompareTo(other.Revision) : result;
    }

    private static bool TryParsePart(ReadOnlySpan<char> part, out int value)
    {
        value = 0;
        if (part.IsEmpty)
        {
            return false;
        }

        foreach (var c in part)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
