# Guides

The guides tell you how to use ExperimentKit in your app. For a short example, start with the
quick start in the [README](../../README.md).

| Guide | Read it to |
|---|---|
| [Getting started](getting-started.md) | Register ExperimentKit, define an experiment, read the variant and log the exposure in 10 minutes; then choose a store, apply the migrations, see all options |
| [Assignment and exposure contract](assignment-contract.md) | Know what is stable: the hash, the assignment JSON, the exposure event and the deduplication key |
| [Experiments](experiments.md) | Define variants, weights, traffic and targeting; use forced variants; change, reshuffle and stop an experiment |
| [Client integration](client-integration.md) | Call `GET /experiments/assignments`, use the `ETag`, send exposures to an analytics tool (web, iOS, Flutter examples) |
| [Server evaluation](server-evaluation.md) | Evaluate in server code, use a server exposure sink, know the cache delay, push a change to servers and devices |
| [Anonymous users](anonymous-users.md) | Run experiments before sign-in, with a subject ID that the client cannot choose |
| [AdminKit module](adminkit-module.md) | Add the Experiments module to an AdminKit admin panel: pages, permissions, user tab, audit |
| [Privacy and erasure](privacy.md) | Know what is stored for a subject, erase one subject with `RemoveSubjectAsync`, and see what your host must erase |
| [Bucketing outside .NET](bucketing-outside-dotnet.md) | Calculate a bucket in Python, JavaScript, Java or PostgreSQL, with test vectors |
| [Upgrade to 1.0](upgrade-to-1.0.md) | Move from 0.x to 1.0: the breaking change and a checklist |
| [Troubleshooting](troubleshooting.md) | Find the cause of a missing assignment, a stale change, a sample-ratio mismatch and other problems |

The design of the library is in [spec.md](../spec.md), [architecture.md](../architecture.md) and
the [ADRs](../adr/README.md).
