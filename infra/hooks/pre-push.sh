#!/bin/sh
# Optional git pre-push hook: a push to main or develop must raise VERSION above the version that branch
# has on the remote (the same rule as the CI "version" job). Other branches (feature/*) are not checked.
# Install: bash infra/install-hooks.sh (nothing is installed automatically). Skip once: git push --no-verify.
# Plain sh, so it runs in Git Bash, WSL and Linux; the comparison itself is infra/scripts/version/check-version.sh.
# git passes one line per ref on stdin: <local ref> <local sha> <remote ref> <remote sha>.
repo_root="$(git rev-parse --show-toplevel)" || exit 1
check="$repo_root/infra/scripts/version/check-version.sh"
zero=0000000000000000000000000000000000000000
status=0

while read -r local_ref local_sha remote_ref remote_sha; do
  case "$remote_ref" in
    refs/heads/main | refs/heads/develop) ;;
    *) continue ;;
  esac
  if [ "$local_sha" = "$zero" ]; then
    echo "pre-push: deleting $remote_ref - version check skipped." >&2
    continue
  fi
  if [ "$remote_sha" = "$zero" ]; then
    # New branch on the remote: there is nothing to compare with, only check that the version is consistent.
    bash "$check" --head "$local_sha" || status=1
    continue
  fi
  if ! git cat-file -e "$remote_sha^{commit}" 2>/dev/null; then
    echo "pre-push: $remote_ref is at $remote_sha, which is not available locally (run git fetch) - version check skipped." >&2
    continue
  fi
  echo "pre-push: checking VERSION for $local_ref -> $remote_ref" >&2
  bash "$check" --base "$remote_sha" --head "$local_sha" || status=1
done

if [ "$status" -ne 0 ]; then
  echo "pre-push: version check failed - push aborted (skip once with: git push --no-verify)." >&2
fi
exit "$status"
