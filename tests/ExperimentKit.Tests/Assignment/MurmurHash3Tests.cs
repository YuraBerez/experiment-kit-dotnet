using System.Text;

namespace ExperimentKit.Tests.Assignment;

public class MurmurHash3Tests
{
    public static TheoryData<string, uint, uint> ReferenceVectors() => new()
    {
        { "", 0x00000000, 0x00000000 },
        { "", 0x00000001, 0x514E28B7 },
        { "", 0xFFFFFFFF, 0x81F16F39 },
        { "FFFFFFFF", 0x00000000, 0x76293B50 },
        { "21436587", 0x00000000, 0xF55B516B },
        { "21436587", 0x5082EDEE, 0x2362F9DE },
        { "214365", 0x00000000, 0x7E4A8634 },
        { "2143", 0x00000000, 0xA0F7B07A },
        { "21", 0x00000000, 0x72661CF4 },
        { "00000000", 0x00000000, 0x2362F9DE },
        { "000000", 0x00000000, 0x85F0B427 },
        { "0000", 0x00000000, 0x30F4C306 },
        { "00", 0x00000000, 0x514E28B7 },
    };

    public static TheoryData<string, uint, uint> TextVectors() => new()
    {
        { "aaaa", 0x9747B28C, 0x5A97808A },
        { "aaa", 0x9747B28C, 0x283E0130 },
        { "aa", 0x9747B28C, 0x5D211726 },
        { "a", 0x9747B28C, 0x7FA09EA6 },
        { "abcd", 0x9747B28C, 0xF0478627 },
        { "abc", 0x9747B28C, 0xC84A62DD },
        { "ab", 0x9747B28C, 0x74875592 },
        { "Hello, world!", 0x9747B28C, 0x24884CBA },
        { "ππππππππ", 0x9747B28C, 0xD58063C1 },
        { new string('a', 256), 0x9747B28C, 0x37405BDC },
        { "The quick brown fox jumps over the lazy dog", 0x9747B28C, 0x2FA826CD },
    };

    // S-ASN-1a: published MurmurHash3 x86 32-bit reference vectors (byte inputs).
    [Theory]
    [MemberData(nameof(ReferenceVectors))]
    public void S_ASN_1a_byte_reference_vectors(string hexInput, uint seed, uint expected)
    {
        Assert.Equal(expected, MurmurHash3.Hash32(Convert.FromHexString(hexInput), seed));
    }

    // S-ASN-1a: published MurmurHash3 x86 32-bit reference vectors (UTF-8 text inputs).
    [Theory]
    [MemberData(nameof(TextVectors))]
    public void S_ASN_1a_text_reference_vectors(string input, uint seed, uint expected)
    {
        Assert.Equal(expected, MurmurHash3.Hash32(Encoding.UTF8.GetBytes(input), seed));
    }
}
