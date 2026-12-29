# Privacy and erasure

This guide says what ExperimentKit stores for a subject, how to erase one subject, and what your
host must do for the data that the library does not own.

A subject is a user or a device. Its subject ID is the string that you give to the library, for
example `user-42`. ExperimentKit does not know who the subject is.

## What the library stores for a subject

| Place | What it holds | Subject data? |
|---|---|---|
| Table `experimentkit_experiments`, column `forced_variants` (JSON) | A map of subject ID to variant key, for each experiment that has a forced variant | Yes: the subject ID |
| Table `experimentkit_variants`, `experimentkit_changes`, targeting rules | Definitions, weights, targeting rules, a change counter | Not by design. A rule holds attribute names and values to compare with, not the attributes of a subject. But an operator can type a subject ID into a rule (see "Other places where a subject ID can appear") |
| The assignment | The result of a hash of the salt, the key and the subject ID (ADR-0003) | No. The library computes it at each request and stores nothing |
| Subject attributes (`country`, `appVersion`, ...) | They live in the memory of one request, for the targeting check | No. They are never stored or logged |
| Snapshot cache of the evaluator | The experiments, with their forced variants | Yes, in memory only. It follows the store |
| Deduplication cache of the exposure sink (`AddExposureDeduplication`) | The deduplication keys `key:epoch:variantKey:subjectId` of the last window, in memory of one process | Yes, in memory only. It is bounded by the window and the capacity, and it is empty after a restart |
| Logs and metrics of the library | Experiment keys, versions, status, counts. No subject ID, no attribute | No |

Only the forced variants make a subject ID persistent in the store through the library itself.
A host that sets no forced variant for a subject, and whose operators type no subject ID in a
rule, a description or a reason, has no data of that subject in the ExperimentKit tables.

### Other places where a subject ID can appear

`RemoveSubjectAsync` clears the forced variants only. A subject ID can also be in text that an
operator wrote. The library does not scan this text and does not change it. This content is
written by an admin, and an erasure must not edit it without the intent of that admin.

| Place | Example | What you do |
|---|---|---|
| A targeting rule: an `is one of` list on an attribute such as `userId` | `userId is one of [user-42, user-77]` | Edit the rule of the experiment (admin panel or `UpdateAsync`) and remove the ID. Prefer a non-personal attribute, such as a plan or a country, in a rule |
| The name or the description of an experiment | "Test for user-42" | Edit the experiment |
| The reason of an audit entry (free text) | "Requested by user-42" | See the audit routes below |
| The `before` and `after` values of the audit entries of forced variants | `UserId` | See the audit routes below |

Search these places in your erasure job. A rule or a description is part of an experiment that
can be running, so a person must decide how to change it.

## What the library hands to your code

These are your data after the library calls your code. The library does not store them.

- **Exposure events.** `IExposureSink.OnExposureAsync` gets an `ExposureEvent` with the subject ID
  and the deduplication key. What your sink stores (an analytics tool, a log, a queue) is yours.
- **The changed hook.** `IAssignmentsChangedNotifier` gets the subject ID of a forced-variant change.
- **Subject attributes.** `EnrichSubject`, `ISubjectResolver` and `ResolveSubjectAsync` run your code.
  Give the library only the attributes that your targeting rules need.

## Erase one subject

Call `IExperimentManager.RemoveSubjectAsync`:

```csharp
IReadOnlyList<string> changed = await manager.RemoveSubjectAsync("user-42", ct);
```

- It removes the forced variant of the subject from every experiment, in every status. It does not
  change targeting rules, names, descriptions or audit reasons (see "Other places where a subject ID can appear"). This
  includes a stopped experiment, which the other forced-variant methods do not change.
- The built-in stores do it in one transaction (EF Core) or under one lock (in memory). All
  experiments change, or none does. A custom store that does not override
  `IExperimentStore.RemoveSubjectAsync` changes one experiment at a time (see its remarks). If that
  store fails after it changed some experiments, the call throws `SubjectRemovalIncompleteException`.
  The manager has already done the log, the snapshot refresh and the hook for the experiments in
  its `ChangedKeys`. Call again to finish.
- Each changed experiment gets the next version and a new `UpdatedAt`. The snapshot of the process
  refreshes before the call returns, and `IAssignmentsChangedNotifier` gets one `ForcedVariantChanged`
  event for each changed experiment. Other servers see the change at their next change check
  ([Server evaluation](server-evaluation.md#refresh-other-servers-at-once)).
- It takes no expected version, so an operator who saves an experiment at the same time cannot
  make the erasure fail.
- It is idempotent. A second call, or a call for a subject without data, returns an empty list.
- It returns the keys of the changed experiments, so your erasure log can show what the call did
  without the subject ID.
- The subject can still get a variant by the hash, because the assignment holds no data. The
  variant it gets is the same as before for the same definition. If the subject must not be in
  the experiment at all, the host stops sending that subject to the library.

### Run it from your erasure job

```csharp
app.MapDelete("/internal/users/{id}", async (string id, IExperimentManager experiments, CancellationToken ct) =>
{
    await experiments.RemoveSubjectAsync(id, ct);
    // ... your other stores
    return Results.NoContent();
}).RequireAuthorization("erasure");
```

`RemoveSubjectAsync` does no permission check. It is an API of your code, like the other methods
of `IExperimentManager`. The AdminKit module has no page for it, so an operator cannot call it
from the admin panel. Protect the code path that calls it.

## What the host owns

| Data | Why the library cannot erase it | What you do |
|---|---|---|
| Exposure events in your sink or analytics tool | The library only calls your sink | Delete by subject ID in that tool, in the same erasure job. If the tool cannot delete, send a hash of the ID, or send no ID, from your sink |
| The deduplication cache | It is in memory | Nothing. It expires with its window and is empty after a restart |
| AdminKit audit entries | See below | See below |
| Backups and replicas of the experiment tables | They are outside the library | Apply your backup retention. A restored backup brings the old forced variants back, so run the erasure job again after a restore |
| Your application logs | The library logs no subject ID. Your sink and your notifier can | Check what they write |

### Audit entries of the AdminKit module

When an operator sets or removes a forced variant in the admin panel, the module writes an audit
entry through AdminKit. The entry has the target (the experiment key), the subject ID as `UserId`
in the `before` and `after` values, the reason that the operator typed, and the actor. The
other module actions (edit, start, stop, reshuffle, delete a draft) write no subject ID. A reason
is free text that an operator types, so it can also hold personal data.

ExperimentKit does not change or delete audit entries. The audit table belongs to AdminKit and to
your host. AdminKit keeps it append-only: the runtime role cannot change a row, and a row younger
than the minimum age cannot be deleted. AdminKit deletes by age with its retention job
(`Audit.RetentionDays`), not by subject. Follow the AdminKit documentation for the audit table and
its retention. For an erasure request, use one of these routes:

1. **Retention (default).** Set `Audit.RetentionDays` of the AdminKit options to the period that your privacy policy
   states. The entries with the subject ID go when they reach that age. State this period in your
   answer to the subject.
2. **A host procedure for an exact request.** A person with the database owner rights removes or
   redacts the entries of that subject (a query on `target_type` and the `before` and `after`
   JSON). Write that action in your own record. This is a manual step of your host. ExperimentKit
   and AdminKit give no API for it, and the append-only guard of AdminKit is made to block it.
3. **Avoid the entry.** Use a pseudonymous subject ID for forced variants, such as an ID that
   you can map back only in a table that you can erase. Then an audit entry holds only a pseudonym.

Use the third route for staff and test accounts, which are the usual forced variants.

## Checklist for a host

1. Call `RemoveSubjectAsync` in your account-deletion and erasure job, and check the targeting rules, the
   descriptions and the audit reasons for the subject ID.
2. Delete the subject in the analytics tool that your exposure sink feeds.
3. Set the audit retention of AdminKit, and write it in your privacy notice.
4. Do not put personal data in the reason of an audit entry (tell your operators).
5. Give targeting rules only the attributes that they need. Use a coarse value, such as a country
   or an app version, not an address or an e-mail.
6. After a restore from a backup, run the erasure jobs again.
