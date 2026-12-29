# Upgrade from 0.x to 1.0

> **Status: skeleton.** ExperimentKit 1.0 is not released. This guide says what 1.0 means, from
> [ADR-0010](../adr/0010-1x-compatibility-policy.md), and what is not decided yet. The 1.0
> release adds the final list of changes to it. ADR-0010 has the status PROPOSED, so a rule below
> can still change.

## What to do now

Update to 0.3.0 now. The step to 1.0 is then small.

1. Update all ExperimentKit packages to the same version. The add-on packages need the exact
   version of the core package.
2. Apply the migrations of the new version before the new version of your app starts
   ([Getting started](getting-started.md#apply-the-migrations)). Migrations are forward-only. The
   upgrade from 0.1.0 is tested on SQLite, PostgreSQL and SQL Server.
3. If you use `ExperimentKit.AdminKit`, update AdminKit to 1.0.0 or later first (see "The AdminKit
   floor").
4. Build with warnings visible. A member that is deprecated in 0.x gives a compiler warning
   (`CS0618`) that names the replacement. Fix each one. Today no member of ExperimentKit is
   deprecated.
5. Read the `### Breaking` entries of the [CHANGELOG](../../CHANGELOG.md) for each version
   between yours and 0.3.0.

## What 1.0 will mean

These points follow the section "The 1.0.0 boundary" of ADR-0010.

### Deprecated members are removed

A member that 0.x deprecated can be removed at 1.0.0. It does not wait for 2.0.0. The 1.0.0
entry of the CHANGELOG lists each removal, and the `[Obsolete]` message of such a member says
"Removed in 1.0.". After 1.0.0 the message of a new deprecation says "Removed in 2.0.".

Today there is nothing to fix: no public member is marked `[Obsolete]` in 0.3.0. A member that
a later 0.x release deprecates appears in the CHANGELOG under `### Deprecated`.

### Unshipped becomes Shipped

At 1.0.0 the content of `PublicAPI.Unshipped.txt` moves to `PublicAPI.Shipped.txt` in each
package. From then on, an entry in `Shipped` is not removed in 1.x. You do nothing for this. The
`Unshipped` files of 0.3.0 are empty, so the public API of 1.0.0 is planned to be the public API of
0.3.0, less the removals above. This is not final until the 1.0.0 entry of the CHANGELOG exists.

### The AdminKit floor

`ExperimentKit.AdminKit` 0.3.0 depends on `AdminKit` `[1.0.0, 2.0.0)`. It was `[0.4.0, 2.0.0)` in
0.2.2. A host on AdminKit 0.4 to 0.6 stays on `ExperimentKit.AdminKit` 0.2.2, or updates AdminKit
to 1.0.0 first. Version 1.0.0 of ExperimentKit keeps this range. A rise of the floor in 1.x needs a
reason (a security advisory, or an API that the package needs), a minor release and a CHANGELOG
entry that says "Requires AdminKit y.z or later".

### The 0.x break list ends

The `### Breaking` entries end with 1.0.0. From 1.0.0 a minor or patch release has no
`### Breaking` section. A break waits for 2.0.0.

### Contracts that 1.x keeps

- The assignment and the hash: [Assignment and exposure contract](assignment-contract.md).
- The JSON of the client endpoints and the deduplication key of the exposure.
- The table names `experimentkit_experiments`, `experimentkit_variants` and
  `experimentkit_changes`, the history table `experimentkit_migrations_history`, the module ID
  `experiments` and the permission names of the AdminKit module. A host stores the last two in its
  role data.
- A schema change in 1.x only adds (a table, a nullable column, a column with a default, a
  non-unique index) and ships in a minor release.

## What is not decided yet

- **The list of removals.** No deprecation exists today. The owner can still decide to deprecate
  or rename a member before 1.0. If this happens, it appears in a 0.x release first, with a
  CHANGELOG entry, and the host gets a warning before 1.0.
- **The release date and the final 1.0.0 change list.** They are part of the 1.0 release plan.
- **Checks that are not in the CI yet.** ADR-0010 names tests that do not exist yet: the schema
  check, the test of the exposure key format, the test double of a host interface, the enum
  documentation check, the CHANGELOG check and the AdminKit matrix check. They are 1.0 tasks.
  Until they exist, a reviewer enforces these rules by hand.
- **The package validation baseline.** The build of 1.0.0 has no baseline, because a 0.x baseline
  fails on the removals and the AdminKit floor rise. After 1.0.0 the baseline is 1.0.0. This does
  not change how a host upgrades.
- **The status of ADR-0010.** It is PROPOSED. It becomes ACCEPTED before 1.0.

## Checklist

- [ ] All ExperimentKit packages have the same version.
- [ ] The migrations are applied.
- [ ] AdminKit is 1.0.0 or later, if you use `ExperimentKit.AdminKit`.
- [ ] The build has no `CS0618` warning for ExperimentKit members.
- [ ] Your analysis does not parse the deduplication key. It reads the event fields.
