# Deployment

Trace ID: TRC-DEPLOY-001


> **Hosting topology is decided in [ADR-0008](../adr/0008-cloud-hosting-and-cloudflare-edge.md)**
> (Cloud Hosting & Cloudflare Edge, amended §3/§4 2026-06-09): single VPS + Podman Compose
> (isolated staging/prod), **Cloudflare Tunnel** at the edge (no inbound ports; WebSocket for
> Blazor Server), **GHCR private registry — image built off-prod, VPS pull-based deploy**,
> **no GitHub Actions — build/deploy are `flowos-github` tool commands**, and self-hosted
> Postgres with nightly `pg_dump` → Cloudflare R2. Traefik is not required while a single web
> container sits behind the tunnel. Implementation: epic #715.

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

The compose lifecycle for the build-from-source environments (`local`, `demo`) is owned by the
`flowos-github deploy` command surface — the tool is the single owner of run/deploy orchestration
(ADR-0008: deployment is tool-driven; `dev.ps1` holds no process logic).

```sh
flowos-github deploy run   --env local         # build + start the local stack (web on :8080)
flowos-github deploy down  --env local         # stop (containers + network; DB volume kept)
flowos-github deploy run   --env demo          # build + start the seeded demo stack (web on :8081)
flowos-github deploy down  --env demo          # stop the demo stack
flowos-github deploy reset --env <local|demo>  # down -v (drop DB volume) + rebuild + reseed
```

- `run`/`reset` for `local`/`demo` build from source via each compose file's `build:` directive
  (`up -d --build`); migrations apply on web start. `reset` drops the database volume and is **refused**
  for `staging`/`production` (a typed `deploy.reset_refused_for_registry_env` error).
- Each command accepts `--dry-run` to print the ordered plan without executing.
- `dev.ps1` keeps `local-up` / `local-down` / `demo-up` / `demo-down` / `demo-reset` as **thin wrappers**
  over these commands (muscle memory preserved; logic lives in the tool); `local` and `demo` are accepted
  as aliases for `local-up` / `demo-up`. The compose-up wrappers preflight the container runtime and fail
  with an actionable message when Podman/Docker is not running, rather than failing deep inside compose.
  The build/test/hook stages (`fast`, `ci`, `build`, `test`, `coverage`, `integration`, `format`, `setup`,
  `tools`) stay in `dev.ps1`.

### Observability dashboard (local / demo only)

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
- **Staging/production: the dashboard is deliberately NOT in `compose.staging.yaml` / `compose.prod.yaml`.**
  An unsecured, anonymous dashboard must never be internet-exposed with tenant data. If a hosted
  dashboard is ever wanted, it must be put behind Cloudflare Access (see [Access](#access-staging-only))
  and use authenticated mode — tracked separately.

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

### One-time setup

1. Install Podman + podman-compose; enable **rootless** Podman for the deploy user
   (`loginctl enable-linger <user>` so containers survive logout).
2. Firewall: allow SSH only. **No inbound app/DB ports** — egress-only Cloudflare Tunnel fronts
   the app; Postgres is internal to the compose network (prod has no host port).
3. **Get the repo and the tool onto the host — the VPS has no .NET SDK, so it never builds the
   tool either.** Two pieces must sit in the deploy working dir:
   - The **repo working tree including `.git`** — `deploy run` reads the compose files and derives
     the image version from git history. Clone it, or `rsync` it from the dev/CI host (the latter
     avoids putting a GitHub credential on the VPS). Excluding `bin/`, `obj/`, and
     `.flowos-tooling/` keeps the transfer small; `.git` must be kept.
   - The **`flowos-github` binary, published self-contained off-host** (on the dev/CI host) and
     copied over. `./dev.ps1 tools` / `activate.ps1` need the .NET SDK and must **not** run on the
     VPS:

     ```sh
     # on the dev/CI host (has the SDK):
     dotnet publish tools/FlowOS.Tools.GitHub/FlowOS.Tools.GitHub.csproj \
       -c Release -r linux-x64 --self-contained true \
       -p:PublishSingleFile=true -p:PackAsTool=false -o out/
     scp out/flowos-github <user>@<vps>:~/bin/flowos-github   # then: chmod +x ~/bin/flowos-github
     ```

   Run every `flowos-github deploy …` command **from the repo working dir** — its `.git` and
   compose files are required (or pass `--image-digest` to deploy a promoted image without git).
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
> overrides, never committed. The CLI's `GITHUB_TOKEN` (for `flowos-github`/`gh`) is a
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
with [SOPS](https://github.com/getsops/sops) + age. `flowos-github deploy run` decrypts them on the
host at deploy time and injects the values into the `podman compose up` environment, so the compose
`${VAR}` substitutions resolve. The age **private** key lives only on the host
(`SOPS_AGE_KEY_FILE`), never in the repo. Decryption is **graceful**: if `secrets/<env>.sops.env`
is absent, the host `.env` remains the fallback (no behaviour change). GitHub Actions secrets
(Actions-only) and Cloudflare Workers secrets (Workers-only) do **not** fit this VPS + Podman-pull
model — SOPS is the in-repo, tool-decrypted alternative.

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
flowos-github deploy secrets edit     --env <env>   # opens secrets/<env>.sops.env in $EDITOR via sops
flowos-github deploy secrets validate --env <env>   # decrypts + lists key NAMES only
```

The dotenv file uses `Key__Sub` = .NET config `Key:Sub`. The full, authoritative list of every
deploy variable (secrets vs settings, container vs host-tool, and a ready-to-paste dotenv block) is
in [`operations/deploy-env-reference.md`](../operations/deploy-env-reference.md) — including the
payment (`LiqPay__PrivateKey`, `Monobank__Token`), Telegram (`Telegram__WebhookBaseUrl`), and SEO
keys. Do **not** set `FLOWOS_IMAGE_TAG` / `FLOWOS_APPLY_MIGRATIONS` — `deploy run` computes those and
they win. **Only the SOPS-encrypted `secrets/<env>.sops.env` is committed; never a plaintext secrets
file.**

### Deploy (build off-prod → GHCR → VPS pull)

**Step 1 — build and push (run on developer machine, not on the VPS):**

```sh
flowos-github deploy build                 # builds chiseled OCI image, pushes to ghcr.io/<owner>/flowos-web:<version>
                                           # prints the image digest (sha256:…) — record it for promotion
```

**Step 2 — deploy to staging (run on VPS):**

```sh
# deploy run pulls the image by tag, runs pg_dump backup, migrates, compose up, health check
flowos-github deploy run --env staging
```

On the **first-ever** deploy to a fresh host the database container does not exist yet, so the
pre-migration `pg_dump` has nothing to dump — run the first deploy with `--skip-backup`. Every
subsequent deploy runs the backup normally.

**Step 3 — promote staging digest to production (run on VPS):**

```sh
# promotion-by-digest: pass the sha256 digest recorded in Step 1 — same image, no rebuild
flowos-github deploy run --env production --image-digest sha256:<digest>
```

The VPS has no .NET SDK; `deploy run` only does `podman pull ghcr.io/<owner>/flowos-web@sha256:<digest>` and `podman compose up`.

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
  (`R2_*`). Consumed by `flowos-github deploy backup` / `deploy run` (see **Backups & restore**).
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

Backups are tool-driven (`flowos-github`), uploaded to Cloudflare R2 when `R2_*` is set in the
host `.env`; otherwise they stay local under `.flowos-tooling/backups/`. Object key:
`backups/<env>/<env>-<yyyyMMdd-HHmmss>-<sha>.sql`.

- **Pre-deploy:** `deploy run` takes a `pg_dump` before migrating (skippable with `--skip-backup`).
- **Nightly:** schedule `flowos-github deploy backup --env <env> --keep <N>` via host cron. It
  dumps, uploads to R2, and prunes to the newest `N` per environment (default 14). Example crontab:

  ```cron
  30 3 * * *  cd /srv/flowos && . scripts/tooling/activate.ps1 && flowos-github deploy backup --env production --keep 14
  ```

  (R2 upload is best-effort: a failed upload keeps the local dump and is logged, never aborts a deploy.)

### Restore

1. Identify the dump: `flowos-github` lists R2 keys, or pull from the R2 bucket / a local file.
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
