# ADR-0006: Scope of v1 and future work

Status: ACCEPTED
Date: 2026-12-10

## Context

An experiment platform can be very large. v1 must be small, correct and useful.

## Decision

v1 has: definitions with variants and weights, status and lifecycle, hash assignment, traffic,
targeting, forced variants, evaluation (one experiment and all experiments), an exposure hook,
management, a snapshot cache, ASP.NET Core endpoints, EF Core storage for three providers and an
AdminKit module.

These items are not in v1. Each is a future addition that does not break the v1 API:

| Item | Why not in v1 | Possible design later |
|---|---|---|
| Statistics engine (significance, confidence intervals, sample ratio checks) | The analytics tool of the host has the metric events. The library has only exposures. | A separate package that reads an export. |
| Mutual exclusion layers | Few concurrent experiments at the start. Independent hashes (ADR-0003) give no correlation. | A layer with a salt and bucket ranges for each experiment. An experiment then uses its range of the layer bucket. |
| Holdouts | Need layers first. | A global holdout range in a layer that no experiment uses. |
| Sticky (stored) assignments | See ADR-0004. | An optional `IAssignmentStore`. |
| Multi-armed bandits, automatic weight changes | Need results in the library. | After a statistics package. |
| Scheduled start and stop | A host can call the manager from a job. | `StartAt`/`StopAt` fields and a background check. |
| Feature flags | Another product. | Not planned. |
| Client SDKs (mobile, web) | The client uses the endpoints. | Thin clients that call the endpoints. |
| Winner rollout after the stop | A host can ship the winner in code. In v1 a stopped experiment gives no variant, and its key cannot be used again. | A `Concluded` state that gives one variant to all subjects. |
| Request overrides for QA (header or query) | Forced variants cover QA; an override in production is a risk. | An option that is off by default and on only in development. |

## Consequences

- v1 ships sooner, with a small public API.
- A team that needs layers or holdouts must wait or manage it in the host.
