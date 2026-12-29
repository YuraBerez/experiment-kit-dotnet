#!/usr/bin/env bash
# Prints the AdminKit versions to test as a JSON array: the floor of the range in
# src/ExperimentKit.AdminKit/ExperimentKit.AdminKit.csproj and the newest stable version on NuGet that is
# below the upper bound of the range. Both are equal when no newer version exists (one entry).
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
csproj="$root/src/ExperimentKit.AdminKit/ExperimentKit.AdminKit.csproj"

range="$(grep -o 'Include="AdminKit" Version="\[[^"]*"' "$csproj" | head -1 | sed -E 's/.*Version="//; s/"$//')"
floor="$(sed -E 's/^\[([0-9.]+),.*/\1/' <<< "$range")"
upper="$(sed -E 's/^.*, *([0-9]+)\..*/\1/' <<< "$range")"
[[ "$floor" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ && "$upper" =~ ^[0-9]+$ ]] || { echo "Cannot read the AdminKit range: $range" >&2; exit 1; }

# The newest stable version below the upper major version. The test feed can override the list (tests).
index="${ADMINKIT_VERSIONS_JSON:-$(curl -fsS --retry 3 https://api.nuget.org/v3-flatcontainer/adminkit/index.json)}"
newest="$(tr -d ' \n' <<< "$index" | grep -o '"[0-9]*\.[0-9]*\.[0-9]*"' | tr -d '"' \
  | awk -F. -v u="$upper" '$1 < u' | cat - <(echo "$floor") | sort -t. -k1,1n -k2,2n -k3,3n | tail -1)"

if [[ -z "$newest" || "$newest" == "$floor" ]]; then
  printf '["%s"]\n' "$floor"
else
  printf '["%s","%s"]\n' "$floor" "$newest"
fi
