using System.Text;

namespace ExperimentKit;

/// <summary>
/// Calculates the bucket of a subject (ADR-0003):
/// <c>MurmurHash3_x86_32(UTF8(salt + ":" + key + ":" + purpose + ":" + subjectId), seed: 0) mod 10000</c>.
/// </summary>
/// <remarks>
/// The algorithm is part of the public contract. A host or an analyst can calculate the same
/// bucket in another language with a correct MurmurHash3 x86 32-bit implementation.
/// </remarks>
public static class BucketHasher
{
    /// <summary>The number of buckets. A bucket is from 0 to 9999.</summary>
    public const int BucketCount = 10000;

    /// <summary>The purpose of the traffic check.</summary>
    public const string AllocationPurpose = "allocation";

    /// <summary>The purpose of the variant choice.</summary>
    public const string VariantPurpose = "variant";

    private const int StackLimit = 256;
    private static readonly UTF8Encoding utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Gets the bucket of a subject for a purpose.</summary>
    /// <param name="salt">The salt of the experiment.</param>
    /// <param name="key">The experiment key.</param>
    /// <param name="purpose"><see cref="AllocationPurpose"/> or <see cref="VariantPurpose"/>.</param>
    /// <param name="subjectId">The subject ID, used byte for byte.</param>
    /// <returns>The bucket, from 0 to 9999.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static int GetBucket(string salt, string key, string purpose, string subjectId)
    {
        ArgumentNullException.ThrowIfNull(salt);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(purpose);
        ArgumentNullException.ThrowIfNull(subjectId);

        var length = utf8.GetByteCount(salt) + utf8.GetByteCount(key) + utf8.GetByteCount(purpose)
            + utf8.GetByteCount(subjectId) + 3;
        Span<byte> buffer = length <= StackLimit ? stackalloc byte[StackLimit] : new byte[length];
        buffer = buffer[..length];

        var position = Write(salt, buffer, 0);
        buffer[position++] = (byte)':';
        position = Write(key, buffer, position);
        buffer[position++] = (byte)':';
        position = Write(purpose, buffer, position);
        buffer[position++] = (byte)':';
        Write(subjectId, buffer, position);

        return (int)(MurmurHash3.Hash32(buffer, 0) % BucketCount);
    }

    private static int Write(string value, Span<byte> buffer, int position) =>
        position + utf8.GetBytes(value, buffer[position..]);
}
