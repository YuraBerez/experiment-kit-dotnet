# Contributing

Thanks for your interest in ExperimentKit.

1. Open an issue first for a large change, so we can agree on the approach.
2. Fork the repo and create a branch from `main`.
3. Add tests for every change in behavior. If the change adds a requirement, add it and its
   scenarios to `docs/spec.md`.
4. Run the same checks as CI before you push:

   ```bash
   dotnet build ExperimentKit.slnx -c Release
   dotnet format ExperimentKit.slnx --verify-no-changes --severity warn
   dotnet test ExperimentKit.slnx -c Release
   ```

5. Open a pull request into `main`. Pull requests are merged with squash or rebase.

## Flaky tests

CI runs the tests through `scripts/test-retry.sh`. A test that fails is re-run **once**, and only
the failed tests are re-run (the same arguments, so coverage is still collected, and the merged
coverage report never counts a line twice). If the test passes on the re-run, the job is green and
the test is listed as **flaky** in the job summary and in a `Flaky test` annotation. If it fails
again, the job is red. A failure that is not a failed test (build error, crashed test host) is not
re-run. A flaky test is a bug: fix it or open an issue; do not rely on the re-run. A theory
(a test with data rows) is re-run as a whole. To use the same policy on your computer:

```bash
scripts/test-retry.sh ./test-results ExperimentKit.slnx -c Release
```

## Coverage

CI merges the line coverage of all test projects with `scripts/check-coverage.sh` (a re-run of a
flaky test counts as a union, never twice). It counts the packages under `src/`, not the tests,
tools or generated migrations. The `test` job fails when:

- the coverage is below the minimum (`MIN_COVERAGE` in the script), or
- the coverage is more than 0.5 percentage points below `.quality/coverage-baseline`.

The local number does not match CI. CI merges the net8.0 and net10.0 reports, and a local run
that uses one target framework gives a different value. So do not take the baseline from your
computer. Take it from CI:

1. Find a green CI run of your branch (the `test` job passed).
2. Download its `test-results` artifact. The `coverage/` folder in it holds both target
   frameworks and the retry folder.
3. Run `scripts/check-coverage.sh <folder-with-the-coverage> --update-baseline` on that folder.
4. Commit `.quality/coverage-baseline` and say in the pull request which CI run gave the number.

The script raises the baseline only when the number is higher. Never lower the baseline.

## Rules

- Never commit real user IDs, analytics data, connection strings with passwords or other
  personal data. Test fixtures must be synthetic.
- Public API members need XML documentation.
- A change to the public API fails the build (rules RS0016 and RS0017) until you add the new
  members to the `PublicAPI.Unshipped.txt` file of that project. Use the code fix "Add to the
  public API" in your IDE, or copy the symbol from the error message. A release moves the lines
  to `PublicAPI.Shipped.txt`.
- A change to the public API, the wire or storage contracts or a dependency range follows the
  [1.x compatibility policy](docs/adr/0010-1x-compatibility-policy.md). Name the rule in the pull request.
- Do not change the assignment hash or its test vectors (ADR-0003).
- Samples use neutral placeholders such as `com.example.app`, `checkout-button-color` and
  `user-42`.

## Releases

Only a maintainer releases.

1. A pull request moves the `PublicAPI.Unshipped.txt` lines to `PublicAPI.Shipped.txt` and
   changes `## [Unreleased]` in `CHANGELOG.md` to `## [x.y.z] - YYYY-MM-DD`.
   From the second release, the same pull request sets `PackageValidationBaselineVersion` in
   `Directory.Build.props` to the previous release, so package validation checks each released
   package for API breaks.
   The release PR of 1.0.0 has no baseline, and the first commit after the tag `v1.0.0` sets it to
   `1.0.0` (ADR-0010).
2. After the merge, the maintainer pushes the tag `vx.y.z` on that commit of `main`.
3. `release.yml` checks the tag (on `main`, a `CHANGELOG.md` section for the version, content,
   vulnerable packages), runs the tests on Linux, Windows and macOS, and waits for the approval
   of the `nuget` environment. Then it packs, publishes to nuget.org and makes a GitHub release
   with the `CHANGELOG.md` section as notes.

Publishing uses nuget.org trusted publishing (OIDC); the repository stores no NuGet API key. The
nuget.org policy names this repository, the workflow `release.yml` and the environment `nuget`,
and the repository variable `NUGET_USER` holds the nuget.org profile name.
