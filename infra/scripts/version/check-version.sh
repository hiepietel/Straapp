#!/usr/bin/env bash
# Kontrola wersji aplikacji.
#   1. VERSION (katalog główny) to SemVer X.Y.Z, a ui/package.json i package-lock.json mają tę samą wersję.
#   2. Z --base <commit>: VERSION w HEAD (albo --head <commit>) jest WYŻSZY niż w <commit> (np. origin/develop).
#      Brak VERSION w <commit> = wprowadzenie wersjonowania - wystarczy poprawna wersja.
#
#   bash infra/scripts/version/check-version.sh
#   bash infra/scripts/version/check-version.sh --base origin/develop
#   bash infra/scripts/version/check-version.sh --base <stary sha> --head <nowy sha>
#
# Zasada podbijania: zadanie z backlogu = minor, inna zmiana w develop = patch (bump-version.sh).
set -euo pipefail

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
semver_re='^([0-9]+)\.([0-9]+)\.([0-9]+)$'
base=''
head_ref=''

fail() { printf 'check-version: %s\n' "$*" >&2; exit 1; }

while (($#)); do
  case "$1" in
    --base) base="${2:-}"; shift 2 ;;
    --head) head_ref="${2:-}"; shift 2 ;;
    *) fail "Unknown argument: $1 (usage: $0 [--base <commit>] [--head <commit>])" ;;
  esac
done

# Treść pliku z commita (head_ref) albo z katalogu roboczego.
read_file() {
  local ref="$1" path="$2"
  if [[ -n "$ref" ]]; then
    git -C "$repo_root" show "$ref:$path" 2>/dev/null
  else
    cat "$repo_root/$path" 2>/dev/null
  fi
}

# Pierwsze pole "version" w JSON (pakiet główny).
json_version() {
  sed -n -E 's/^[[:space:]]*"version": "([^"]*)".*/\1/p' | head -n 1
}

# 0 gdy $1 > $2 (SemVer X.Y.Z, porównanie liczbowe).
version_greater() {
  local a="$1" b="$2" i
  IFS=. read -r -a av <<<"$a"
  IFS=. read -r -a bv <<<"$b"
  for i in 0 1 2; do
    if ((10#${av[i]} > 10#${bv[i]})); then return 0; fi
    if ((10#${av[i]} < 10#${bv[i]})); then return 1; fi
  done
  return 1
}

current="$(read_file "$head_ref" VERSION | tr -d '[:space:]' || true)"
[[ -n "$current" ]] || fail "VERSION file is missing${head_ref:+ in $head_ref}."
[[ "$current" =~ $semver_re ]] || fail "VERSION is not SemVer X.Y.Z: '$current'."

package_version="$(read_file "$head_ref" ui/package.json | json_version)"
[[ "$package_version" == "$current" ]] \
  || fail "ui/package.json version '$package_version' differs from VERSION '$current' (use infra/scripts/version/bump-version.sh)."
lock_version="$(read_file "$head_ref" ui/package-lock.json | json_version)"
[[ -z "$lock_version" || "$lock_version" == "$current" ]] \
  || fail "ui/package-lock.json version '$lock_version' differs from VERSION '$current' (use infra/scripts/version/bump-version.sh)."

if [[ -n "$base" ]]; then
  git -C "$repo_root" rev-parse --verify --quiet "$base^{commit}" >/dev/null || fail "Base commit not found: $base (fetch it first)."
  previous="$(git -C "$repo_root" show "$base:VERSION" 2>/dev/null | tr -d '[:space:]' || true)"
  if [[ -z "$previous" ]]; then
    echo "check-version: VERSION $current (no VERSION in $base - versioning introduced)."
    exit 0
  fi
  [[ "$previous" =~ $semver_re ]] || fail "VERSION in $base is not SemVer: '$previous'."
  version_greater "$current" "$previous" \
    || fail "VERSION $current is not higher than $previous in $base. Bump it: bash infra/scripts/version/bump-version.sh minor (backlog task) or patch (other change)."
  echo "check-version: VERSION $previous -> $current."
else
  echo "check-version: VERSION $current."
fi
