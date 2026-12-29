# Security and privacy review before 1.0

Date: 2026-12-29. Scope: the targeting attributes, the exposure events, the forced variants, the
preview and the AdminKit module of ExperimentKit 0.3.0 plus this change. File references are to
the tree of this change.

## Verdicts

| # | Question | Verdict | Evidence |
|---|---|---|---|
| 1 | Does each module read and write re-check its permission? | Sound | Each method of the services calls `EnsurePermissionAsync` first, before it reads or writes. Reads: `Internal/ExperimentReadService.cs` lines 21, 27, 33, 41, 52 (`experiments.read`). Edit and lifecycle writes: `Internal/ExperimentAdminService.cs` lines 51 and 67. Forced variants: `Internal/ForcedVariantService.cs` lines 31 and 47. The pages call these services, so a page that is open in a stale session still fails when the role changes |
| 2 | Are the powerful permissions sensitive and off by default? | Sound | `experiments.forced` and `experiments.lifecycle` are added with `sensitive: true` and `AdminBuiltInRoles.None`, so no built-in role has them: `Internal/ExperimentsModule.cs` lines 25 and 26. `experiments.read` goes to Admin and Manager, `experiments.edit` to Admin only (lines 23 and 24). A test pins the names (ADR-0010) |
| 3 | Does the client choose its own subject? | No | The default resolver reads `sub`, or else `NameIdentifier`, from the claims of an authenticated user: `ClaimsSubjectResolver.cs` lines 32 to 43. An anonymous request has no subject. The three client endpoints use the resolver only: `Internal/ExperimentEndpoints.cs` lines 15, 34 and 57, and `ResolveAsync` at line 106. No endpoint reads a subject ID from the query, the route or the body. The exposure endpoint checks that the variant in the body is the assigned variant (line 66) |
| 4 | Can preview or forced variants read the data of other subjects? | No | Preview calls the assigner with an ID that the operator types. The result is a pure function of the definition and that ID (`Management/ExperimentManager.cs`, `Preview`). It reads no stored data of the subject, because none is stored. It needs `experiments.read`. The user tab (`ExperimentReadService.PreviewUserAsync`) shows the assignments of one AdminKit user for operators who may read users. A forced variant adds a map entry and reads nothing |
| 5 | Do the audit entries leak more than needed? | One known item, documented | The forced-variant entries carry the subject ID as `UserId` in `before` and `after` (`Internal/ForcedVariantService.cs` lines 36 and 51). The other module entries carry the experiment key, the status and the version only (`Internal/ExperimentAdminService.cs` lines 52 to 72). The reason is free text. See "Audit and erasure" below |
| 6 | Do the logs or metrics carry a subject ID or an attribute? | No | `Diagnostics/Log.cs` and the `LoggerMessage` methods of `Management/ExperimentManager.cs` log experiment keys, versions, status and counts. `Diagnostics/ExperimentKitMetrics.cs` tags are the experiment key, the reason and the variant. No log or metric has a subject field |
| 7 | Are the subject attributes stored? | No | The attributes are in `ExperimentSubject.Attributes` (`Model/ExperimentSubject.cs`) for one evaluation. Neither store has a column for them. The targeting rules hold the compare values only (`experimentkit_experiments.targeting`) |
| 8 | Which table holds a subject ID? | One column by design | `experimentkit_experiments.forced_variants` (JSON). The migrations of the three providers create no other column that is made to hold a subject ID. An operator can still type an ID in an `is one of` list of a targeting rule, in a name or a description, or in an audit reason. `RemoveSubjectAsync` does not change this admin-written text (see the guide). The assignment is a hash (ADR-0003, ADR-0004), so the store has nothing for an assigned subject |
| 9 | Is there a way to erase one subject? | Gap found, fixed here for forced variants | Before this change only `RemoveForcedVariantAsync` existed. It works for one experiment at a time, needs the version, and refuses a stopped experiment. `IExperimentManager.RemoveSubjectAsync` closes the gap before 1.0, because a new member on the interface after 1.0 is a breaking change (ADR-0010) |

## The fix

Scope: `RemoveSubjectAsync` clears the forced variants only. A subject ID in a targeting rule, a name, a description or an audit reason is admin-written content. The host edits it (see the guide). This is on purpose.

- `IExperimentManager.RemoveSubjectAsync(subjectId)`: removes the subject from every experiment in
  one call, in every status, with no expected version. It is idempotent and returns the keys that
  changed.
- `IExperimentStore.RemoveSubjectAsync(subjectId, now)`: a default interface member, so a custom
  store still compiles (ADR-0010). The in-memory store and the EF Core store override it. The
  override is atomic: one lock for the in-memory store, one transaction with the writer lock for
  EF Core (ADR-0009). The default changes one experiment at a time and retries a version conflict. If it fails after it changed some experiments, it throws `SubjectRemovalIncompleteException`, and the manager still does the side effects for the changed ones.
- Tests: the shared store suite (`S-PRIV-1`, `S-PRIV-2`) runs on the in-memory store, on SQLite,
  on PostgreSQL and on SQL Server, and on a store that uses the default member (`S-PRIV-4`). The
  manager tests are `S-PRIV-2` and `S-PRIV-3`.

## Audit and erasure

ExperimentKit writes its audit entries through AdminKit. AdminKit keeps the audit table
append-only, and deletes only by age. So ExperimentKit cannot erase the entries of one subject,
and it must not build a cross-package erasure. The route for the host is in
[Privacy and erasure](guides/privacy.md#audit-entries-of-the-adminkit-module): set the retention,
or run an owner-level procedure for an exact request, or use a pseudonymous subject ID for forced
variants.

## What the host owns

The exposure events that the host sink stores, the deduplication cache in memory, backups, and the
logs of the host code. See [Privacy and erasure](guides/privacy.md#what-the-host-owns).

## Open items

None for 1.0. A page or a button in the admin panel for `RemoveSubjectAsync` is not planned,
because an erasure is a job of the host and not a task of an operator. It can be added in a minor
release without a breaking change.
