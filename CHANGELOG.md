# Changelog

All notable changes are listed here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added

- Repository scaffold: build settings, analyzers, public API tracking, CI (lint, test, content
  check, security, CodeQL), release workflow and Dependabot.
- v1 specification, architecture, ADRs 0001 to 0007 and the v1 plan. Assignment uses
  MurmurHash3 x86 32-bit buckets; the client sends exposures to the analytics tool; the
  deduplication key has the experiment epoch.
