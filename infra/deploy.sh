#!/usr/bin/env bash
# Deploys Straapp from your machine: builds both images with Docker, streams them over SSH straight
# into the server's k3s or minikube (no registry), then applies the Kubernetes manifests and waits for
# the rollout.
#
#   ./infra/deploy.sh root@your-server        # or: STRAAPP_SERVER=root@your-server ./infra/deploy.sh
#   STRAAPP_OVERLAY=lan ./infra/deploy.sh root@192.168.1.100        # k3s on a home network: plain http
#   STRAAPP_OVERLAY=minikube ./infra/deploy.sh you@192.168.1.100    # minikube (see infra/README.md)
#
# On minikube everything goes to Straapp's own profile, STRAAPP_MINIKUBE_PROFILE (default straapp), and
# its kubectl context of the same name, never the default profile or the current context.
#
# Needs Docker running locally, and SSH access to the server: for k3s as root (or a user with
# passwordless sudo for k3s), for minikube as the user that runs minikube.
# On Windows, run it from Git Bash.
set -euo pipefail

SERVER="${1:-${STRAAPP_SERVER:-}}"
[[ -n "$SERVER" ]] || { echo "usage: deploy.sh <user@server>   (or set STRAAPP_SERVER)" >&2; exit 1; }
SSH_OPTS=(${SSH_OPTS:-})
OVERLAY="${STRAAPP_OVERLAY:-production}"
PROFILE="${STRAAPP_MINIKUBE_PROFILE:-straapp}"
[[ "$PROFILE" =~ ^[a-zA-Z0-9][a-zA-Z0-9_.-]*$ ]] || { echo "Not a valid minikube profile name: $PROFILE" >&2; exit 1; }
REPO="$(cd "$(dirname "$0")/.." && pwd)"
cd "$REPO"
[[ -d "infra/k8s/overlays/$OVERLAY" ]] || { echo "No overlay infra/k8s/overlays/$OVERLAY." >&2; exit 1; }

# The version (VERSION file) and commit go into both images: GET /api/version reports them.
VERSION="$(tr -d '[:space:]' < VERSION)"
COMMIT="$(git rev-parse --short=7 HEAD)"
BUILD_TIMESTAMP="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
BUILD_ARGS=(--build-arg "APP_VERSION=$VERSION" --build-arg "GIT_COMMIT=$COMMIT" --build-arg "BUILD_TIMESTAMP=$BUILD_TIMESTAMP")

# Each deploy gets its own tag, so Kubernetes always notices the new image.
TAG="$VERSION-$COMMIT"
BRANCH="$(git rev-parse --abbrev-ref HEAD)"
[[ "$BRANCH" == main ]] || echo "WARNING: deploying from '$BRANCH', not main." >&2
if [[ -n "$(git status --porcelain)" ]]; then
  echo "WARNING: uncommitted changes; they are deployed too, but commit $COMMIT doesn't contain them." >&2
  TAG="$TAG-dirty-$(date +%Y%m%d%H%M%S)"
fi

# Build for the server's CPU, whatever this machine is.
case "$(ssh "${SSH_OPTS[@]}" "$SERVER" uname -m)" in
  x86_64) PLATFORM=linux/amd64 ;;
  aarch64 | arm64) PLATFORM=linux/arm64 ;;
  *) echo "Unknown server architecture." >&2; exit 1 ;;
esac

echo "==> Building straapp-api:$TAG and straapp-ui:$TAG ($PLATFORM)"
docker build --platform "$PLATFORM" "${BUILD_ARGS[@]}" -t "straapp-api:$TAG" api
docker build --platform "$PLATFORM" "${BUILD_ARGS[@]}" -t "straapp-ui:$TAG" ui

echo "==> Loading the images into the cluster on $SERVER"
for image in "straapp-api:$TAG" "straapp-ui:$TAG"; do
  docker save "$image" | gzip | ssh "${SSH_OPTS[@]}" "$SERVER" '
    set -e
    file=$(mktemp --suffix=.tar); trap "rm -f $file" EXIT
    gunzip > "$file"
    if command -v k3s >/dev/null; then $([ "$(id -u)" -eq 0 ] || echo sudo) k3s ctr images import "$file"
    else
      minikube -p '"$PROFILE"' status >/dev/null \
        || { echo "minikube profile '"$PROFILE"' is not running; run infra/server/minikube-setup.sh on the server." >&2; exit 1; }
      minikube -p '"$PROFILE"' image load "$file"
    fi
  '
done

echo "==> Applying the manifests ($OVERLAY)"
tar -C infra -cf - k8s | ssh "${SSH_OPTS[@]}" "$SERVER" "
  set -e
  if command -v k3s >/dev/null; then k() { \$([ \"\$(id -u)\" -eq 0 ] || echo sudo) k3s kubectl \"\$@\"; }
  else k() { minikube -p $PROFILE kubectl -- --context $PROFILE \"\$@\"; }; fi
  dir=\$(mktemp -d); trap 'rm -rf \"\$dir\"' EXIT
  tar -C \"\$dir\" -xf -
  sed -i 's/newTag: .*/newTag: $TAG/' \"\$dir/k8s/overlays/$OVERLAY/kustomization.yaml\"
  k apply -k \"\$dir/k8s/overlays/$OVERLAY\"
  k -n straapp rollout status statefulset/straapp-postgres --timeout=5m
  k -n straapp rollout status deployment/straapp-api --timeout=10m
  k -n straapp rollout status deployment/straapp-ui --timeout=5m
  k -n straapp get pods
"

# Where the web app answers: your domain for production, the server itself for the other overlays.
if [[ "$OVERLAY" == production ]]; then
  URL="https://$(awk '/path: \/spec\/rules\/0\/host/ { getline; sub(/^ *value: */, ""); print; exit }' \
    "infra/k8s/overlays/$OVERLAY/kustomization.yaml")"
elif [[ "$OVERLAY" == minikube ]]; then
  # The port that infra/server/minikube-setup.sh forwards (default 8081).
  URL="http://${SERVER#*@}:${STRAAPP_PORT:-8081}"
else
  URL="http://${SERVER#*@}"
fi
echo "==> Deployed version $VERSION (commit $COMMIT, image tag $TAG)"
echo "    Check it: curl -s $URL/api/version"
