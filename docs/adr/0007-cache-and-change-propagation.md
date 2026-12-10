# ADR-0007: Snapshot cache with change-token checks

Status: ACCEPTED
Date: 2026-12-10

## Context

Evaluation runs on many requests. It must be fast and must not fail when the database fails. An
operator change must reach all processes soon, without a deploy and without a message broker.

## Options

1. **Read the store on each evaluation.** Always current, but one query for each request, and
   the store failure breaks the request.
2. **Cache with a fixed time to live.** Simple. Each process loads all experiments at each
   expiry, also when nothing changed.
3. **Snapshot with a change-token check.** The process keeps one immutable snapshot. After an
   interval, one background check reads a cheap change token. Only a new token loads the
   experiments again.
4. **Push (a broker, `LISTEN/NOTIFY`).** Fastest. It needs infrastructure or a provider-specific
   feature.

## Decision

Option 3, with a local invalidation after a write through `IExperimentManager`.

- The check interval is `ChangeCheckInterval` (default 10 s, minimum 1 s).
- The evaluation never waits for a check. It uses the current snapshot (stale while the check
  runs). Only the first load waits.
- One check runs at a time in a process (single flight).
- When a check or load fails, the old snapshot stays, and the failure is logged.
- A write through `IExperimentManager` refreshes the snapshot of its own process before it returns, and ignores the interval (amendment 2026-12-10, below).
- The EF Core change token comes from one aggregate query over the experiment table (row count,
  sum of `Version`, latest `UpdatedAt`). Each write changes `Version`, so the token changes.

## Consequences

- No database access on the request path after the first load.
- A change reaches other processes in the check interval plus the load time.
- A push notifier can come later as an optional interface that calls the same invalidation.

## Amendment 2026-12-10: immediate apply

Context: an operator changes a forced variant or presses "Apply now" and expects the client to
see it soon. Option 4 (push) is still out of scope.

Decision (the model stays option 3; the changes are small):

- `ExperimentSnapshotCache` has a refresh that ignores `ChangeCheckInterval`. It keeps the single
  flight rule: a refresh that comes while a check runs waits for it and then runs one more check,
  so a write that came after the running check started is not missed. It is public as
  `IExperimentSnapshotRefresher.RefreshAsync` (spec R-52c).
- The manager awaits this refresh after each commit (spec R-45). If it fails, the write stays
  successful, and the cache marks the snapshot as due, so the next evaluation starts a check at
  once.
- "Apply now" is a write that increments `Version` without other changes (spec R-52a). It uses
  the same change token as all other writes, so no new storage and no new token are needed. It
  does not speed up other processes. Its purpose is the `AppliedNow` hook call, so a host
  broadcast can start `RefreshAsync` on all servers. The AdminKit module shows it only when a
  notifier is registered.
- Other processes keep the interval check. The delay bound is `ChangeCheckInterval` + `g1` + load
  + `g2` (spec R-52b): `g1` and `g2` are the waits for an evaluation that starts the check and for
  one that follows the load. A host that needs less calls `RefreshAsync` from its own broadcast, or sets a
  smaller interval (minimum 1 s).
- `IAssignmentsChangedNotifier` is the optional hook for a push (spec R-52d). It runs in the writer
  process only, so a host that sends a push sends it once for each change, not once for each
  server.

Consequences: one more public interface and one more optional hook. The request path still reads
no store. The guarantee of R-52b is for a process that has traffic; an idle process checks at its
next evaluation.
