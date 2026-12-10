# ADR-0004: Pure hash assignment, no stored assignments

Status: ACCEPTED
Date: 2026-12-10

## Context

A subject can keep its variant in two ways:

1. **Pure hash.** The variant is a function of the definition and the subject ID (ADR-0003).
   Nothing is stored.
2. **Sticky (stored) assignment.** The first evaluation stores the variant. Later evaluations read
   it, so a weight or targeting change does not move a subject that already has a variant.

## Options

- **Pure hash only.** No write on the read path, no table that grows with each subject, and no
  personal data in the library. A weight change moves some subjects (ADR-0003). A targeting
  change can remove a subject from the experiment.
- **Sticky only.** Stable when weights change. Each first evaluation writes to the database. The
  table grows with the subjects. Each read needs a lookup. A deletion request of a user must
  delete the rows.
- **Pure hash in v1, optional sticky later.** An optional `IAssignmentStore` can come later. The
  evaluator reads it before the hash and writes it after the hash.

## Decision

Pure hash in v1. Sticky assignment is future work (ADR-0006).

- The usual way to change a split in a running experiment is to change the traffic, which moves
  no one (ADR-0003). A weight change is permitted, and the admin page shows its effect.
- A reshuffle (new salt) is an explicit operation. It is permitted only in `Draft` and `Paused`.
  It increments the experiment `Epoch`, which is part of the exposure deduplication key, so an
  analytics tool keeps the first exposure after the reshuffle.
- The variant keys and their order are fixed after the first start (spec R-13). A change of the
  order moves subjects without a visible reason.

## Consequences

- Evaluation needs no I/O when the cache has a snapshot (ADR-0007).
- The library stores no subject data, only forced variants that an operator adds.
- A team that changes weights often in a running experiment gets moved subjects. The analysis
  must then use the exposure with the variant that the subject saw. Each exposure has the
  variant, so this is possible.
- A later `IAssignmentStore` is an addition, not a break.
