# Deployment

Trace ID: TRC-DEPLOY-001


> **Hosting topology is decided in [ADR-0008](../adr/0008-cloud-hosting-and-cloudflare-edge.md)**
> (Cloud Hosting & Cloudflare Edge, amended §3/§4 2026-06-09): single VPS + Podman Compose
> (isolated staging/prod), **Cloudflare Tunnel** at the edge (no inbound ports; WebSocket for
> Blazor Server), **GHCR private registry — image built off-prod, VPS pull-based deploy**,
> **no GitHub Actions — build/deploy are direct `podman` / `podman-compose` commands**, and
> self-hosted Postgres with nightly `pg_dump` → Cloudflare R2. Traefik is not required while
> a single web container sits behind the tunnel. Implementation: epic #715.

## Stack

- Podman
- Podman Compose
- Cloudflare
- Traefik
- PostgreSQL

## Environments

- Local
- Demo
- Staging
- Production

Each stage pairs a **compose file** (topology) with an **application-config profile** (non-secret
settings) and the host **`.env`** (secrets). `ASPNETCORE_ENVIRONMENT` ties them together:

| Stage | Compose file | `ASPNETCORE_ENVIRONMENT` | Config profile |
|-------|--------------|--------------------------|----------------|
| Local | `compose.yaml` | `Development` | `appsettings.Development.json` |
| Demo | `compose.demo.yaml` | `Demo` | `appsettings.Demo.json` |
| Staging | `compose.staging.yaml` | `Staging` | `appsettings.Staging.json` |
| Production | `compose.prod.yaml` | `Production` | `appsettings.Production.json` |

Profiles inherit `appsettings.json` and override only what differs per stage (Serilog minimum
levels are quieter in Production, more verbose in Staging). They contain **no secrets** —
connection strings and `Auth__*` come from the host `.env` (template: `.env.example`).

## Local Development

The compose lifecycle for the build-from-source environments (`local`, `demo`) is driven by
`dev.ps1` commands (ADR-0008: deployment is command-driven, no GitHub Actions):

```sh
./dev.ps1 local-up    # build + start the local stack (web on :8080)
./dev.ps1 local-down  # stop (containers + network; DB volume kept)
./dev.ps1 demo-up     # build + start the seeded demo stack (web on :8081)
./dev.ps1 demo-down   # stop the demo stack
./dev.ps1 demo-reset  # down -v (drop DB volume) + rebuild + reseed
```

Internally `dev.ps1` calls `podman-compose -f <compose-file> up -d --build` (up) and
`podman-compose -f <compose-file> down [-v]` (down/reset); migrations apply on web start.
The build/test/hook stages (`fast`, `ci`, `build`, `test`, `coverage`, `integration`, `format`,
`setup`, `tools`) also live in `dev.ps1`.

### Observability dashboard

`compose.yaml` and `compose.demo.yaml` include a standalone **.NET Aspire dashboard**
(`mcr.microsoft.com/dotnet/aspire-dashboard`) — an OTLP sink and trace/metric/log viewer (no Aspire
AppHost). It comes up automatically with the stack (`deploy run`/`reset` runs the whole compose file),
so a developer gets telemetry with no extra steps. The `web` service exports OpenTelemetry to it via
`Observability__OtlpEndpoint=http://aspire-dashboard:18889` (maps to the `Observability:OtlpEndpoint`
app-config key read by `ObservabilityExtensions`).

- Dashboard UI: **`http://localhost:18888`** (local) · **`http://127.0.0.1:18890`** (demo — distinct
  port so demo and local run side by side).
- Auth: `DOTNET_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS=true` — anonymous, acceptable because both stacks
  are local and not internet-exposed.

**Staging (#2099):** `compose.staging.yaml` also runs the dashboard, but never anonymously — an
unsecured dashboard must never be internet-exposed with tenant telemetry. Two layers gate it:

1. **Network/identity** — the `flowos-dashboard.mykhalchenko.org` hostname is a separate Cloudflare
   Access application (Zero Trust → Access → Applications), same allow-list policy as the staging app
   hostname (see [Access](#access-staging-only)). The tunnel's public-hostname route for this
   subdomain maps to the `aspire-dashboard` container (configured on the Cloudflare side, alongside
   the existing staging app route — not in this repo).
2. **App-level auth** — `Dashboard__Frontend__AuthMode=BrowserToken` (a fixed shared token via
   `ASPIRE_DASHBOARD_BROWSER_TOKEN`, rather than the dynamically-generated per-restart token printed
   to container logs) and `Dashboard__Otlp__AuthMode=ApiKey` (`ASPIRE_DASHBOARD_OTLP_API_KEY`) gate
   the OTLP ingestion port, since that's a service-to-service call Cloudflare Access doesn't cover.
   The `web` service sends the matching key via `Observability__OtlpApiKey` (`x-otlp-api-key` header).

See [`operations/deploy-env-reference.md`](../operations/deploy-env-reference.md) for both secrets'
exact env var names. **Production still has no hosted dashboard** unless separately requested —
`compose.prod.yaml` must not gain this service without the same two-layer gating.

Traces export today; metrics and logs follow once the app-side OpenTelemetry pipeline is completed
(see issue #1002).

## Demo

A self-contained, reproducible stack with synthetic data — for walkthroughs and manual exploration,
not a shared/internet-exposed environment. Defined by `compose.demo.yaml` (web on `:8081`, Postgres
on `127.0.0.1:5433`, isolated `flowos_demo_pgdata` volume — runs alongside `local-up`).

```sh
./dev.ps1 demo-up      # build + start (applies migrations, seeds the `demo` profile)
./dev.ps1 demo-reset   # drop the demo DB volume, rebuild, reseed from scratch
./dev.ps1 demo-down    # stop
```

Migrations apply on web start (`FLOWOS_APPLY_MIGRATIONS=true`) and `FLOWOS_SEED_PROFILE=demo` runs
the scenario seeding — a `demo-studio` tenant with published Content Hub pages (fixed Bogus seed, so
a reset reproduces the same data). See [test data & environments](../process/test-data-and-environments.md).

## Staging

- Production-like topology and data safety controls.
- Mandatory smoke tests and migration validation.

## Production

- Cloudflare at edge (TLS/WAF/rate limits).
- Traefik for internal routing/termination patterns where applicable.
- PostgreSQL as primary transactional store.

## Host provisioning (VPS)

The VPS runs each environment as a self-contained Podman Compose stack
(`compose.staging.yaml`, `compose.prod.yaml`). The image is built off-prod and pushed to a single
GHCR package (`ghcr.io/dmykhalchenko/flowos-web`); the VPS **pulls** it by tag or digest and never
builds — no GitHub Actions (ADR-0008 §3/§4). Staging and production are isolated (separate named
volumes and DB), and nothing binds to a public port: Cloudflare Tunnel (`cloudflared`, added in
#720) reaches `web` on `127.0.0.1`.

The tunnel terminates TLS and forwards **plain http** to the container, so the app only knows the
browser used https from the `X-Forwarded-Proto` header. `Program.cs` registers
`UseForwardedHeaders()` as the first middleware for exactly that reason (#3345); without it every
absolute URL the app generates is `http://`, and the OAuth challenge builds an `http://` `redirect_uri`
that Facebook refuses outright. `KnownIPNetworks`/`KnownProxies` are cleared because `cloudflared` is
a separate container — the ASP.NET default (loopback only) rejects its podman-network address and
silently ignores the header. That is safe here precisely because `web` is published on
`127.0.0.1:8080` and is unreachable except through the tunnel; a topology that exposes `web`
directly must revisit it. `X-Forwarded-For` is deliberately not processed — see the note in
`Program.cs`.

The per-IP rate-limit policies (`SecurityExtensions.AddFlowOsRateLimiting`: "anonymous",
"authenticated" fallback, "conversion") key on the tunnel-supplied `CF-Connecting-IP` header instead,
with a fallback to `Connection.RemoteIpAddress` for local dev where the header is absent (#3347).
Without this every visitor behind the tunnel shared one partition, so the caps applied site-wide
rather than per visitor.

### One-time setup

1. Install Podman + podman-compose; enable **rootless** Podman for the deploy user
   (`loginctl enable-linger <user>` so containers survive logout).
2. Firewall: allow SSH only. **No inbound app/DB ports** — egress-only Cloudflare Tunnel fronts
   the app; Postgres is internal to the compose network (prod has no host port).
3. **Get the repo and the compose files onto the host — the VPS has no .NET SDK and never
   builds anything.** Clone the FlowOS repo (or `rsync` the working tree from the dev host —
   avoid a GitHub credential on the VPS). Excluding `bin/`, `obj/`, and `.flowos-tooling/`
   keeps the transfer small; `.git` is only needed if you want git-derived tags.

   ```sh
   # on the VPS — minimal clone for compose files only:
   git clone --depth 1 https://github.com/dmykhalchenko/FlowOS.git /srv/flowos
   ```

   Run all `podman-compose` commands **from the repo root** (where the compose files live).
4. Authenticate Podman to GHCR so the VPS can pull the private image:

   ```sh
   echo "$GITHUB_TOKEN" | podman login ghcr.io -u <github-username> --password-stdin
   ```

   `GITHUB_TOKEN` must have `read:packages` scope. Store it in the host `.env` (see below);
   never commit it. Re-run after token rotation.

5. Create a gitignored `.env` in the repo root with the **deployment secrets** that
   podman-compose and cloudflared read (these cannot live in committed `appsettings*.json`).
   Copy the committed template and fill it in:

   ```sh
   cp .env.example .env   # then edit: POSTGRES_PASSWORD, CLOUDFLARE_TUNNEL_TOKEN, R2_*, Auth__*, payment provider tokens
   ```

   `.env.example` enumerates every key (Postgres, image/runtime, Cloudflare tunnel, R2 backups,
   payment provider tokens, and the optional `Auth__*` JWT/social-login secrets the web container
   reads). Auth and payment secrets are passed through to the container as environment variables
   (`__` is the .NET config-section separator), so an unset `Auth__Jwt__SigningKey` keeps the JWT
   API scheme off and an unset provider token keeps that payment provider unconfigured.

> **Config vs secrets.** Application configuration lives in `appsettings.json` and the per-stage
> profiles `appsettings.Production.json` / `appsettings.Staging.json` / `appsettings.Demo.json`
> (selected by `ASPNETCORE_ENVIRONMENT`; env vars override per the .NET convention). Those files
> hold **non-secret** config only — Serilog log levels, `AllowedHosts`, `Security:AllowedOrigins`.
> The host `.env` holds **only** the deployment secrets (template: `.env.example`) — values
> consumed by compose/cloudflared and the `Auth__*` / `ConnectionStrings__*` / payment-provider
> overrides, never committed. `GITHUB_TOKEN` (for the `gh` CLI on the dev machine) is a
> dev-machine env var. On the VPS a separate `GITHUB_TOKEN` with **`read:packages` scope only**
> is required for `podman pull` from GHCR — store it in the host `.env` (gitignored, never
> committed).

### Payment provider secrets (TRC-MONO-001; ADR-0009)

Both payment providers are configured exclusively via the host `.env`. Neither key belongs in
`appsettings*.json` or any committed file.

| Variable | Provider | How to obtain | Notes |
|----------|----------|---------------|-------|
| `LiqPay__PrivateKey` | LiqPay | Merchant cabinet → API keys | Use sandbox key for Staging |
| `Monobank__Token` | monobank Acquiring | `op.monobank.ua` merchant cabinet (prod); test token from `api.monobank.ua/personal/auth/request` (no terminal required) | Passed as `X-Token` header to `api.monobank.ua`; prod token requires merchant cabinet activation |

The .NET configuration system maps `Monobank__Token` (env var) → `Monobank:Token` (config key).
The infrastructure layer reads this via `configuration["Monobank:Token"]` and sets it as the
`X-Token` header on the `MonobankApiClient` HTTP client. An empty or missing token leaves
monobank invoice creation unconfigured — the endpoint returns a domain error on first use.

> **Never commit payment tokens.** Both keys are secrets. They must never appear in
> `appsettings*.json`, compose files, or any git-tracked file. Store them only in the
> gitignored host `.env`. See [ADR-0009](../adr/0009-hosting-region-and-ua-bank-integration.md)
> for the decision rationale on hosting region and UA bank integration.

### Tool-managed secrets (SOPS + age) — optional, recommended over plaintext `.env`

Instead of (or alongside) the plaintext host `.env`, secrets can be **versioned encrypted-in-repo**
with [SOPS](https://github.com/getsops/sops) + age. Decryption runs manually on the host before
each deploy: `sops -d secrets/<env>.sops.env > .env` (or export each key). The age **private**
key lives only on the host (`SOPS_AGE_KEY_FILE`), never in the repo. If `secrets/<env>.sops.env`
is absent, the host `.env` is used directly. GitHub Actions secrets and Cloudflare Workers secrets
do **not** fit this VPS + Podman-pull model — SOPS is the in-repo alternative.

**One-time per deploy host:**
1. Install `sops` + `age`; generate a key: `age-keygen -o ~/.config/sops/age/keys.txt` and
   `export SOPS_AGE_KEY_FILE=~/.config/sops/age/keys.txt`.
2. Create `.sops.yaml` at the repo root (committed — selects encryption recipients; not needed to
   decrypt):
   ```yaml
   creation_rules:
     - path_regex: secrets/.*\.sops\.env$
       age: age1your_public_key
   ```

**Author / validate (values are never printed):**
```sh
sops secrets/<env>.sops.env       # opens in $EDITOR with encryption/decryption transparent
sops -d secrets/<env>.sops.env | grep -o '^[^=]*'   # list key NAMES only
```

The dotenv file uses `Key__Sub` = .NET config `Key:Sub`. The full, authoritative list of every
deploy variable (secrets vs settings, container vs host, and a ready-to-paste dotenv block) is
in [`operations/deploy-env-reference.md`](../operations/deploy-env-reference.md) — including the
payment (`LiqPay__PrivateKey`, `Monobank__Token`), Telegram (`Telegram__WebhookBaseUrl`), and SEO
keys. **Only the SOPS-encrypted `secrets/<env>.sops.env` is committed; never a plaintext secrets file.**

### Deploy (build off-prod → GHCR → VPS pull)

> **Staging deploys are automated.** The flowos-ops daemon (`MainBranchDeployService`) triggers a
> `deploy-staging` pipeline on every merge to `main`: builds the image, pushes to GHCR, pulls on
> the VPS, and restarts the web container. No manual steps 1–2 are needed for staging.
> Production promotion (step 3) remains manual.

**Step 1 — build and push (run on developer machine, not on the VPS):**

```sh
# derive tag from git
TAG=$(git describe --tags --dirty 2>/dev/null || git rev-parse --short HEAD)
podman build -t ghcr.io/dmykhalchenko/flowos-web:$TAG -f Containerfile .
podman push ghcr.io/dmykhalchenko/flowos-web:$TAG
# record the digest printed by push for promotion:
podman inspect --format '{{index .RepoDigests 0}}' ghcr.io/dmykhalchenko/flowos-web:$TAG
```

**Step 2 — deploy to staging (automated; manual fallback below):**

```sh
# pre-deploy backup (skip on first-ever deploy — no DB yet):
pg_dump -U flowos -h localhost flowos | gzip > backup-$(date +%Y%m%d-%H%M%S).sql.gz

# stop and remove web + cloudflared (podman-compose doesn't support --force-recreate):
docker stop flowos_cloudflared_1 flowos_web_1 2>/dev/null
docker rm flowos_cloudflared_1 flowos_web_1 2>/dev/null

# pull latest image (FLOWOS_IMAGE_TAG must be set in ~/flowos/.env):
docker pull ghcr.io/dmykhalchenko/flowos-web:latest

# bring the stack back up:
cd ~/flowos && FLOWOS_APPLY_MIGRATIONS=true docker compose -f compose.staging.yaml up -d
```

> **Automated staging deploys already do this.** The daemon's main-merge-triggered pipeline
> (`DeployStepBuilder.BuildStagingDeploySteps`, flowos-ops) forces `FLOWOS_APPLY_MIGRATIONS=true`
> on every deploy, independent of whatever static value sits in the VPS `.env` — that env value
> silently drifted to `false` once (flowos-ops#300), leaving a real migration unapplied until a
> query hit the missing relation at runtime. The manual command above still needs the flag
> explicit for the same reason; it's shown here for the manual/break-glass path only.

```sh
# verify health:
curl -f http://localhost:8080/health/ready
```

**Step 3 — promote staging digest to production (run on VPS):**

```sh
# promotion-by-digest: the same image, no rebuild — guaranteed identity
podman pull ghcr.io/dmykhalchenko/flowos-web@sha256:<digest>
# stop + remove web + cloudflared first, else `up -d` keeps the old image (deploy-lag):
podman stop flowos_web_1 flowos_cloudflared_1 2>/dev/null; podman rm flowos_web_1 flowos_cloudflared_1 2>/dev/null
FLOWOS_IMAGE_TAG=ghcr.io/dmykhalchenko/flowos-web@sha256:<digest> \
  FLOWOS_APPLY_MIGRATIONS=true \
  podman-compose -f compose.prod.yaml up -d
```

Validate a compose file locally without deploying: `podman-compose -f compose.prod.yaml config`.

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
  edge TLS. Set SSL/TLS mode to **Full (strict)** (origin cert is Cloudflare-issued, so strict is safe).

### HTTPS enforcement and HSTS (TRC-SEC-HTTPS-001)

Configure these once in the Cloudflare dashboard — zone `mykhalchenko.org` — under
**SSL/TLS → Edge Certificates**:

| Setting | Value | Why |
|---------|-------|-----|
| **Always Use HTTPS** | On | HTTP requests at the edge are 301-redirected to HTTPS before reaching the tunnel. |
| **HTTP Strict Transport Security (HSTS)** | `max-age=31536000; includeSubDomains` | Instructs browsers never to use plain HTTP for this zone. Enable `preload` only after observing the header in production (preload list removal takes months). |
| **Minimum TLS Version** | TLS 1.2 | Drops TLS 1.0/1.1; compatible with all modern clients. |

> **Defence-in-depth:** `SecurityHeadersMiddleware` also sets `Strict-Transport-Security` on every
> non-Development response (see `src/Web/FlowOS.Web/Middleware/SecurityHeadersMiddleware.cs`), so
> HSTS is sent even if origin is reached without the Cloudflare proxy.

### WAF / rate-limiting

- Enable the free **Managed Ruleset** + a baseline **rate-limiting** rule on the app hostname.
- Advanced WAF / bot management is **Cloudflare Pro** ($) — a flagged upgrade, not required for MVP.

### Access (staging only)

- Zero Trust → **Access → Applications**: add the **staging** hostname, policy = allow specific
  emails / IdP group. Production stays public. This keeps staging private without app changes.
- **Bypass policies (required)** — machine-to-machine callbacks cannot pass an Access login, so add
  path-scoped **Bypass** apps (more specific than the host app, so they win):
  `/telegram/webhook` (Telegram → per-studio webhook), `/api/telegram/miniapp/auth` (Mini App
  `initData`), `/payments/callback` (LiqPay), `/payments/mono/callback` (Monobank). Each endpoint
  still enforces its own authenticity (per-studio `secret_token`, `initData` / signature checks), so
  the bypass only removes the Access gate. See `docs/operations/telegram-setup.md` → Access bypass.

### R2 (backups, and later media)

- Create an **R2 bucket** (e.g. `flowos-backups`) and a scoped API token; put the keys in `.env`
  (`R2_*`). Used by the nightly backup cron (see **Backups & restore**).
  R2 has no egress fee.

### Verify

- After `podman compose -f compose.<env>.yaml up -d`, browse the public hostname: an interactive
  Blazor page must work (WebSocket circuit established) with no origin port exposed, and the
  staging hostname must prompt Cloudflare Access.

## Migrations

- Migrations are explicit deployment step.
- Pre-check backups and rollback path before applying.

### M6 Trust Ledger Rewrite Gate (TRC-TRUST-LEDGER-001)

The M6 rewrite migrations drop `current_milestone`, re-shape entries to `TrustSubjectRef`, and add
`weight_version`. These changes are **breaking once real ledger entries exist** — the ledger is
append-only and immutable (invariant 6), so historical entries can never be re-derived.

**This gate must be verified and sign-off recorded before any M6 rewrite migration is applied to
staging or production.** The migration PRs (Tasks 1/3/4 under Epic #1078) must reference this gate
as a precondition.

#### Verification procedure

Run the following read-only check on the target environment from the VPS deploy directory:

```sh
# Staging
scripts/ops/m6-trust-ledger-data-gate.ps1 -Env staging

# Production
scripts/ops/m6-trust-ledger-data-gate.ps1 -Env production
```

The script wraps:
```sh
podman compose -f compose.<env>.yaml exec -T db \
  psql -U flowos -d flowos -t -c \
  "SELECT count(*) FROM practitioner.trust_ledger_entries;"
```

#### Go / No-go criteria

| Result | Action |
|--------|--------|
| `count = 0` | **Proceed.** Record the output as evidence in the migration PR. |
| `count > 0` | **STOP.** Real entries exist — the rewrite cannot be applied as a clean drop. Open a DEC and plan a data-migration path before proceeding. |

#### Sign-off record

Before the rewrite migration reaches any shared environment, add an entry to the migration PR
under `## Validation`:

```
M6 data gate — trust_ledger_entries count:
  staging:    0  (verified YYYY-MM-DD HH:MM UTC)
  production: 0  (verified YYYY-MM-DD HH:MM UTC)
Sign-off: <name>
```

#### Escalation (count > 0)

1. Do not apply the rewrite migration.
2. Open a DEC in `docs/domain/decision-log.md` with title "M6 ledger rewrite blocked — real entries exist".
3. Assess the entries: are they test/seed data that can be discarded (re-evaluate go-live gate G0), or production data requiring a migration strategy?
4. Design a forward-only data migration (new columns + backfill) instead of the planned drop-and-reshape approach.
5. Reference the DEC in the migration PR before re-attempting.

## Rollback

- Application rollback and DB rollback strategy must be documented per release.
- Prefer forward-fix for risky data migrations unless safe rollback exists.

## Backups & restore (Postgres → R2)

Backups use `pg_dump` and upload to Cloudflare R2 via `rclone` or `aws s3 cp` (with R2
endpoint) when `R2_*` is set in the host `.env`. Object key:
`backups/<env>/<env>-<yyyyMMdd-HHmmss>.sql.gz`.

- **Pre-deploy:** take a `pg_dump` before each deploy (skip only on the very first deploy to a fresh host).
- **Nightly:** schedule via host cron. Example crontab:

  ```cron
  30 3 * * *  cd /srv/flowos && pg_dump -U flowos -h localhost flowos | gzip | \
    aws s3 cp - s3://flowos-backups/backups/production/production-$(date +%Y%m%d-%H%M%S).sql.gz \
    --endpoint-url https://<R2_ACCOUNT_ID>.r2.cloudflarestorage.com
  ```

  (R2 upload is best-effort: a failed upload keeps the local dump, never aborts a deploy.)

### Restore

1. Identify the dump: list R2 keys via `aws s3 ls s3://flowos-backups/backups/<env>/` or pull a local file.
2. Bring the DB up (without the web app): `podman compose -f compose.<env>.yaml up -d db`.
3. Restore (plain SQL dump): `cat <dump>.sql | podman compose -f compose.<env>.yaml exec -T db psql -U flowos -d flowos`.
4. Start the app: `podman compose -f compose.<env>.yaml up -d`; verify `/health/ready`.
5. Prefer **forward-fix** for risky data migrations; restore only when the data-loss window is acceptable.

> Test-restore at least once into a throwaway DB and record the result, so the path is proven before it's needed.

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
