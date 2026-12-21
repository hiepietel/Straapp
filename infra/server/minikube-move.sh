#!/usr/bin/env bash
# Moves Straapp from the shared minikube profile `minikube` (CryptoTrader's cluster, namespace straapp)
# to Straapp's own profile (default `straapp`), in two steps around the first deploy:
#
#   ./minikube-setup.sh                        # 1. on the server: the new profile and its services
#   ./minikube-move.sh secrets                 # 2. copies the secrets, so the new database gets the same password
#   STRAAPP_OVERLAY=minikube ./infra/deploy.sh you@server    # 3. from your machine: deploy to the new profile
#   ./minikube-move.sh database                # 4. copies the database from the old profile to the new one
#
# Run on the server as the user that runs minikube. It asks before every step that changes something
# (--yes skips the questions) and is safe to run again. It never deletes anything on the old profile; the
# only change there is stopping the old API during the copy, if you agree (it prints how to start it again).
# At the end it only prints the commands to remove the old copy by hand.
#
# Optional variables: STRAAPP_MINIKUBE_PROFILE (the new profile, default straapp),
# STRAAPP_OLD_MINIKUBE_PROFILE (default minikube).
set -euo pipefail

NEW="${STRAAPP_MINIKUBE_PROFILE:-straapp}"
OLD="${STRAAPP_OLD_MINIKUBE_PROFILE:-minikube}"
NS=straapp
# The secrets create-secrets.sh makes.
SECRETS=(straapp-postgres straapp-api)
# Tables whose row counts are compared after the copy.
TABLES=(athletes activities gear activity_streams activity_weather)

step() { printf '\n==> %s\n' "$*"; }
fail() { printf '%s\n' "$*" >&2; exit 1; }
usage() { echo "usage: minikube-move.sh secrets|database [--yes]" >&2; exit 1; }

ACTION="${1:-}"
YES=0
case "${2:-}" in --yes) YES=1 ;; "") ;; *) usage ;; esac
[[ $# -le 2 ]] || usage
[[ "$ACTION" == secrets || "$ACTION" == database ]] || usage

confirm() {
  [[ "$YES" == 1 ]] && return 0
  local answer
  read -rp "$1 [y/N] " answer
  [[ "$answer" =~ ^[Yy] ]] || fail "Stopped; nothing more was changed."
}

# Like confirm, but Enter means yes, and no just returns false.
ask_default_yes() {
  [[ "$YES" == 1 ]] && return 0
  local answer
  read -rp "$1 [Y/n] " answer
  [[ -z "$answer" || "$answer" =~ ^[Yy] ]]
}

for p in "$NEW" "$OLD"; do
  [[ "$p" =~ ^[a-zA-Z0-9][a-zA-Z0-9_.-]*$ ]] || fail "Not a valid minikube profile name: $p"
done
[[ "$NEW" != "$OLD" ]] || fail "The new and the old profile are both '$NEW'."
# The database step empties the target's schema; the profile `minikube` is CryptoTrader's.
[[ "$NEW" != minikube ]] \
  || fail "The target profile can't be 'minikube' (CryptoTrader's). Use Straapp's own one (STRAAPP_MINIKUBE_PROFILE, default straapp)."
[[ "$(id -u)" != 0 ]] || fail "Run as the user that runs minikube, not root."
command -v minikube >/dev/null || fail "minikube not found in PATH."

# Always an explicit profile and kubectl context, never the current one.
old() { minikube -p "$OLD" kubectl -- --context "$OLD" "$@"; }
new() { minikube -p "$NEW" kubectl -- --context "$NEW" "$@"; }

# A fingerprint of a secret's data, to compare secrets without printing them.
fingerprint() {
  "$1" -n "$NS" get secret "$2" -o go-template='{{range $k, $v := .data}}{{$k}}={{$v}};{{end}}' 2>/dev/null \
    | sha256sum | cut -d' ' -f1
}

step "Checking both profiles"
minikube -p "$OLD" status >/dev/null || fail "The old profile '$OLD' is not running: minikube -p $OLD start"
minikube -p "$NEW" status >/dev/null || fail "The new profile '$NEW' is not running; run ./minikube-setup.sh first."
old get namespace "$NS" >/dev/null 2>&1 || fail "There is no namespace $NS on the old profile '$OLD'; nothing to move."
for secret in "${SECRETS[@]}"; do
  old -n "$NS" get secret "$secret" >/dev/null 2>&1 || fail "The secret $secret is missing on the old profile '$OLD'."
done
echo "Old: profile $OLD, namespace $NS. New: profile $NEW, namespace $NS."

copy_secrets() {
  if ! new get namespace "$NS" >/dev/null 2>&1; then
    confirm "Create the namespace $NS on the profile $NEW?"
    new create namespace "$NS"
  fi
  # The same as create-secrets.sh.
  new label namespace "$NS" pod-security.kubernetes.io/enforce=restricted --overwrite >/dev/null

  local secret
  for secret in "${SECRETS[@]}"; do
    if new -n "$NS" get secret "$secret" >/dev/null 2>&1; then
      if [[ "$(fingerprint old "$secret")" == "$(fingerprint new "$secret")" ]]; then
        echo "$secret: already the same on $NEW."
        continue
      fi
      # Postgres takes the password only when it creates its data directory.
      if [[ "$secret" == straapp-postgres ]] && new -n "$NS" get statefulset straapp-postgres >/dev/null 2>&1; then
        fail "$secret differs on $NEW, and its database already runs there with that other password.
Start the new profile's copy over (it holds nothing of the old one yet):
  minikube -p $NEW kubectl -- --context $NEW delete namespace $NS
then run ./minikube-move.sh secrets again, and deploy after it."
      fi
      confirm "$secret differs on $NEW. Replace it with the one from $OLD?"
    else
      confirm "Copy $secret from $OLD to $NEW?"
    fi
    # Only the name, type and data go over; the values stay in the pipe and are never printed.
    old -n "$NS" get secret "$secret" -o go-template='apiVersion: v1
kind: Secret
metadata:
  name: {{.metadata.name}}
  namespace: '"$NS"'
type: {{.type}}
data:
{{range $k, $v := .data}}  {{$k}}: {{$v}}
{{end}}' | new apply -f - >/dev/null
    echo "$secret: copied."
  done
  if new -n "$NS" get deployment straapp-api >/dev/null 2>&1; then
    confirm "Restart straapp-api on $NEW, so it reads the copied secrets?"
    new -n "$NS" rollout restart deployment/straapp-api
  fi
  cat <<EOF

Secrets are on $NEW. Don't run create-secrets.sh there. Next, from your machine:
  STRAAPP_OVERLAY=minikube ./infra/deploy.sh $(id -un)@<this server>
then here: ./minikube-move.sh database
EOF
}

count_rows() {
  "$1" -n "$NS" exec statefulset/straapp-postgres -- sh -c \
    "psql -tA -U \"\$POSTGRES_USER\" -d straapp -c 'SELECT count(*) FROM $2;' 2>/dev/null" || echo "-"
}

copy_database() {
  new get namespace "$NS" >/dev/null 2>&1 || fail "No namespace $NS on $NEW yet: ./minikube-move.sh secrets, then deploy."
  [[ "$(fingerprint old straapp-postgres)" == "$(fingerprint new straapp-postgres)" ]] \
    || fail "straapp-postgres differs between $OLD and $NEW: run ./minikube-move.sh secrets first."
  new -n "$NS" get deployment straapp-api >/dev/null 2>&1 \
    || fail "Straapp isn't deployed on $NEW yet: STRAAPP_OVERLAY=minikube ./infra/deploy.sh $(id -un)@<this server>"
  new -n "$NS" rollout status statefulset/straapp-postgres --timeout=2m \
    || fail "The database on $NEW isn't ready: minikube -p $NEW kubectl -- --context $NEW -n $NS get pods"
  old -n "$NS" rollout status statefulset/straapp-postgres --timeout=2m >/dev/null \
    || fail "The database on $OLD isn't ready."

  confirm "This replaces everything in the database on $NEW with the one on $OLD. Continue?"

  OLD_API_STOPPED=0
  echo
  echo "While both APIs run, both sync with Strava with the same tokens (twice the rate limit use), and the"
  echo "old one keeps writing to the old database after the copy."
  # The only change this script makes on the old profile, and it is undone with --replicas=1.
  if ask_default_yes "Stop straapp-api on the old profile $OLD meanwhile (its data stays; it can be started again)?"; then
    old -n "$NS" scale deployment/straapp-api --replicas=0
    OLD_API_STOPPED=1
  fi

  step "Stopping straapp-api on $NEW"
  new -n "$NS" scale deployment/straapp-api --replicas=0
  # From here on, a failure leaves the new database incomplete: say what that means.
  trap on_copy_failed EXIT
  new -n "$NS" wait --for=delete pod -l app.kubernetes.io/name=straapp-api --timeout=2m || true

  step "Copying the database ($OLD -> $NEW)"
  # An empty schema first: tables of newer migrations, which the old dump doesn't have, would otherwise
  # stay behind and break the migrations when the API starts.
  new -n "$NS" exec statefulset/straapp-postgres -- sh -c \
    'psql -q -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d straapp -c "DROP SCHEMA public CASCADE; CREATE SCHEMA public;"'
  old -n "$NS" exec statefulset/straapp-postgres -- sh -c \
    'pg_dump --format=custom --no-owner --no-privileges -U "$POSTGRES_USER" -d straapp' \
    | new -n "$NS" exec -i statefulset/straapp-postgres -- sh -c \
      'pg_restore --clean --if-exists --no-owner --no-privileges --exit-on-error -U "$POSTGRES_USER" -d straapp'

  step "Starting straapp-api on $NEW"
  new -n "$NS" scale deployment/straapp-api --replicas=1
  new -n "$NS" rollout status deployment/straapp-api --timeout=10m
  trap - EXIT

  step "Rows per table"
  local table a b failed=0 differ=0
  printf '%-20s %12s %12s\n' table "$OLD" "$NEW"
  for table in "${TABLES[@]}"; do
    a="$(count_rows old "$table")"; b="$(count_rows new "$table")"
    printf '%-20s %12s %12s\n' "$table" "${a:--}" "${b:--}"
    if [[ ! "$a" =~ ^[0-9]+$ || ! "$b" =~ ^[0-9]+$ ]]; then
      echo "count failed for $table" >&2
      failed=1
    elif [[ "$a" != "$b" ]]; then
      differ=1
    fi
  done
  if [[ "$failed" == 1 || "$differ" == 1 ]]; then
    {
      echo
      echo "The move is NOT verified: do NOT delete the namespace $NS on the old profile $OLD."
      if [[ "$failed" == 0 ]]; then
        echo "Some counts differ. If the old API synced meanwhile, run ./minikube-move.sh database again."
      else
        echo "Some tables couldn't be counted. Check both databases, then run ./minikube-move.sh database again."
      fi
      print_old_api_hint
    } >&2
    exit 1
  fi

  cat <<EOF

Done. Check Straapp on http://$(hostname -I | awk '{print $1}'):8450 (or the port you gave minikube-setup.sh)
and log in with Strava. Nothing on the old profile was changed$( [[ "$OLD_API_STOPPED" == 1 ]] && echo " except stopping its API").
Only when the new one works, remove the old copy by hand. Deleting the namespace deletes its database
for good, so keep a dump of it first:
  minikube -p $OLD kubectl -- --context $OLD -n $NS exec statefulset/straapp-postgres -- \\
    sh -c 'pg_dump --format=custom -U "\$POSTGRES_USER" -d straapp' > ~/straapp-old-\$(date +%F).dump
  minikube -p $OLD kubectl -- --context $OLD delete namespace $NS
EOF
  if [[ -f /etc/systemd/system/straapp-forward.service ]]; then
    cat <<EOF
and the old forward to it (minikube-setup.sh normally removes it already):
  sudo systemctl disable --now straapp-forward.service && sudo rm /etc/systemd/system/straapp-forward.service && sudo systemctl daemon-reload
EOF
  fi
  print_old_api_hint
}

print_old_api_hint() {
  if [[ "${OLD_API_STOPPED:-0}" == 1 ]]; then
    echo "The old API on $OLD is stopped; to start it again:"
    echo "  minikube -p $OLD kubectl -- --context $OLD -n $NS scale deployment/straapp-api --replicas=1"
  else
    echo "The old API on $OLD still runs and syncs with Strava too; to stop it:"
    echo "  minikube -p $OLD kubectl -- --context $OLD -n $NS scale deployment/straapp-api --replicas=0"
  fi
}

# Only tells what happened; it doesn't start anything again.
on_copy_failed() {
  {
    echo
    echo "The database copy FAILED. The old profile is unchanged; do NOT delete its namespace."
    echo "The database on the new profile is incomplete and its API is stopped."
    echo "Fix the cause and run ./minikube-move.sh database again."
    print_old_api_hint
  } >&2
}

case "$ACTION" in
  secrets) copy_secrets ;;
  database) copy_database ;;
esac
