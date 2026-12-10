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
- The EF Core change token comes from one aggregate query over the experiment table (row count,
  sum of `Version`, latest `UpdatedAt`). Each write changes `Version`, so the token changes.

## Consequences

- No database access on the request path after the first load.
- A change reaches other processes in the check interval plus the load time.
- A push notifier can come later as an optional interface that calls the same invalidation.
