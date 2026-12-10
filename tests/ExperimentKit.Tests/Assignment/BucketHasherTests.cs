using System.Text;

namespace ExperimentKit.Tests.Assignment;

public class BucketHasherTests
{
    public static TheoryData<string, string, string, string, uint, int> SpecVectors() => new()
    {
        { "a1b2c3d4e5f60708", "checkout-button-color", "allocation", "user-42", 0x0d5baa86, 1238 },
        { "a1b2c3d4e5f60708", "checkout-button-color", "variant", "user-42", 0xc873ef52, 1106 },
        { "a1b2c3d4e5f60708", "checkout-button-color", "allocation", "user-43", 0x431268e6, 9974 },
        { "a1b2c3d4e5f60708", "checkout-button-color", "variant", "user-43", 0x2045a115, 4133 },
        { "a1b2c3d4e5f60708", "checkout-button-color", "variant", "Ölga-ü", 0xdc066c47, 8455 },
        { "x", "onboarding-flow", "variant", "00000000-0000-0000-0000-000000000001", 0x6e52d033, 1011 },
    };

    // S-ASN-1: the test vectors of spec R-20.
    [Theory]
    [MemberData(nameof(SpecVectors))]
    public void S_ASN_1_spec_vectors(string salt, string key, string purpose, string subjectId, uint hash, int bucket)
    {
        var input = $"{salt}:{key}:{purpose}:{subjectId}";

        Assert.Equal(hash, MurmurHash3.Hash32(Encoding.UTF8.GetBytes(input), 0));
        Assert.Equal(bucket, BucketHasher.GetBucket(salt, key, purpose, subjectId));
    }

    [Fact]
    public void Purpose_constants_match_the_spec()
    {
        Assert.Equal("allocation", BucketHasher.AllocationPurpose);
        Assert.Equal("variant", BucketHasher.VariantPurpose);
        Assert.Equal(10000, BucketHasher.BucketCount);
    }

    [Fact]
    public void Long_input_that_does_not_fit_the_stack_buffer_gives_the_same_bucket_as_the_reference()
    {
        var subjectId = new string('ü', 400);
        var input = Encoding.UTF8.GetBytes($"s:k:variant:{subjectId}");
        var expected = (int)(MurmurHash3.Hash32(input, 0) % 10000);

        Assert.Equal(expected, BucketHasher.GetBucket("s", "k", "variant", subjectId));
    }

    [Fact]
    public void Subject_id_is_used_byte_for_byte()
    {
        Assert.NotEqual(
            BucketHasher.GetBucket("a1b2c3d4e5f60708", "k", "variant", "User-42"),
            BucketHasher.GetBucket("a1b2c3d4e5f60708", "k", "variant", "user-42"));
    }

    [Fact]
    public void Null_argument_throws()
    {
        Assert.Throws<ArgumentNullException>(() => BucketHasher.GetBucket(null!, "k", "variant", "u"));
        Assert.Throws<ArgumentNullException>(() => BucketHasher.GetBucket("s", null!, "variant", "u"));
        Assert.Throws<ArgumentNullException>(() => BucketHasher.GetBucket("s", "k", null!, "u"));
        Assert.Throws<ArgumentNullException>(() => BucketHasher.GetBucket("s", "k", "variant", null!));
    }
}
