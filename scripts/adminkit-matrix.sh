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

# The floor, and the newest stable version of each major version from the floor major up to the one below the
# upper bound. The test feed can override the list (tests).
index="${ADMINKIT_VERSIONS_JSON:-$(curl -fsS --retry 3 https://api.nuget.org/v3-flatcontainer/adminkit/index.json)}"
floor_major="${floor%%.*}"
versions="$(tr -d ' \n' <<< "$index" | grep -o '"[0-9]*\.[0-9]*\.[0-9]*"' | tr -d '"')"
picked="$floor"
for ((major = floor_major; major < upper; major++)); do
  newest="$(awk -F. -v m="$major" -v f="$floor" '$1 == m' <<< "$versions" | cat - <(echo "$floor") \
    | awk -F. -v m="$major" '$1 == m' | sort -t. -k1,1n -k2,2n -k3,3n | tail -1)"
  [[ -n "$newest" ]] && picked+=$'\n'"$newest"
done

# Unique, in version order, as a JSON array.
printf '%s\n' "$picked" | sort -t. -k1,1n -k2,2n -k3,3n -u | awk 'BEGIN { printf "[" } { printf "%s\"%s\"", (NR > 1 ? "," : ""), $0 } END { print "]" }'
