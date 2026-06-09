# Deployment

> **Hosting topology is decided in [ADR-0008](../adr/0008-cloud-hosting-and-cloudflare-edge.md)**
> (Cloud Hosting & Cloudflare Edge): single VPS + Podman Compose (isolated staging/prod),
> **Cloudflare Tunnel** at the edge (no inbound ports; WebSocket for Blazor Server), **no image
> registry — the image is built on the VPS from source**, **no GitHub Actions — build/deploy are
> `flowos-github` tool commands** run on the host, and self-hosted Postgres with nightly
> `pg_dump` → Cloudflare R2. Traefik is not required while a single web container sits behind the
> tunnel. Implementation: epic #715.

## Stack

- Podman
- Podman Compose
- Cloudflare
- Traefik
- PostgreSQL

## Environments

- Local
- Staging
- Production

## Local Development

- Run services via Podman Compose.
- Use environment-specific configuration and local secrets.

## Staging

- Production-like topology and data safety controls.
- Mandatory smoke tests and migration validation.

## Production

- Cloudflare at edge (TLS/WAF/rate limits).
- Traefik for internal routing/termination patterns where applicable.
- PostgreSQL as primary transactional store.

## Host provisioning (VPS)

The VPS runs each environment as a self-contained Podman Compose stack
(`compose.staging.yaml`, `compose.prod.yaml`), built **on the host from source** — no registry,
no GitHub Actions (ADR-0008). Staging and production are isolated (separate named volumes and
DB), and nothing binds to a public port: Cloudflare Tunnel (`cloudflared`, added in #720)
reaches `web` on `127.0.0.1`.

### One-time setup

1. Install Podman + podman-compose; enable **rootless** Podman for the deploy user
   (`loginctl enable-linger <user>` so containers survive logout).
2. Firewall: allow SSH only. **No inbound app/DB ports** — egress-only Cloudflare Tunnel fronts
   the app; Postgres is internal to the compose network (prod has no host port).
3. Clone the repo and publish the tool: `./dev.ps1 tools` then `. ./scripts/tooling/activate.ps1`.
4. Create a gitignored `.env` in the repo root with the **deployment secrets** that
   podman-compose and cloudflared read (these cannot live in committed `appsettings*.json`):

   ```sh
   POSTGRES_USER=flowos
   POSTGRES_PASSWORD=...            # required
   POSTGRES_DB=flowos
   FLOWOS_IMAGE_TAG=               # optional; defaults flowos-web:latest (prod) / :dev (staging)
   CLOUDFLARE_TUNNEL_TOKEN=...      # cloudflared connector token (#720)
   R2_ACCOUNT_ID= R2_ACCESS_KEY_ID= R2_SECRET_ACCESS_KEY= R2_BACKUP_BUCKET=   # backups (#732)
   ```

> **Config vs secrets.** Application configuration lives in `appsettings.json` /
> `appsettings.{Environment}.json` (env vars override per the .NET convention). The host `.env`
> holds **only** the deployment secrets above — values consumed by compose/cloudflared, never
> committed. The CLI's `GITHUB_TOKEN` (for `flowos-github`/`gh`) is a dev-machine env var.

### Deploy (build-on-VPS)

```sh
git pull                                   # target ref
flowos-github deploy build                 # → flowos-web:<version>, :latest/:dev (podman build)
# explicit migration + backup are run by `flowos-github deploy run --env <env>` (#721)
FLOWOS_IMAGE_TAG=flowos-web:latest \
  podman compose -f compose.prod.yaml up -d
```

Validate a compose file locally without deploying: `podman compose -f compose.prod.yaml config`.

## Cloudflare edge

Cloudflare is the only path to the origin (ADR-0008). The `cloudflared` connector in each
compose stack dials **out** to Cloudflare, so the VPS needs **no inbound app ports**. All of the
following is configured in the Cloudflare dashboard against the domain; the only secret on the
host is the tunnel token (`CLOUDFLARE_TUNNEL_TOKEN` in `.env`).

### Tunnel (per environment)

1. Zero Trust → **Networks → Tunnels → Create tunnel** (remotely-managed). Create one tunnel per
   environment (e.g. `flowos-prod`, `flowos-staging`).
2. Copy the connector **token** into the host `.env` as `CLOUDFLARE_TUNNEL_TOKEN`. `cloudflared`
   runs from the compose stack and connects automatically.
3. Add a **Public Hostname** route: `app.example.com` (prod) / `staging.example.com` →
   service **`http://web:8080`** (the internal compose service). Enable **WebSocket** (on by
   default) — required for Blazor Server SignalR circuits.

### DNS / TLS

- The tunnel route creates a proxied (orange-cloud) CNAME automatically; **Universal SSL** gives
  edge TLS. Set SSL/TLS mode to **Full**.

### WAF / rate-limiting

- Enable the free **Managed Ruleset** + a baseline **rate-limiting** rule on the app hostname.
- Advanced WAF / bot management is **Cloudflare Pro** ($) — a flagged upgrade, not required for MVP.

### Access (staging only)

- Zero Trust → **Access → Applications**: add the **staging** hostname, policy = allow specific
  emails / IdP group. Production stays public. This keeps staging private without app changes.

### R2 (backups, and later media)

- Create an **R2 bucket** (e.g. `flowos-backups`) and a scoped API token; put the keys in `.env`
  (`R2_*`). Consumed by the nightly `pg_dump` → R2 backup (wired in #721). R2 has no egress fee.

### Verify

- After `podman compose -f compose.<env>.yaml up -d`, browse the public hostname: an interactive
  Blazor page must work (WebSocket circuit established) with no origin port exposed, and the
  staging hostname must prompt Cloudflare Access.

## Migrations

- Migrations are explicit deployment step.
- Pre-check backups and rollback path before applying.

## Rollback

- Application rollback and DB rollback strategy must be documented per release.
- Prefer forward-fix for risky data migrations unless safe rollback exists.

## Health Checks

- `liveness`, `readiness`, dependency/deep checks.
- Deep diagnostics internal-only.

## Deployment Flow

1. Build artifacts
2. Run quality gates
3. Deploy to staging
4. Run smoke tests
5. Approve production rollout
6. Verify health and observability

## Constraint

- No Kubernetes in current architecture baseline.
