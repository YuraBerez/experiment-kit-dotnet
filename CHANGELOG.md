# Changelog

All notable changes are listed here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added

- Spec: forced variants from the user page of the AdminKit module, Apply now, the assignments
  tag (`ETag`, `304`), refresh on demand and the changed hook (requirements R-31a, R-45, R-46b,
  R-52a to R-52d, R-55a, R-55b, R-61a to R-61d).
- Repository scaffold: build settings, analyzers, public API tracking, CI (lint, test, content
  check, security, CodeQL), release workflow and Dependabot.
- v1 specification, architecture, ADRs 0001 to 0007 and the v1 plan. Assignment uses
  MurmurHash3 x86 32-bit buckets; the client sends exposures to the analytics tool; the
  deduplication key has the experiment epoch.
