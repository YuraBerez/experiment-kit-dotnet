# Bucketing outside .NET

The bucket of a subject is a public formula. You can calculate it in another language or in SQL,
for example to check an assignment in a data warehouse, to find the variant of a user in a
report, or to test a client.

## The formula

```text
bucket = MurmurHash3_x86_32( UTF8(salt + ":" + key + ":" + purpose + ":" + subjectId), seed = 0 ) mod 10000
```

- The hash is MurmurHash3, x86 variant, 32-bit result, seed 0. The result is unsigned
  (0 to 4294967295). The blocks are read as little-endian.
- `purpose` is `allocation` for the traffic and `variant` for the variant.
- The subject ID is used byte for byte as UTF-8: no trim, no case change, no Unicode
  normalization.
- The salt and the key cannot contain `:`, so the input is not ambiguous.

Then apply the steps of the evaluation ([Experiments](experiments.md#how-a-subject-gets-a-variant)):

1. A forced variant, the status and the targeting come first. The bucket does not apply to them.
2. The subject is in the traffic when `bucket(allocation) < TrafficBasisPoints`.
3. The variant is the first variant, in definition order, for which `bucket(variant)` is less
   than the sum of its weight and the weights before it.

You need the salt and the variants of the experiment. `IExperimentManager.GetAsync(key)` gives
them, and the EF Core stores keep them in `experimentkit_experiments.salt` and
`experimentkit_variants` (ordered by `position`).

## Test vectors

Every implementation must give these values. They are the test vectors of the library (spec
R-20).

| Hash input (UTF-8) | MurmurHash3 (hex) | Bucket |
|---|---|---|
| `a1b2c3d4e5f60708:checkout-button-color:allocation:user-42` | `0d5baa86` | 1238 |
| `a1b2c3d4e5f60708:checkout-button-color:variant:user-42` | `c873ef52` | 1106 |
| `a1b2c3d4e5f60708:checkout-button-color:allocation:user-43` | `431268e6` | 9974 |
| `a1b2c3d4e5f60708:checkout-button-color:variant:user-43` | `2045a115` | 4133 |
| `a1b2c3d4e5f60708:checkout-button-color:variant:Ölga-ü` | `dc066c47` | 8455 |
| `x:onboarding-flow:variant:00000000-0000-0000-0000-000000000001` | `6e52d033` | 1011 |

The salt `x` in the last row is shorter than a valid salt. The hash accepts it; only the
validation of a definition rejects it. The row with `Ölga-ü` tests the UTF-8 bytes.

With weights `control` 5000 and `green` 5000 and traffic 2000, `user-42` (allocation 1238, variant
1106) is in the traffic and gets `control`. `user-43` (allocation 9974) is not in the traffic.

The snippets below give all six values, and the published MurmurHash3 reference vectors of
[ADR-0003](../adr/0003-assignment-algorithm.md).

## Python

No package is necessary.

```python
def murmur3_32(data: bytes, seed: int = 0) -> int:
    """MurmurHash3 x86 32-bit. Returns an unsigned 32-bit integer."""
    c1, c2 = 0xCC9E2D51, 0x1B873593
    mask = 0xFFFFFFFF
    h1 = seed & mask
    block_end = len(data) - len(data) % 4
    for i in range(0, block_end, 4):
        k1 = int.from_bytes(data[i:i + 4], "little")
        k1 = (k1 * c1) & mask
        k1 = ((k1 << 15) | (k1 >> 17)) & mask
        k1 = (k1 * c2) & mask
        h1 ^= k1
        h1 = ((h1 << 13) | (h1 >> 19)) & mask
        h1 = (h1 * 5 + 0xE6546B64) & mask
    tail = data[block_end:]
    k1 = 0
    if len(tail) >= 3:
        k1 ^= tail[2] << 16
    if len(tail) >= 2:
        k1 ^= tail[1] << 8
    if len(tail) >= 1:
        k1 ^= tail[0]
        k1 = (k1 * c1) & mask
        k1 = ((k1 << 15) | (k1 >> 17)) & mask
        k1 = (k1 * c2) & mask
        h1 ^= k1
    h1 ^= len(data)
    h1 ^= h1 >> 16
    h1 = (h1 * 0x85EBCA6B) & mask
    h1 ^= h1 >> 13
    h1 = (h1 * 0xC2B2AE35) & mask
    h1 ^= h1 >> 16
    return h1


def bucket(salt: str, key: str, purpose: str, subject_id: str) -> int:
    data = f"{salt}:{key}:{purpose}:{subject_id}".encode("utf-8")
    return murmur3_32(data, 0) % 10000
```

```python
print(bucket("a1b2c3d4e5f60708", "checkout-button-color", "variant", "user-42"))  # 1106
```

The package `mmh3` gives the same result:
`mmh3.hash(data, 0, signed=False) % 10000`. Use `signed=False`; the default result is signed.

## JavaScript and TypeScript

`Math.imul` multiplies two 32-bit integers, and `>>> 0` makes the result unsigned.

```typescript
export function murmur3_32(data: Uint8Array, seed = 0): number {
  const c1 = 0xcc9e2d51;
  const c2 = 0x1b873593;
  let h1 = seed >>> 0;
  const blockEnd = data.length - (data.length % 4);
  for (let i = 0; i < blockEnd; i += 4) {
    let k1 = data[i] | (data[i + 1] << 8) | (data[i + 2] << 16) | (data[i + 3] << 24);
    k1 = Math.imul(k1, c1);
    k1 = (k1 << 15) | (k1 >>> 17);
    k1 = Math.imul(k1, c2);
    h1 ^= k1;
    h1 = (h1 << 13) | (h1 >>> 19);
    h1 = (Math.imul(h1, 5) + 0xe6546b64) | 0;
  }
  let k1 = 0;
  switch (data.length & 3) {
    case 3:
      k1 ^= data[blockEnd + 2] << 16;
    // falls through
    case 2:
      k1 ^= data[blockEnd + 1] << 8;
    // falls through
    case 1:
      k1 ^= data[blockEnd];
      k1 = Math.imul(k1, c1);
      k1 = (k1 << 15) | (k1 >>> 17);
      k1 = Math.imul(k1, c2);
      h1 ^= k1;
  }
  h1 ^= data.length;
  h1 ^= h1 >>> 16;
  h1 = Math.imul(h1, 0x85ebca6b);
  h1 ^= h1 >>> 13;
  h1 = Math.imul(h1, 0xc2b2ae35);
  h1 ^= h1 >>> 16;
  return h1 >>> 0;
}

export function bucket(salt: string, key: string, purpose: string, subjectId: string): number {
  const data = new TextEncoder().encode(`${salt}:${key}:${purpose}:${subjectId}`);
  return murmur3_32(data, 0) % 10000;
}
```

For JavaScript, remove the types (`: Uint8Array`, `: string`, `: number`) and `export` if you do
not use modules. Do not use a MurmurHash3 package before you check it with the test vectors: some
packages hash UTF-16 code units, not UTF-8 bytes, and give other values for `Ölga-ü`.

## Java and Kotlin

Java `int` arithmetic wraps at 32 bits, as the hash needs. `>>>` is the unsigned shift.

```java
import java.nio.charset.StandardCharsets;

public final class Bucket {
    private Bucket() {
    }

    /** MurmurHash3 x86 32-bit. Returns the unsigned result in a long. */
    public static long murmur3_32(byte[] data, int seed) {
        final int c1 = 0xcc9e2d51;
        final int c2 = 0x1b873593;
        int h1 = seed;
        int blockEnd = data.length - (data.length % 4);
        for (int i = 0; i < blockEnd; i += 4) {
            int k1 = (data[i] & 0xff) | ((data[i + 1] & 0xff) << 8)
                    | ((data[i + 2] & 0xff) << 16) | ((data[i + 3] & 0xff) << 24);
            k1 *= c1;
            k1 = Integer.rotateLeft(k1, 15);
            k1 *= c2;
            h1 ^= k1;
            h1 = Integer.rotateLeft(h1, 13);
            h1 = h1 * 5 + 0xe6546b64;
        }
        int k1 = 0;
        switch (data.length & 3) {
            case 3:
                k1 ^= (data[blockEnd + 2] & 0xff) << 16;
                // falls through
            case 2:
                k1 ^= (data[blockEnd + 1] & 0xff) << 8;
                // falls through
            case 1:
                k1 ^= data[blockEnd] & 0xff;
                k1 *= c1;
                k1 = Integer.rotateLeft(k1, 15);
                k1 *= c2;
                h1 ^= k1;
                break;
            default:
                break;
        }
        h1 ^= data.length;
        h1 ^= h1 >>> 16;
        h1 *= 0x85ebca6b;
        h1 ^= h1 >>> 13;
        h1 *= 0xc2b2ae35;
        h1 ^= h1 >>> 16;
        return Integer.toUnsignedLong(h1);
    }

    public static int bucket(String salt, String key, String purpose, String subjectId) {
        byte[] data = (salt + ":" + key + ":" + purpose + ":" + subjectId).getBytes(StandardCharsets.UTF_8);
        return (int) (murmur3_32(data, 0) % 10000);
    }
}
```

Kotlin can call the Java class: `Bucket.bucket(salt, key, "variant", subjectId)`.

With Guava, use `Hashing.murmur3_32_fixed(0)`:
`Integer.toUnsignedLong(Hashing.murmur3_32_fixed(0).hashString(input, UTF_8).asInt()) % 10000`.
Do not use the old `murmur3_32`: it gives wrong values for characters outside the Basic
Multilingual Plane.

## SQL (PostgreSQL)

PostgreSQL has no unsigned 32-bit type, and a `bigint` product of two 32-bit values can overflow.
The helper `experimentkit_mul32` multiplies in two parts.

```sql
-- (a * b) mod 2^32 for a and b from 0 to 2^32 - 1, without a bigint overflow.
CREATE OR REPLACE FUNCTION experimentkit_mul32(a bigint, b bigint)
RETURNS bigint
LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
AS $$
    SELECT (a * (b & 65535) + (((a * (b >> 16)) & 65535) << 16)) & 4294967295;
$$;

-- MurmurHash3 x86 32-bit of a byte string. The result is unsigned (0 to 4294967295).
CREATE OR REPLACE FUNCTION experimentkit_murmur3_32(data bytea, seed bigint DEFAULT 0)
RETURNS bigint
LANGUAGE plpgsql IMMUTABLE STRICT PARALLEL SAFE
AS $$
DECLARE
    c1 CONSTANT bigint := 3432918353;  -- 0xcc9e2d51
    c2 CONSTANT bigint := 461845907;   -- 0x1b873593
    m  CONSTANT bigint := 4294967295;  -- 0xffffffff
    len int := length(data);
    block_end int := len - len % 4;
    h1 bigint := seed & m;
    k1 bigint;
    i int := 0;
BEGIN
    WHILE i < block_end LOOP
        k1 := get_byte(data, i)::bigint
            | (get_byte(data, i + 1)::bigint << 8)
            | (get_byte(data, i + 2)::bigint << 16)
            | (get_byte(data, i + 3)::bigint << 24);
        k1 := experimentkit_mul32(k1, c1);
        k1 := ((k1 << 15) | (k1 >> 17)) & m;
        k1 := experimentkit_mul32(k1, c2);
        h1 := h1 # k1;
        h1 := ((h1 << 13) | (h1 >> 19)) & m;
        h1 := (experimentkit_mul32(h1, 5) + 3864292196) & m;  -- 0xe6546b64
        i := i + 4;
    END LOOP;

    IF len % 4 > 0 THEN
        k1 := 0;
        IF len % 4 = 3 THEN
            k1 := k1 # (get_byte(data, block_end + 2)::bigint << 16);
        END IF;
        IF len % 4 >= 2 THEN
            k1 := k1 # (get_byte(data, block_end + 1)::bigint << 8);
        END IF;
        k1 := k1 # get_byte(data, block_end)::bigint;
        k1 := experimentkit_mul32(k1, c1);
        k1 := ((k1 << 15) | (k1 >> 17)) & m;
        k1 := experimentkit_mul32(k1, c2);
        h1 := h1 # k1;
    END IF;

    h1 := h1 # len;
    h1 := h1 # (h1 >> 16);
    h1 := experimentkit_mul32(h1, 2246822507);  -- 0x85ebca6b
    h1 := h1 # (h1 >> 13);
    h1 := experimentkit_mul32(h1, 3266489909);  -- 0xc2b2ae35
    h1 := h1 # (h1 >> 16);
    RETURN h1;
END;
$$;

-- The bucket of a subject, from 0 to 9999.
CREATE OR REPLACE FUNCTION experimentkit_bucket(salt text, key text, purpose text, subject_id text)
RETURNS int
LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE
AS $$
    SELECT (experimentkit_murmur3_32(convert_to(salt || ':' || key || ':' || purpose || ':' || subject_id, 'UTF8')) % 10000)::int;
$$;
```

```sql
SELECT experimentkit_bucket('a1b2c3d4e5f60708', 'checkout-button-color', 'variant', 'user-42');  -- 1106
```

To find the variant of each user of a table with the experiment tables of the EF Core store:

```sql
WITH e AS (
    SELECT id, key, salt, traffic_bp
    FROM experimentkit_experiments
    WHERE key = 'checkout-button-color'
),
ranges AS (
    SELECT v.experiment_id, v.position, v.key AS variant,
           SUM(v.weight_bp) OVER (PARTITION BY v.experiment_id ORDER BY v.position) AS upper_bound
    FROM experimentkit_variants v
    JOIN e ON e.id = v.experiment_id
)
SELECT u.user_id,
       (SELECT r.variant
        FROM ranges r
        WHERE experimentkit_bucket(e.salt, e.key, 'variant', u.user_id) < r.upper_bound
        ORDER BY r.upper_bound, r.position
        LIMIT 1) AS variant
FROM users u
CROSS JOIN e
WHERE experimentkit_bucket(e.salt, e.key, 'allocation', u.user_id) < e.traffic_bp;
```

`users` is a table of your app. The query does not apply the forced variants, the status or the
targeting. A variant with weight 0 has the same upper bound as the variant before it. The `ORDER BY`
gives the earlier variant, as the library does.

The function runs in PL/pgSQL, so it is slow for millions of rows. For a large table, calculate
the buckets in your data pipeline. ClickHouse has `murmurHash3_32(input) % 10000`; check it with
the test vectors first.
