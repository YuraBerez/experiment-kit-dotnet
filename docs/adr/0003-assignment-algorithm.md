# ADR-0003: Assignment by SHA-256 buckets

Status: PROPOSED
Date: 2026-12-10

## Context

A subject must get the same variant on each request, in each process, on each platform and in
each library version. The split must be uniform. A traffic change must not move the subjects
that stay in the experiment to another variant. Analysts must be able to calculate the bucket
again outside of .NET, for example in SQL, to check an analysis.

## Options

1. **MurmurHash3 (32-bit)**, as some experiment platforms use. It is fast. It is not in the .NET
   base library, so we must write and keep our own code. Few SQL engines have it.
2. **xxHash64** through `System.IO.Hashing`. It is fast. It adds a package dependency
   (ADR-0001), and few SQL engines have it.
3. **FNV-1a (32-bit)**. It is simple, but its distribution on short, similar keys
   (`user-1`, `user-2`) is weaker.
4. **SHA-256** from the base library. It is slower (approximately 0.3 µs for a short input),
   but this is small next to a request. It is in every language and in most SQL engines.

## Decision

Option 4.

- `bucket(purpose) = ToUInt64BigEndian(SHA256(UTF8(salt + ":" + key + ":" + purpose + ":" + subjectId))[0..8]) mod 10000`.
- Two purposes, with independent hashes:
  - `allocation`: the subject is in the traffic when `bucket < TrafficBasisPoints`.
  - `variant`: the subject gets the first variant, in definition order, where `bucket` is less
    than the sum of the weights up to and including that variant.
- The key and the salt cannot have `:` (their patterns do not permit it). So the input is not
  ambiguous, and the subject ID can have any character.
- The subject ID is used byte for byte (UTF-8), with no normalization.
- The bias of `mod 10000` on a 64-bit value is less than 10⁻¹⁵. It is ignored.
- The spec ([R-20](../spec.md#43-assignment)) has test vectors. All target frameworks and all
  operating systems must give them.

## Consequences

- No dependency, and the same result in every language and SQL engine that has SHA-256.
- The traffic and the variant are independent. A traffic increase adds subjects and moves no
  one. A traffic decrease removes subjects and moves no one to another variant.
- With cumulative ranges, a weight change moves only the subjects in the part of the range that
  changes owner. For two variants this is the minimum number of moves. For three or more
  variants, a change of an early weight can move subjects of later variants. The admin page
  shows the moved part before the save (spec R-64).
- The salt and the key are in the hash, so two experiments do not give correlated variants.
- The hash is a contract (ADR-0002). A change to it needs a new major version.
