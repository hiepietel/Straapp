#!/usr/bin/env bash
# Runs Straapp on its own minikube profile on this server and makes it reachable from the home network
# on its own port, also after a reboot.
#
# The server can also run CryptoTrader on the minikube profile `minikube` (minikube.service, its forward
# on port 8443). Straapp gets a separate profile, i.e. its own cluster and node (default `straapp`),
# and its own port of the server (default 8450): http://<this server>:8450. This script never touches
# the profile `minikube` or minikube.service.
#
# What it sets up (safe to run again):
#   1. The profile: `minikube -p <profile> start` (docker driver, STRAAPP_MINIKUBE_CPUS / _MEMORY), with
#      --keep-context, so kubectl's current context stays as it was.
#   2. minikube@.service (%i = profile) and minikube@<profile>: starts the profile at boot, after docker.
#   3. straapp-forward@.service (%i = port) and straapp-forward@<port>: socat forwards <port> of this
#      server to the web app on node port 30080. The node's address (`minikube -p <profile> ip`) is
#      looked up on every start, so it survives a reboot and `minikube delete`. It starts after
#      minikube@<profile> and restarts on failure.
#   4. If ufw is active, the port is opened only for LAN_CIDR.
#   5. The older straapp-forward.service (port 80, node address fixed at install time) is removed.
#
# Run on the server as the user that runs minikube (it asks for sudo where needed):
#   ./minikube-setup.sh                      # profile straapp, port 8450
#   ./minikube-setup.sh 8451                 # another port
#   ./minikube-setup.sh --uninstall [port]   # removes the services and the firewall rule; keeps the profile
#   ./minikube-setup.sh --print-unit forward|minikube   # only prints a unit, changes nothing
#
# Optional variables: STRAAPP_MINIKUBE_PROFILE (default straapp), STRAAPP_MINIKUBE_CPUS (default 2),
# STRAAPP_MINIKUBE_MEMORY (default 3g), LAN_CIDR (default 192.168.1.0/24).
set -euo pipefail

PROFILE="${STRAAPP_MINIKUBE_PROFILE:-straapp}"
CPUS="${STRAAPP_MINIKUBE_CPUS:-2}"
MEMORY="${STRAAPP_MINIKUBE_MEMORY:-3g}"
LAN_CIDR="${LAN_CIDR:-192.168.1.0/24}"
DEFAULT_PORT=8450
NODE_PORT=30080
UNIT_DIR=/etc/systemd/system
FORWARD_TEMPLATE=straapp-forward@.service
MINIKUBE_TEMPLATE=minikube@.service
LEGACY_UNIT=straapp-forward.service
# Ports of the server taken by CryptoTrader.
RESERVED_PORTS=(443 8443)

step() { printf '\n==> %s\n' "$*"; }
fail() { printf '%s\n' "$*" >&2; exit 1; }
usage() {
  cat >&2 <<EOF
usage: minikube-setup.sh [port]               (default $DEFAULT_PORT)
       minikube-setup.sh --uninstall [port]
       minikube-setup.sh --print-unit forward|minikube
EOF
  exit 1
}

check_port() {
  local port="$1" reserved
  [[ "$port" =~ ^[0-9]+$ ]] && (( port >= 1 && port <= 65535 )) || fail "Not a port number: $port"
  for reserved in "${RESERVED_PORTS[@]}"; do
    [[ "$port" != "$reserved" ]] \
      || fail "Port $port is used by CryptoTrader on this server (443, 8443). Pick another one, e.g. $DEFAULT_PORT."
  done
}

ufw_active() { command -v ufw >/dev/null && sudo ufw status 2>/dev/null | grep -q '^Status: active'; }

# Starts a minikube profile at boot; %i is the profile. A template, so it never collides with
# CryptoTrader's minikube.service.
render_minikube_unit() {
  local minikube_bin="$1" run_user="$2" run_home="$3"
  cat <<EOF
[Unit]
Description=minikube profile %i
# After CryptoTrader's minikube.service, if there is one (ordering only), so two profiles don't start at once.
After=docker.service network-online.target minikube.service
Wants=network-online.target
Requires=docker.service

[Service]
Type=oneshot
RemainAfterExit=yes
User=$run_user
Environment=HOME=$run_home
# --keep-context: don't switch kubectl's current context to this profile.
ExecStart=$minikube_bin -p %i start --keep-context
ExecStop=$minikube_bin -p %i stop
TimeoutStartSec=10min
# A start can fail while docker is still settling after boot; try again (oneshot allows on-failure).
Restart=on-failure
RestartSec=30

[Install]
WantedBy=multi-user.target
EOF
}

# Forwards port %i of the server to the web app; `$$` is a literal `$` for the shell systemd starts.
render_forward_unit() {
  local socat_bin="$1" minikube_bin="$2" run_user="$3" run_home="$4"
  cat <<EOF
[Unit]
Description=Straapp: forward TCP port %i to the web app on minikube profile $PROFILE (node port $NODE_PORT)
After=network-online.target minikube@$PROFILE.service
Wants=network-online.target
Requires=minikube@$PROFILE.service
# Keep retrying while minikube is down instead of giving up after a few failed starts.
StartLimitIntervalSec=0

[Service]
User=$run_user
Environment=HOME=$run_home
# Lets the service listen on a port below 1024 without root.
AmbientCapabilities=CAP_NET_BIND_SERVICE
# Looks up the node's address on every start: waits up to about 5 minutes for it, then fails and
# systemd starts it again.
ExecStart=/bin/sh -c 'for _ in \$\$(seq 60); do ip=\$\$($minikube_bin -p $PROFILE ip 2>/dev/null) && case "\$\$ip" in *[!0-9.]*|"") ;; *) exec $socat_bin TCP-LISTEN:%i,fork,reuseaddr TCP:\$\$ip:$NODE_PORT ;; esac; sleep 5; done; echo "minikube profile $PROFILE has no address yet" >&2; exit 1'
Restart=always
RestartSec=5

[Install]
# Also wanted by the profile's unit: if its first start at boot fails, this unit fails with it
# (Requires=), and when systemd starts the profile again, this one is started with it.
WantedBy=multi-user.target minikube@$PROFILE.service
EOF
}

MODE=install
PORT="$DEFAULT_PORT"
case "${1:-}" in
  --print-unit) MODE=print; [[ $# -eq 2 ]] || usage ;;
  --uninstall) MODE=uninstall; [[ $# -le 2 ]] || usage; PORT="${2:-$DEFAULT_PORT}" ;;
  -*) usage ;;
  "") [[ $# -le 1 ]] || usage ;;
  *) [[ $# -eq 1 ]] || usage; PORT="$1" ;;
esac

# The profile goes into unit names and shell commands.
[[ "$PROFILE" =~ ^[a-zA-Z0-9][a-zA-Z0-9_.-]*$ ]] || fail "Not a valid minikube profile name: $PROFILE"
[[ "$PROFILE" != minikube ]] \
  || fail "The profile 'minikube' is CryptoTrader's. Use Straapp's own one (STRAAPP_MINIKUBE_PROFILE, default straapp)."

if [[ "$MODE" == print ]]; then
  minikube_bin="$(command -v minikube || echo /usr/local/bin/minikube)"
  case "$2" in
    forward) render_forward_unit "$(command -v socat || echo /usr/bin/socat)" "$minikube_bin" "$(id -un)" "$HOME" ;;
    minikube) render_minikube_unit "$minikube_bin" "$(id -un)" "$HOME" ;;
    *) usage ;;
  esac
  exit 0
fi

check_port "$PORT"
[[ "$(id -u)" != 0 ]] || fail "Run as the user that runs minikube, not root; it uses sudo where needed."
command -v systemctl >/dev/null || fail "systemd is required."
[[ "$LAN_CIDR" =~ ^[0-9]{1,3}(\.[0-9]{1,3}){3}/[0-9]{1,2}$ ]] || fail "LAN_CIDR is not a network like 192.168.1.0/24: $LAN_CIDR"
FORWARD="straapp-forward@$PORT.service"
MINIKUBE_UNIT="minikube@$PROFILE.service"

if [[ "$MODE" == uninstall ]]; then
  step "Removing $FORWARD"
  sudo systemctl disable --now "$FORWARD" 2>/dev/null || true
  if ufw_active; then
    sudo ufw delete allow from "$LAN_CIDR" to any port "$PORT" proto tcp || true
  fi
  # Once no other port forwards to Straapp, the profile no longer needs to start at boot.
  if ! ls "$UNIT_DIR"/*.wants/straapp-forward@*.service &>/dev/null; then
    sudo rm -f "$UNIT_DIR/$FORWARD_TEMPLATE"
    step "Removing $MINIKUBE_UNIT (stops the profile; its data stays)"
    sudo systemctl disable --now "$MINIKUBE_UNIT" 2>/dev/null || true
    ls "$UNIT_DIR"/*.wants/minikube@*.service &>/dev/null || sudo rm -f "$UNIT_DIR/$MINIKUBE_TEMPLATE"
  fi
  sudo systemctl daemon-reload
  echo
  echo "Done. Port $PORT no longer forwards to Straapp. The profile $PROFILE and its data are kept;"
  echo "remove them for good with: minikube delete -p $PROFILE"
  exit 0
fi

minikube_bin="$(command -v minikube)" || fail "minikube not found in PATH."
command -v docker >/dev/null || fail "docker not found: the profile uses minikube's docker driver."

# The port must be free, unless our own forward already listens there.
if ! systemctl is-active --quiet "$FORWARD" && sudo ss -Hltn "sport = :$PORT" | grep -q .; then
  fail "Port $PORT is already used by another program: $(sudo ss -Hltnp "sport = :$PORT"). Pick another port."
fi

if ! command -v socat &>/dev/null; then
  step "Installing socat"
  if command -v apt-get &>/dev/null; then sudo apt-get update -q && sudo apt-get install -y -q socat
  elif command -v dnf &>/dev/null; then sudo dnf install -y socat
  else fail "Install socat with your package manager, then run this again."; fi
fi
socat_bin="$(command -v socat)"

step "Minikube profile $PROFILE"
if minikube -p "$PROFILE" status &>/dev/null; then
  echo "Already running. (CPUs and memory of an existing profile change only with minikube delete -p $PROFILE.)"
else
  minikube -p "$PROFILE" start --driver=docker --cpus="$CPUS" --memory="$MEMORY" --keep-context
fi

step "Installing $MINIKUBE_TEMPLATE and $MINIKUBE_UNIT (starts the profile at boot)"
render_minikube_unit "$minikube_bin" "$(id -un)" "$HOME" | sudo tee "$UNIT_DIR/$MINIKUBE_TEMPLATE" >/dev/null
sudo systemctl daemon-reload
sudo systemctl enable "$MINIKUBE_UNIT"
# The profile already runs; `minikube start` on a running cluster changes nothing.
sudo systemctl start "$MINIKUBE_UNIT"

if [[ -f "$UNIT_DIR/$LEGACY_UNIT" ]]; then
  step "Removing the old $LEGACY_UNIT"
  sudo systemctl disable --now "$LEGACY_UNIT" 2>/dev/null || true
  sudo rm -f "$UNIT_DIR/$LEGACY_UNIT"
fi

step "Installing $FORWARD_TEMPLATE and $FORWARD (port $PORT -> node port $NODE_PORT)"
render_forward_unit "$socat_bin" "$minikube_bin" "$(id -un)" "$HOME" | sudo tee "$UNIT_DIR/$FORWARD_TEMPLATE" >/dev/null
sudo systemctl daemon-reload
sudo systemctl enable "$FORWARD"
sudo systemctl restart "$FORWARD"

step "Firewall"
if ufw_active; then
  sudo ufw allow from "$LAN_CIDR" to any port "$PORT" proto tcp comment 'straapp'
  echo "ufw: port $PORT open only for $LAN_CIDR."
else
  echo "ufw is not active: port $PORT is reachable from every network this server is in."
fi

step "Check"
sleep 2
systemctl is-active --quiet "$FORWARD" || fail "$FORWARD is not running: journalctl -u $FORWARD -n 50"
if command -v curl >/dev/null; then
  version="$(curl -s --max-time 10 "http://127.0.0.1:$PORT/api/version" || true)"
  echo "http://127.0.0.1:$PORT/api/version -> ${version:-no answer} (no answer is expected before the first deploy)"
fi

echo
echo "Done. Open http://$(hostname -I | awk '{print $1}'):$PORT from another machine."
echo "Strava's Authorization Callback Domain is the server's IP without the port."
echo "Next: ./create-secrets.sh (or, moving from the profile minikube: ./minikube-move.sh secrets), then from"
echo "your machine: STRAAPP_OVERLAY=minikube ./infra/deploy.sh $(id -un)@<this server> (see infra/README.md)."
