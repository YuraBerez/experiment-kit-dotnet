# ADR-0010: Compatibility policy of 1.x

Status: PROPOSED
Date: 2026-12-29

## Context

ADR-0002 lets a minor version before 1.0 break the API, and `CHANGELOG.md` lists each break. The
0.3.0 entry in `CHANGELOG.md` uses this right: it raises the lower bound of the `AdminKit` range from 0.4.0 to 1.0.0.
After 1.0.0 a host must update a minor or patch version with no code change and no manual step.
This ADR states what 1.x promises. A reviewer can reject a change that breaks the promise.

## Decision

SemVer applies from 1.0.0. All packages keep one version number. `ExperimentKit.AspNetCore` and the
modules need the core package at the exact same version. ADR-0002 stays valid. Its rule "a minor
version can break the API" ends at 1.0.0. A breaking change needs a new major version.

### Public API

The public API is every public type and member in the `PublicAPI.Shipped.txt` file of each package. It also
includes these frozen identifiers, which `PublicAPI.Shipped.txt` does not list: the values of the `const`
fields of `ExperimentKit.AdminKit` (the module ID `experiments` and the permission names in
`ExperimentsPermissions`). A host stores them in its role data, so they are never renamed in 1.x
(the rule of AdminKit ADR-0020). The module ID stays out of the reserved `adminkit` prefix of that ADR. A test pins the values.

- A minor release only adds to the public API.
- A removed or renamed type or member is breaking.
- A changed signature is breaking. This includes a type, nullability, parameter order and default value.
- A new required parameter is breaking. Add an overload instead.
- A new required member on a public interface or abstract class is breaking.
- A changed behavior that a guide or the spec states is breaking.
- A new capability uses an optional interface, a default interface method with a correct default, or a new overload or type.
- A default interface method has a test of its default.
- A new member of an enum that a host can `switch` on is breaking. The XML documentation of each public enum says "More values can be added in a minor release". The code that reads such an enum has a default branch.
- The hash contract of ADR-0003 needs a new major version to change. It is the hash input string (`salt:key:purpose:subjectId`), the seed, `mod 10000`, the cumulative ranges of the weights, the two purposes (`allocation` and `variant`) and the test vectors. A change of one of them moves subjects between variants, so it is breaking.
- Markup, CSS, page layout, MudBlazor types, internal types and the text of log and UI messages are not public API.
- Package validation compares each package with the last release and fails the pack on a break. `Directory.Build.props` sets `PackageValidationBaselineVersion` to the latest version on nuget.org (0.2.2 now; 0.3.0 once it is published). The release PR moves it to the new version after each release. At 1.0.0 the property is removed for the build of 1.0.0, because a 0.x baseline fails on the 0.x removals and the AdminKit floor rise by design. It is set to 1.0.0 right after the release, so 1.0.1 and later builds compare with 1.0.0.

### Wire and storage contracts

These contracts are public API too.

- **Assignment stability.** A subject gets the same variant in every 1.x version for the same definition, salt, epoch and subject ID.
- **Client endpoints.** The JSON of `assignments` and `assignments/{key}` keeps its field names, types and meaning. A new field is allowed. The golden files in `tests/ExperimentKit.AspNetCore.Tests/Golden/` fail on a change. They cover the list, and the single result for a subject in the experiment, a forced subject and a subject that is not targeted. Another response is covered by the field-level tests only.
- **Exposure event.** `ExposureEvent` keeps its members. `DeduplicationKey` keeps the format `key:epoch:variantKey:subjectId` (spec R-39). A change moves analytics data.
- **EF Core schema.** A minor release only adds: a table, a nullable column, a column with a default value, or a non-unique index. A unique index is breaking, because it fails on data that a host already has.
- A rename, a drop, a type change or a narrower column is breaking. So is a new column that the host must fill.
- The table names `experimentkit_experiments`, `experimentkit_variants` and `experimentkit_changes`, and the history table `experimentkit_migrations_history`, do not change.
- A migration is forward-only. A schema change ships in a minor release, never in a patch release.
- A change that needs a step of the host is breaking. A value converter and a host migration are such steps.
- All provider packages get the same schema change in the same release.

### What a minor release can change

- Add a type, a member, an overload, an option with a default value that keeps the old behavior, an endpoint, a JSON field, a table, a nullable column or a non-unique index.
- Fix a defect. A fix that changes a documented behavior is breaking, so wait for 2.0.0 or add an option that is off by default.
- Raise a dependency floor only as the next section allows.

A patch release has fixes only. It adds no public API, no schema change and no floor rise.

### Dependency ranges

- Each range has the form `[x.y.z, (x+1).0.0)`. The upper bound is the next major version.
- `ExperimentKit.AdminKit` references `AdminKit` `[1.0.0, 2.0.0)`. The EF Core packages stay on one major version of EF Core for each target framework.
- The floor can rise only in a minor release. A patch release never raises it, without an exception.
- A rise needs a reason. The reason is a security advisory, or an API that the package needs from the new floor.
- A rise needs an amendment to ADR-0001, and a `### Changed` entry in `CHANGELOG.md` that says "Requires X y.z or later".
- If a rise is needed for a security advisory, it ships in the next minor release. It does not ship in a patch release. The `### Changed` entry names the advisory.
- A new major version of a dependency needs a new major version of the package, unless the API that the package uses does not change.
- The `adminkit-compat` job runs a fixed list of AdminKit versions: the floor and the newest minor version at the time. The pull request that updates the list is part of the first release after a new AdminKit minor version. A comment in `ci.yml` says so. A script that checks the list against the NuGet index is tracked in #37.
- A new package dependency needs an ADR (ADR-0001).

### Deprecation

- Mark a member `[Obsolete("Use X. Removed in 2.0.")]`. The message names the replacement and the major version that removes it. The warning is not an error in 1.x.
- A deprecated member stays for at least one minor release. It is removed only in the next major release.
- A deprecated member keeps its behavior and its tests.
- A schema element is deprecated in the documentation. It is not removed before 2.0.0.

### The 1.0.0 boundary

- A member that 0.x deprecated can be removed at 1.0.0. It does not have to wait for 2.0.0. The 1.0.0 entry in `CHANGELOG.md` lists each such removal.
- The `[Obsolete]` message of a member that 1.0.0 removes says "Removed in 1.0.". A member that 1.x deprecates says "Removed in 2.0.".
- At 1.0.0 the `PublicAPI.Unshipped.txt` content moves to `PublicAPI.Shipped.txt`. From then on, an entry in `Shipped` is not removed in 1.x.
- The 0.x break list in `CHANGELOG.md` ends with 1.0.0. No later entry under `### Breaking` appears before 2.0.0.

### CHANGELOG markers

- Use these headings under a version: `### Added`, `### Changed`, `### Deprecated`, `### Fixed`, `### Breaking`.
- `### Breaking` is only for a major release. A 1.x release has no `### Breaking` section.
- A release with a schema change names the new tables or columns under `### Changed`.
- A deprecation is under `### Deprecated` in the release that adds it. The removal is under `### Breaking` of the major release.
- A floor rise says "Requires X y.z or later" under `### Changed`.
- Each entry under `### Added`, `### Changed`, `### Deprecated` or `### Fixed` of a 1.x release ends with a statement about the public API (for example "The public API does not change."). An entry that adds API names it under `### Added`.

### Review rule

A pull request that changes the public API, a wire or storage contract, or a dependency range names the rule of this ADR that it follows. `CONTRIBUTING.md` and `README.md` link this ADR.

## Consequences

- A host on 1.x updates a minor or patch version with no source change. It applies the migrations.
- A new store member needs an optional interface, so the code has one more run-time check.
- Breaking changes collect for 2.0.0. `[Obsolete]` and `CHANGELOG.md` track them.
- The 0.x history stays as written. The 0.3.0 floor rise to AdminKit 1.0.0 is a 0.x break that ADR-0002 allowed. The 0.2.2 range widening to `[0.4.0, 2.0.0)` adds support only. Neither contradicts this policy.
- The golden JSON files, the shipped API files, the pin test of the frozen identifiers, package validation, the golden file of the assignments (`tests/ExperimentKit.Testing/Golden/assignments.tsv`, with its SHA-256 pinned), the schema snapshot of each provider (`tests/ExperimentKit.EntityFrameworkCore.Contract.Tests/Schema/`), the exposure key format test, the enum documentation check, the test of the default members and the test doubles of the host interfaces, and the CHANGELOG check are the tests of this policy. The AdminKit matrix check and the package validation change at 1.0.0 do not exist yet. Issue #37 tracks them as 1.0.0 tasks. The schema check does not yet compare the last release with an upgrade test, and the snapshot is the reviewed copy, not a copy of the last release.
