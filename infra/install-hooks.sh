#!/usr/bin/env bash
# Installs (or removes) the optional git pre-push hook: a push to main or develop must raise VERSION
# (infra/hooks/pre-push.sh). It writes only .git/hooks/pre-push and never changes core.hooksPath or any
# other git configuration. An existing hook that this script did not install is left alone unless --force.
#
#   bash infra/install-hooks.sh
#   bash infra/install-hooks.sh --uninstall
set -euo pipefail

marker='# straapp-pre-push-hook'
uninstall=0
force=0
for arg in "$@"; do
  case "$arg" in
    --uninstall) uninstall=1 ;;
    --force) force=1 ;;
    *) echo "Usage: $0 [--uninstall] [--force]" >&2; exit 1 ;;
  esac
done

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
# The default hooks folder (.git/hooks, also in a worktree); core.hooksPath is deliberately ignored.
hooks_dir="$(git -C "$repo_root" rev-parse --git-common-dir)" || { echo "Not a git repository: $repo_root" >&2; exit 1; }
[[ "$hooks_dir" = /* ]] || hooks_dir="$repo_root/$hooks_dir"
hooks_dir="$hooks_dir/hooks"
hook_file="$hooks_dir/pre-push"

is_ours=0
if [[ -f "$hook_file" ]] && grep -qF -- "$marker" "$hook_file"; then is_ours=1; fi

if ((uninstall)); then
  if [[ ! -e "$hook_file" ]]; then echo "No pre-push hook installed - nothing to do."; exit 0; fi
  if ((!is_ours && !force)); then
    echo "The pre-push hook at $hook_file was not installed by this script - leaving it (use --force to remove)." >&2
    exit 1
  fi
  rm -f "$hook_file"
  echo "Removed $hook_file"
  exit 0
fi

if [[ -e "$hook_file" ]] && ((!is_ours && !force)); then
  echo "A different pre-push hook already exists at $hook_file - not overwriting (use --force)." >&2
  exit 1
fi

if [[ -n "$(git -C "$repo_root" config --get core.hooksPath || true)" ]]; then
  echo "Warning: core.hooksPath is set, so git will not run hooks from $hooks_dir." >&2
fi

mkdir -p "$hooks_dir"
printf '%s\n' '#!/bin/sh' "$marker" \
  '# Installed by infra/install-hooks.sh. Remove: bash infra/install-hooks.sh --uninstall' \
  'repo_root="$(git rev-parse --show-toplevel)" || exit 1' \
  'exec sh "$repo_root/infra/hooks/pre-push.sh"' >"$hook_file"
chmod +x "$hook_file"
echo "Installed pre-push hook: $hook_file"
echo "A push to main or develop must raise VERSION (bash infra/scripts/version/bump-version.sh minor|patch)."
echo "Skip once with: git push --no-verify"
