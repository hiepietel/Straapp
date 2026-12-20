# Straapp infrastructure

Straapp runs on a single Linux server with [k3s](https://k3s.io), a small Kubernetes distribution
that includes the Traefik ingress and local disk storage. You deploy from your own machine: nothing
else has access to the server, and there is no image registry.

```
 Your machine                              Your server (k3s)
 ────────────                              ─────────────────
 ./infra/deploy.sh root@server             namespace "straapp"
   1. docker build api, ui                   Ingress (Traefik, HTTPS via Let's Encrypt)
   2. ssh → k3s ctr images import  ──────►     └─ straapp-ui    nginx: web app, forwards /api ──┐
   3. ssh → kubectl apply -k                                                                    │
                                             straapp-api     .NET API, 1 replica  ◄─────────────┘
 ./infra/import-db.sh root@server              └─ straapp-postgres  PostgreSQL 18, 10 Gi volume
   local pg_dump → ssh → pg_restore  ─────►       └─ nightly pg_dump → straapp-backups volume
```

GitHub only runs CI (version check, build and typecheck); it never touches the server.

| Path | What |
| --- | --- |
| `deploy.sh` | Builds both images, loads them into k3s over SSH, applies the manifests |
| `import-db.sh` | Replaces the server's database with your local one |
| `k8s/base/` | Every resource: PostgreSQL + nightly backup, API, web app, ingress |
| `k8s/overlays/production/` | Your domain; `deploy.sh` sets the image tag here |
| `k8s/overlays/lan/` | Home network: plain http on the server's IP, no domain (`STRAAPP_OVERLAY=lan`) |
| `k8s/overlays/minikube/` | Minikube instead of k3s: no ingress, web app on node port 30080 |
| `server/minikube-setup.sh` | Minikube only: Straapp's own profile, started at boot, reachable on a port of the server (default 8450) |
| `server/minikube-move.sh` | Minikube only: copies secrets and database from the shared profile `minikube` to Straapp's own |
| `k8s/cluster/` | The Let's Encrypt issuer, applied once by `bootstrap.sh` |
| `server/bootstrap.sh` | One-time server setup: k3s, cert-manager, the Let's Encrypt issuer |
| `server/create-secrets.sh` | Creates the app's secrets in the cluster (never in git) |
| `scripts/version/` | `bump-version.sh` raises `VERSION`, `check-version.sh` checks it (CI and the pre-push hook) |
| `install-hooks.sh`, `hooks/pre-push.sh` | Optional git hook: a push to `main` or `develop` must raise `VERSION` |

## First-time setup

On your machine you need Docker, SSH, and on Windows Git Bash (it comes with Git) to run the scripts.

### 1. The server

Any Linux server with a public IP. 2 GB of RAM and 20 GB of disk are plenty. Then:

- Point your domain's DNS **A record** at the server's IP.
- Open ports **22** (SSH), **80** and **443**. Port 80 is needed for Let's Encrypt.
- Make sure you can `ssh root@<server>` with a key (or as a user with passwordless `sudo`).

### 2. Kubernetes, HTTPS and secrets

Copy this folder to the server and run the bootstrap as root. It installs k3s, cert-manager and the
Let's Encrypt issuer. Add a user name at the end to also give that user `kubectl` access.

```bash
scp -r infra root@<server>:/root/straapp-infra
ssh root@<server>
cd /root/straapp-infra/server
chmod +x *.sh
./bootstrap.sh you@example.com
```

Then create the app's secrets. The script asks for the Strava client ID and secret, and generates the
database password and token signing key:

```bash
./create-secrets.sh
```

### 3. Strava

On <https://www.strava.com/settings/api>, set **Authorization Callback Domain** to your domain,
e.g. `straapp.example.com`. Strava still allows `localhost`, so local development keeps working.

### 4. Deploy

Replace `straapp.example.com` with your domain (two places) in
`k8s/overlays/production/kustomization.yaml`. Then, from the repository root in Git Bash:

```bash
./infra/deploy.sh root@<server>
```

It builds both images for the server's CPU, streams them into k3s, applies the manifests and waits
until everything runs. The first run takes a few minutes; later ones reuse Docker's cache.

### 5. Your data

If your local database already has your history, copy it over now (next section), so the server
doesn't spend days fetching it from Strava. Then open `https://<your domain>` and log in with Strava.
The first certificate can take a minute.

## On your home network instead (no domain)

To run Straapp on a server in your home network, e.g. `192.168.1.100`, reached only from inside it:

- Skip the DNS and the open ports. `bootstrap.sh` still needs an email; it isn't used without a domain.
- On the Strava API settings page, set **Authorization Callback Domain** to the server's IP, e.g. `192.168.1.100`.
- Deploy the `lan` overlay, which serves plain http on any host name or IP, with no certificate:

  ```bash
  STRAAPP_OVERLAY=lan ./infra/deploy.sh root@192.168.1.100
  ```

- Open `http://192.168.1.100`. Traffic isn't encrypted, which is fine on a network you trust.

Every later deploy needs `STRAAPP_OVERLAY=lan` too; without it, `deploy.sh` applies the production overlay.

### With minikube instead of k3s

If the server already runs minikube, use it instead of `bootstrap.sh`. Straapp gets its **own minikube
profile**, `straapp` (its own cluster and node), so it runs next to another app on the same server, such
as CryptoTrader on the profile `minikube`. Both are reached on the same server address, on different ports:

| App | Minikube profile | Address |
| --- | --- | --- |
| CryptoTrader | `minikube` (`minikube.service`, forward on 8443) | `https://192.168.1.100:8443` |
| Straapp | `straapp` (`minikube@straapp.service`, `straapp-forward@8450.service`) | `http://192.168.1.100:8450` |

Everything runs as the user that runs minikube (the setup asks for sudo where needed). `deploy.sh`,
`import-db.sh` and `create-secrets.sh` notice minikube by themselves and always use the profile
`STRAAPP_MINIKUBE_PROFILE` (default `straapp`) with its kubectl context of the same name, never the
default profile or kubectl's current context, so they can't touch CryptoTrader's cluster.

**First time** (Straapp not yet on this server; if it already runs on the profile `minikube`, see
*Moving from the shared cluster* below instead), on the server:

```bash
scp -r infra you@192.168.1.100:~/straapp-infra
ssh you@192.168.1.100
cd ~/straapp-infra/server && chmod +x *.sh
./minikube-setup.sh            # creates and starts the profile, forwards port 8450 (asks for sudo)
./create-secrets.sh
exit
```

`minikube-setup.sh` is safe to run again. It:

- starts the profile (`minikube -p straapp start --driver=docker --keep-context`) with
  `STRAAPP_MINIKUBE_CPUS` (default 2) and `STRAAPP_MINIKUBE_MEMORY` (default `3g`); `--keep-context` leaves
  kubectl's current context alone. Changing the size of an existing profile needs `minikube delete -p straapp`;
- installs `minikube@.service` and enables `minikube@straapp`, which starts the profile at boot. It never
  changes the profile `minikube` or `minikube.service`;
- installs `straapp-forward@8450.service` (socat; `./minikube-setup.sh 8451` for another port), which forwards
  the port to the web app on node port 30080. It looks up the node's address every time it starts, so it
  survives `minikube delete`. Ports 443 and 8443 (CryptoTrader) and ports another program listens on are refused;
- if ufw is active, opens the port only for `LAN_CIDR` (default `192.168.1.0/24`);
- removes the older `straapp-forward.service` (port 80, with the node address fixed at install time);
- prints the address and asks `/api/version` (no answer before the first deploy is normal).

`./minikube-setup.sh --uninstall 8450` removes the forward, its firewall rule and, once no other port is
forwarded, `minikube@straapp` (which stops the profile). The profile and its data stay; `minikube delete -p
straapp` removes them for good. `--print-unit forward` or `--print-unit minikube` only prints a unit.

Then from your machine, with the `minikube` overlay. It has no ingress; the web app listens on node port 30080:

```bash
STRAAPP_OVERLAY=minikube ./infra/deploy.sh you@192.168.1.100
PGPASSWORD=... ./infra/import-db.sh you@192.168.1.100
```

Open `http://192.168.1.100:8450` (with another port, `STRAAPP_PORT=8451` makes `deploy.sh` print the right
address). Set Strava's **Authorization Callback Domain** to the server's IP without the port, `192.168.1.100`.
On the server, `kubectl` is `minikube -p straapp kubectl -- --context straapp`, e.g.
`minikube -p straapp kubectl -- --context straapp -n straapp get pods`; the forward's log is
`journalctl -u straapp-forward@8450`.

**After a reboot** nothing needs doing by hand: docker starts, then `minikube@straapp` starts the profile
(after `minikube.service` for CryptoTrader, if there is one; it tries again every 30 seconds if a start
fails), the pods come back with their data, and `straapp-forward@8450` (`After=` and
`Requires=minikube@straapp.service`, and started again with it) looks up the node's address and forwards
again. Give it a few minutes. If something is missing: `systemctl status minikube@straapp
straapp-forward@8450`.

**Moving from the shared cluster.** If Straapp already runs in the namespace `straapp` on the profile
`minikube` (CryptoTrader's cluster, set up with the old `minikube-expose.sh`), `minikube-move.sh` copies it
to the new profile. It asks before each change (`--yes` skips the questions), can run again, and never
changes or deletes anything on the old profile. The order matters: Postgres takes its password only when it
first creates its data, so the secrets have to be on the new profile **before** the first deploy there.

1. On the server, `./minikube-setup.sh`: the new profile and its services. It also removes the old
   `straapp-forward.service`, so the old copy is no longer reachable on port 80 (its data stays).
2. On the server, `./minikube-move.sh secrets`: copies `straapp-postgres` and `straapp-api` (same database
   password, Strava keys and signing key) without printing them. Don't run `create-secrets.sh` on the new
   profile. If you already did and deployed, the script tells you to delete the new (still empty)
   namespace and start this step again.
3. From your machine, `STRAAPP_OVERLAY=minikube ./infra/deploy.sh you@192.168.1.100`.
4. On the server, `./minikube-move.sh database`: checks that the new database runs and asks (Enter or
   `--yes` means yes) whether to stop the old API meanwhile, since both would sync with Strava with the same
   tokens. That is the only change it makes on the old profile, and it prints how to undo it
   (`scale deployment/straapp-api --replicas=1` with `--context minikube`). It then stops the new API, streams
   `pg_dump` from the old cluster into `pg_restore` on the new one, starts the API again and compares the row
   counts of the main tables. If the copy fails, or a count fails or differs, it says so and exits with an
   error: the move is not verified, so don't delete anything; fix the cause and run it again.
5. Open `http://192.168.1.100:8450` and log in with Strava. Strava's callback domain stays `192.168.1.100`.
6. Only when that works, remove the old copy by hand (the script prints these, it doesn't run them).
   Deleting the namespace deletes the old database for good, so keep a dump of it first:

   ```bash
   minikube -p minikube kubectl -- --context minikube -n straapp exec statefulset/straapp-postgres -- \
     sh -c 'pg_dump --format=custom -U "$POSTGRES_USER" -d straapp' > ~/straapp-old-$(date +%F).dump
   minikube -p minikube kubectl -- --context minikube delete namespace straapp
   ```

   and, if it still exists, `sudo systemctl disable --now straapp-forward.service`. CryptoTrader keeps
   running on its profile throughout.

## Moving your local database to the server

Strava allows about 100 requests per 15 minutes and 1,000 a day, and each activity takes several, so
syncing a whole history takes days. If your local database already has it, copy it over. The server's
sync skips every activity it already has and fetches only newer ones. The database holds only your
Strava data, no passwords or tokens, so it works on the server as is.

Stop the local API first, then from the repository root in Git Bash:

```bash
PGPASSWORD=<your local postgres password> ./infra/import-db.sh root@<server>
```

It dumps the local database (`localhost`, user `postgres`, database `straapp`; set `LOCAL_DB` to a
connection string like `"host=localhost port=5432 user=postgres dbname=straapp"` for another one),
asks before going on, then on the server stops the API, **replaces the whole database**, and starts
the API again. The API applies newer migrations on start, so a dump from an older version of the app
is fine. If the import stops halfway, the API stays stopped; run the script again.

Then log in on the web app. About a minute later the sync starts and fetches only what's missing.

## Day to day

**Deploying a change:** commit it, then `./infra/deploy.sh root@<server>`. Each deploy is tagged with
the version from `VERSION` and the commit, e.g. `0.4.0-3b5a265` (uncommitted changes add a `-dirty-<time>`
suffix), so Kubernetes always sees a new image. `deploy.sh` warns, but goes on, when you deploy from a
branch other than `main` or with uncommitted changes.

**Which version is running:** `curl https://<your domain>/api/version` (no login needed) answers e.g.
`{"version":"0.4.0","commit":"3b5a265","builtAt":"2026-12-20T10:15:30+00:00"}`; `deploy.sh` prints the
command at the end. The images get the version as build arguments (`APP_VERSION`, `GIT_COMMIT`,
`BUILD_TIMESTAMP`); an image built without them reports `0.0.0`.

**Rolling back:** check out the older commit and deploy it: `git checkout <sha> && ./infra/deploy.sh
root@<server>`, then `git checkout main`.

On the server:

```bash
kubectl -n straapp get pods                         # is everything running?
kubectl -n straapp logs deploy/straapp-api -f       # API logs (sync progress, errors)
kubectl -n straapp logs deploy/straapp-ui           # nginx logs
kubectl -n straapp rollout restart deploy/straapp-api
kubectl -n straapp get certificate                  # HTTPS certificate status
kubectl -n straapp describe pod <name>              # why is a pod not starting?
sudo k3s crictl rmi --prune                         # free disk from old images now and then
```

**Every API restart ends the Strava session**, including each deploy: the API keeps it in memory. Log in
again on the web app; the scheduled sync resumes about a minute later.

## Optional pre-push hook (version check)

CI fails a push to `main` or `develop` (and a PR to `main`) that doesn't raise `VERSION`; a PR to
`develop` only needs a consistent version (the reviewer bumps it before merging). To catch that before it leaves your
machine, install the optional git hook once per clone (Git Bash, WSL or Linux):

```bash
bash infra/install-hooks.sh              # writes .git/hooks/pre-push
bash infra/install-hooks.sh --uninstall  # removes it again
```

Nothing installs it automatically. The script writes only `.git/hooks/pre-push` and does not change
`core.hooksPath` or any other git setting; it won't overwrite (or remove) a pre-push hook it didn't
install unless you add `--force`.

On a push to `main` or `develop` the hook runs `infra/scripts/version/check-version.sh --base <remote
commit> --head <pushed commit>` and stops the push if the version is not higher than on the remote
(raise it with `bash infra/scripts/version/bump-version.sh minor` or `patch`). A branch that is new on the
remote only needs a consistent version. Other branches, such as `feature/*`, are not checked; deleting a
branch, or a remote commit you haven't fetched yet, skips the check with a message (run `git fetch` and
push again). Skip the hook once with `git push --no-verify`.

## Backups

A CronJob dumps the database every night at 03:00 into the `straapp-backups` volume and keeps 14 days.
A backup on the same disk doesn't protect against losing the disk, so copy the dumps elsewhere now and then.

```bash
kubectl -n straapp create job --from=cronjob/straapp-postgres-backup backup-now   # back up right now
kubectl -n straapp logs job/backup-now                                          # lists the backups

# Copy the newest dump to your machine (it lives in a local-path volume on the server):
sudo ls /var/lib/rancher/k3s/storage/ | grep straapp-backups
sudo cp /var/lib/rancher/k3s/storage/<that folder>/straapp-<date>.sql.gz ~
```

Restore a dump. This replaces what's in the database:

```bash
kubectl -n straapp scale deploy/straapp-api --replicas=0
gunzip -c straapp-<date>.sql.gz | kubectl -n straapp exec -i statefulset/straapp-postgres -- \
  sh -c 'psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d straapp -c "DROP SCHEMA public CASCADE; CREATE SCHEMA public;" && psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d straapp'
kubectl -n straapp scale deploy/straapp-api --replicas=1
```

## Secrets

The secrets live only in the cluster. See them with `kubectl -n straapp get secrets`.

- **New Strava keys:** run `./create-secrets.sh --replace`. This also makes a new database password, which
  locks the API out of the existing database. To change only the Strava keys:

  ```bash
  kubectl -n straapp create secret generic straapp-api --dry-run=client -o yaml \
    --from-literal=strava-client-id=<id> --from-literal=strava-client-secret=<secret> \
    --from-literal=auth-signing-key="$(kubectl -n straapp get secret straapp-api -o jsonpath='{.data.auth-signing-key}' | base64 -d)" \
    | kubectl apply -f -
  kubectl -n straapp rollout restart deploy/straapp-api
  ```

- **Everyone logged out:** a new `auth-signing-key` invalidates every login token.
