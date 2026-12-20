#!/usr/bin/env bash
# Podbicie wersji aplikacji. Źródło: plik VERSION w katalogu głównym repo (SemVer X.Y.Z).
# Aktualizuje VERSION oraz pole version w ui/package.json i ui/package-lock.json (wersja web app w obrazie).
#
#   bash infra/scripts/version/bump-version.sh minor   # ukończone zadanie z backlogu: X.(Y+1).0
#   bash infra/scripts/version/bump-version.sh patch   # każda inna zmiana w develop: X.Y.(Z+1)
#   bash infra/scripts/version/bump-version.sh set 0.50.0
#
# Wypisuje nową wersję na stdout. Nie commituje - commit robi wołający (np. chore(release): bump version to X.Y.Z).

set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
version_file="$repo_root/VERSION"
semver_re='^([0-9]+)\.([0-9]+)\.([0-9]+)$'

fail() { printf '%s\n' "$*" >&2; exit 1; }

part="${1:-}"
[[ "$part" == minor || "$part" == patch || "$part" == set ]] || fail "Usage: $0 minor|patch|set <X.Y.Z>"
[[ -f "$version_file" ]] || fail "VERSION file not found: $version_file"

current="$(tr -d '[:space:]' <"$version_file")"
[[ "$current" =~ $semver_re ]] || fail "VERSION is not SemVer X.Y.Z: '$current'"
major="${BASH_REMATCH[1]}"; minor="${BASH_REMATCH[2]}"; patch="${BASH_REMATCH[3]}"

case "$part" in
  minor) next="$major.$((minor + 1)).0" ;;
  patch) next="$major.$minor.$((patch + 1))" ;;
  set)
    next="${2:-}"
    [[ "$next" =~ $semver_re ]] || fail "New version is not SemVer X.Y.Z: '$next'"
    ;;
esac

printf '%s\n' "$next" >"$version_file"

# Tylko pole version pakietu głównego: w package.json i w korzeniu package-lock.json "version" na poziomie 2 spacji,
# w package-lock.json także packages[""] (pierwsze "version" po linii `    "": {`).
set_package_version() {
  local file="$1"
  [[ -f "$file" ]] || return 0
  awk -v next_version="$2" '
    /^  "version": "/ && !top { sub(/"version": "[^"]*"/, "\"version\": \"" next_version "\""); top = 1 }
    /^    "": \{/ { in_root = 1 }
    in_root && /^      "version": "/ { sub(/"version": "[^"]*"/, "\"version\": \"" next_version "\""); in_root = 0 }
    { print }
  ' "$file" >"$file.tmp" && mv "$file.tmp" "$file"
}
set_package_version "$repo_root/ui/package.json" "$next"
set_package_version "$repo_root/ui/package-lock.json" "$next"

printf '%s\n' "$next"
