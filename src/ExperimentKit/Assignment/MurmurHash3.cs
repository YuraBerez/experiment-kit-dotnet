using System.Buffers.Binary;
using System.Numerics;

namespace ExperimentKit;

/// <summary>
/// MurmurHash3, x86 variant, 32-bit result (the reference code of Austin Appleby, SMHasher).
/// Blocks are read as little-endian on all platforms (ADR-0003).
/// </summary>
internal static class MurmurHash3
{
    private const uint C1 = 0xcc9e2d51;
    private const uint C2 = 0x1b873593;

    public static uint Hash32(ReadOnlySpan<byte> data, uint seed)
    {
        var h1 = seed;
        var blockCount = data.Length / 4;

        for (var i = 0; i < blockCount; i++)
        {
            var k1 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(i * 4, 4));
            h1 ^= MixK1(k1);
            h1 = BitOperations.RotateLeft(h1, 13);
            h1 = (h1 * 5) + 0xe6546b64;
        }

        var tail = data[(blockCount * 4)..];
        uint tailK1 = 0;
        switch (tail.Length)
        {
            case 3:
                tailK1 ^= (uint)tail[2] << 16;
                goto case 2;
            case 2:
                tailK1 ^= (uint)tail[1] << 8;
                goto case 1;
            case 1:
                tailK1 ^= tail[0];
                h1 ^= MixK1(tailK1);
                break;
        }

        h1 ^= (uint)data.Length;
        return FinalMix(h1);
    }

    private static uint MixK1(uint k1)
    {
        k1 *= C1;
        k1 = BitOperations.RotateLeft(k1, 15);
        return k1 * C2;
    }

    private static uint FinalMix(uint h)
    {
        h ^= h >> 16;
        h *= 0x85ebca6b;
        h ^= h >> 13;
        h *= 0xc2b2ae35;
        h ^= h >> 16;
        return h;
    }
}
