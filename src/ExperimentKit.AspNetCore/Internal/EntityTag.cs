using System.Security.Cryptography;
using Microsoft.Extensions.Primitives;

namespace ExperimentKit.AspNetCore;

/// <summary>The assignments tag and the conditional request (spec R-55a, R-55b).</summary>
internal static class EntityTag
{
    private const int HashBytes = 16;

    /// <summary>A quoted string of the first 16 bytes of the SHA-256 of the body, in base64url.</summary>
    public static string Compute(ReadOnlySpan<byte> body)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(body, hash);
        var text = Convert.ToBase64String(hash[..HashBytes]).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"\"{text}\"";
    }

    /// <summary>
    /// Tells whether one tag of the <c>If-None-Match</c> value equals <paramref name="tag"/>
    /// (weak comparison), or the value is <c>*</c>. A value that is not a valid tag does not match.
    /// </summary>
    public static bool Matches(StringValues ifNoneMatch, string tag)
    {
        foreach (var header in ifNoneMatch)
        {
            if (header is null)
            {
                continue;
            }

            foreach (var part in header.Split(','))
            {
                var candidate = part.Trim();
                if (candidate == "*")
                {
                    return true;
                }

                if (candidate.StartsWith("W/", StringComparison.Ordinal))
                {
                    candidate = candidate[2..];
                }

                if (candidate.Length >= 2 && candidate[0] == '"' && candidate[^1] == '"' && candidate == tag)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
