# Upgrade from 0.x to 1.0

ExperimentKit 1.0.0 is the first stable release. Version 0.4.0 was skipped, so the next version
after 0.3.0 is 1.0.0. This guide lists what to change in your host. The rules that 1.x keeps are in
[ADR-0010](../adr/0010-1x-compatibility-policy.md). The full list of changes is in the
[CHANGELOG](../../CHANGELOG.md).

## Steps

1. Update all ExperimentKit packages to 1.0.0. The add-on packages need the exact version of the
   core package.
2. If you use `ExperimentKit.AdminKit`, update AdminKit to 1.2.0 or later first (see "The AdminKit
   floor").
3. If your code implements `IExperimentManager` (a test double, for example), add
   `RemoveSubjectAsync` (see "The breaking change").
4. Apply the migrations of the new version before the new version of your app starts
   ([Getting started](getting-started.md#apply-the-migrations)). Migrations are forward-only. 1.0.0
   has no schema change since 0.3.0. The upgrade from 0.1.0 is tested on SQLite, PostgreSQL and
   SQL Server.
5. Build with warnings visible. A member that is deprecated gives a compiler warning (`CS0618`) that
   names the replacement. No member of ExperimentKit 1.0.0 is deprecated, and 1.0.0 removes no member.

## The breaking change

`IExperimentManager` has a new member:

```csharp
Task<IReadOnlyList<string>> RemoveSubjectAsync(string subjectId, CancellationToken ct = default);
```

It erases one subject: it removes the subject ID from the forced variants of every experiment, in
every status, and returns the keys of the changed experiments. See
[Privacy and erasure](privacy.md).

- The default `ExperimentManager` of the package already has the member. You do nothing.
- A class of yours that implements `IExperimentManager` must add the member, or the build fails
  with `CS0535`. Throw `NotSupportedException` in a test double that does not need it.
- A custom `IExperimentStore` still compiles. The new default member
  `IExperimentStore.RemoveSubjectAsync` changes one experiment at a time. Override it to make the
  erasure atomic.

ADR-0010 allows this break only at the 1.0.0 boundary. After 1.0.0 a new required member on a
public interface needs a new major version.

## The AdminKit floor

`ExperimentKit.AdminKit` 1.0.0 depends on `AdminKit` `[1.2.0, 2.0.0)`. It was `[1.0.0, 2.0.0)` in
0.3.0 and `[0.4.0, 2.0.0)` in 0.2.2. The module pages use the AdminKit field and alert components
of 1.2.0, so they look more compact than in 0.3.0. A host on AdminKit 1.0 or 1.1 stays on
`ExperimentKit.AdminKit` 0.3.0, or updates AdminKit to 1.2.0 first. A rise of the floor in 1.x needs
a reason (a security advisory, or an API that the package needs), a minor release and a CHANGELOG
entry that says "Requires AdminKit y.z or later".

## What 1.x keeps

These points follow ADR-0010.

- The public API is every entry in `PublicAPI.Shipped.txt`. A minor release only adds to it. A
  removal, a rename or a changed signature waits for 2.0.0.
- A member that 1.x deprecates stays until 2.0.0. Its `[Obsolete]` message says "Removed in 2.0.".
- The assignment and the hash: [Assignment and exposure contract](assignment-contract.md).
- The JSON of the client endpoints and the deduplication key of the exposure.
- The table names `experimentkit_experiments`, `experimentkit_variants` and
  `experimentkit_changes`, the history table `experimentkit_migrations_history`, the module ID
  `experiments` and the permission names of the AdminKit module. A host stores the last two in its
  role data.
- A schema change in 1.x only adds (a table, a nullable column, a column with a default, a
  non-unique index) and ships in a minor release.
- The `### Breaking` entries of the CHANGELOG end with 1.0.0. A minor or patch release has no
  `### Breaking` section.

## Checklist

- [ ] All ExperimentKit packages are 1.0.0.
- [ ] The migrations are applied.
- [ ] AdminKit is 1.2.0 or later, if you use `ExperimentKit.AdminKit`.
- [ ] Each class that implements `IExperimentManager` has `RemoveSubjectAsync`.
- [ ] The build has no `CS0618` warning for ExperimentKit members.
- [ ] Your analysis does not parse the deduplication key. It reads the event fields.
