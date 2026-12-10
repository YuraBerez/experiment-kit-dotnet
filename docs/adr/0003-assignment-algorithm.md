# ADR-0003: Assignment by MurmurHash3 buckets

Status: ACCEPTED
Date: 2026-12-10

## Context

A subject must get the same variant on each request, in each process, on each platform and in
each library version. The split must be uniform. A traffic change must not move the subjects
that stay in the experiment to another variant. Analysts and other clients must be able to
calculate the bucket again outside of .NET, to check an analysis.

## Options

1. **MurmurHash3 x86 32-bit.** Fast, with a good distribution on short, similar keys. Many
   experiment tools use it, and most languages have an implementation. It is not in the .NET
   base library, so we write it (approximately 50 lines) and test it against the reference
   vectors.
2. **xxHash64** through `System.IO.Hashing`. Fast. It adds a package dependency (ADR-0001).
3. **FNV-1a (32-bit).** Simple, but its distribution on short, similar keys
   (`user-1`, `user-2`) is weaker.
4. **SHA-256** from the base library. No own code, but slower, and more than this use needs.

## Decision

Option 1.

### Algorithm

- Hash: MurmurHash3, x86 variant, 32-bit result (`MurmurHash3_x86_32` in the reference code of
  Austin Appleby, SMHasher). Seed `0`. Input: the UTF-8 bytes of the string below. Result: an
  unsigned 32-bit integer. Blocks are read as little-endian on all platforms.
- Hash input: `salt + ":" + key + ":" + purpose + ":" + subjectId`.
- `bucket = hash mod 10000` (0 to 9999).
- Two purposes, with independent hashes:
  - `allocation`: the subject is in the traffic when `bucket < TrafficBasisPoints`.
  - `variant`: the subject gets the first variant, in definition order, where `bucket` is less
    than the sum of the weights up to and including that variant.
- The key and the salt cannot have `:` (their patterns do not permit it). So the input is not
  ambiguous, and the subject ID can have any character.
- The subject ID is used byte for byte (UTF-8), with no normalization.

The `purpose` part is added to the input `salt:key:subjectId`. Without it, the traffic check and
the variant choice use the same bucket. Then a traffic increase adds subjects to some variants
only, or a weight change moves subjects in and out of the traffic.

### Bias

`2^32 mod 10000 = 7296`. So buckets 0 to 7295 have 429497 hash values, and buckets 7296 to 9999
have 429496. The relative difference is less than 3 × 10⁻⁶. It is ignored.

### Implementation

- `ExperimentKit` has an internal `MurmurHash3` class with one method:
  `uint Hash32(ReadOnlySpan<byte> data, uint seed)`. It uses `BinaryPrimitives.ReadUInt32LittleEndian`
  and `BitOperations.RotateLeft`. It does not allocate for an input of 256 bytes or fewer
  (`stackalloc` for the UTF-8 bytes).
- The public `BucketHasher.GetBucket(salt, key, purpose, subjectId)` builds the input and returns
  the bucket.
- The tests include these published reference vectors of `MurmurHash3_x86_32`. The library must
  give each value:

  | Input bytes | Seed | Result |
  |---|---|---|
  | (empty) | `0x00000000` | `0x00000000` |
  | (empty) | `0x00000001` | `0x514E28B7` |
  | (empty) | `0xFFFFFFFF` | `0x81F16F39` |
  | `FF FF FF FF` | `0x00000000` | `0x76293B50` |
  | `21 43 65 87` | `0x00000000` | `0xF55B516B` |
  | `21 43 65 87` | `0x5082EDEE` | `0x2362F9DE` |
  | `21 43 65` | `0x00000000` | `0x7E4A8634` |
  | `21 43` | `0x00000000` | `0xA0F7B07A` |
  | `21` | `0x00000000` | `0x72661CF4` |
  | `00 00 00 00` | `0x00000000` | `0x2362F9DE` |
  | `00 00 00` | `0x00000000` | `0x85F0B427` |
  | `00 00` | `0x00000000` | `0x30F4C306` |
  | `00` | `0x00000000` | `0x514E28B7` |
  | `aaaa` (ASCII) | `0x9747B28C` | `0x5A97808A` |
  | `aaa` | `0x9747B28C` | `0x283E0130` |
  | `aa` | `0x9747B28C` | `0x5D211726` |
  | `a` | `0x9747B28C` | `0x7FA09EA6` |
  | `abcd` | `0x9747B28C` | `0xF0478627` |
  | `abc` | `0x9747B28C` | `0xC84A62DD` |
  | `ab` | `0x9747B28C` | `0x74875592` |
  | `Hello, world!` | `0x9747B28C` | `0x24884CBA` |
  | `ππππππππ` (UTF-8) | `0x9747B28C` | `0xD58063C1` |
  | `a` × 256 | `0x9747B28C` | `0x37405BDC` |
  | `The quick brown fox jumps over the lazy dog` | `0x9747B28C` | `0x2FA826CD` |

  The bucket test vectors of the library are in the spec, R-20.

### Calculate a bucket outside .NET

Use an implementation of `MurmurHash3_x86_32` that gives the reference values above. Then take
the unsigned result `mod 10000`. Examples:

- Python (`mmh3` package):
  `mmh3.hash("a1b2c3d4e5f60708:checkout-button-color:variant:user-42", 0, signed=False) % 10000`
  gives `1106`.
- Java (Guava): `Integer.toUnsignedLong(Hashing.murmur3_32_fixed(0).hashString(input, UTF_8).asInt()) % 10000`.
  Use `murmur3_32_fixed`. The old `murmur3_32` gives wrong results for characters outside the
  Basic Multilingual Plane.
- ClickHouse: `murmurHash3_32(input) % 10000`.
- Other tools: some tools use another seed or another byte order for the tail. Before you trust a
  tool, check it with the spec vectors (R-20).

## Consequences

- No dependency, and the same result in every language that has a correct MurmurHash3 x86 32-bit.
- The traffic and the variant are independent. A traffic increase adds subjects and moves no
  one. A traffic decrease removes subjects and moves no one to another variant.
- With cumulative ranges, a weight change moves only the subjects in the part of the range that
  changes owner. For two variants this is the minimum number of moves. For three or more
  variants, a change of an early weight can move subjects of later variants. The admin page
  shows the moved part before the save (spec R-46a, R-64).
- The salt and the key are in the hash, so two experiments do not give correlated variants.
- MurmurHash3 is not a cryptographic hash. This is not a problem: the bucket is not a secret.
  The protection against a client that chooses its variant is the subject ID, not the hash. For
  an authenticated user the host gives the ID. An anonymous resolver that takes a client-chosen
  ID lets the client try IDs until it gets the variant that it wants (spec R-57a).
- The hash is a contract (ADR-0002). A change to it needs a new major version.
