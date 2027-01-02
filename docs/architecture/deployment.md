# Deployment

Trace ID: TRC-DEPLOY-001

> **flowos-ops owns operated deployment** (flowos-ops#909). This page covers **local development**
> only — `compose.yaml` at this repo's root and the `dev.ps1` commands that drive it. Staging,
> production, and the demo *stand's* compose files, host provisioning, Cloudflare edge config,
> migrations/backups/rollback runbooks, and the deploy mechanism itself live in the
> `flowos-ops` repo:
>
> - [`deploy/flowos/README.md`](https://github.com/DMykhalchenko/flowos-ops/blob/main/deploy/flowos/README.md)
>   — host provisioning, Cloudflare edge, migrations (incl. the M6 Trust Ledger gate), backups & restore, health checks.
> - [`deploy/flowos/{staging,prod,demo}/`](https://github.com/DMykhalchenko/flowos-ops/tree/main/deploy/flowos)
>   — each stand's `compose.yaml` + what's different about it.
> - [`docs/runbooks/deploy-and-secrets.md`](https://github.com/DMykhalchenko/flowos-ops/blob/main/docs/runbooks/deploy-and-secrets.md)
>   — deploy mechanism (auto-deploy on merge, self-deploy, the SOPS secret store, manual fallback).
> - `.claude/skills/flowos-deploy/` — the deployment runbook skill, also moved there.
>
> `docs/architecture/cd-spec.md` in this repo is **superseded** by the daemon pipeline described in
> that runbook — read it as historical, not current.

> **Hosting topology is decided in [ADR-0008](../adr/0008-cloud-hosting-and-cloudflare-edge.md)**
> (Cloud Hosting & Cloudflare Edge, amended §3/§4 2026-06-09): single VPS + Podman Compose
> (isolated staging/prod), **Cloudflare Tunnel** at the edge (no inbound ports; WebSocket for
> Blazor Server), **GHCR private registry — image built off-prod, VPS pull-based deploy**,
> **deployment driven by the flowos-ops daemon, never by GitHub Actions** (the image itself is built once per push to
> `main` by `.github/workflows/image.yml` and pushed to GHCR; the staging deploy pulls it), and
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
settings, in this repo) and the host **`.env`** (secrets, from flowos-ops's SOPS store).
`ASPNETCORE_ENVIRONMENT` ties them together:

| Stage | Compose file | `ASPNETCORE_ENVIRONMENT` | Config profile |
|-------|--------------|--------------------------|----------------|
| Local | `compose.yaml` (this repo) | `Development` | `appsettings.Development.json` |
| Demo | `flowos-ops/deploy/flowos/demo/compose.yaml`, run via `./dev.ps1 demo-*` | `Demo` | `appsettings.Demo.json` |
| Staging | `flowos-ops/deploy/flowos/staging/compose.yaml` | `Staging` | `appsettings.Staging.json` |
| Production | `flowos-ops/deploy/flowos/prod/compose.yaml` | `Production` | `appsettings.Production.json` |

Profiles inherit `appsettings.json` and override only what differs per stage (Serilog minimum
levels are quieter in Production, more verbose in Staging). They contain **no secrets** —
connection strings and `Auth__*` come from the host `.env` (template: `.env.example`).

## Local Development

The compose lifecycle for the build-from-source environments (`local`, `demo`) is driven by
`dev.ps1` commands (ADR-0008: deployment is command-driven):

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

`compose.yaml` (this repo) and the demo stand's compose file (flowos-ops) include a standalone
**.NET Aspire dashboard**
(`mcr.microsoft.com/dotnet/aspire-dashboard`) — an OTLP sink and trace/metric/log viewer (no Aspire
AppHost). It comes up automatically with the stack (`deploy run`/`reset` runs the whole compose file),
so a developer gets telemetry with no extra steps. The `web` service exports OpenTelemetry to it via
`Observability__OtlpEndpoint=http://aspire-dashboard:18889` (maps to the `Observability:OtlpEndpoint`
app-config key read by `ObservabilityExtensions`).

- Dashboard UI: **`http://localhost:18888`** (local) · **`http://127.0.0.1:18890`** (demo — distinct
  port so demo and local run side by side).
- Auth: `DOTNET_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS=true` — anonymous, acceptable because both stacks
  are local and not internet-exposed.

**Staging (#2099):** the staging compose file also runs the dashboard, but never anonymously — an
unsecured dashboard must never be internet-exposed with tenant telemetry. Two-layer gating
(network/identity via Cloudflare Access + app-level browser-token/API-key auth) is documented in
flowos-ops's [`deploy/flowos/staging/README.md`](https://github.com/DMykhalchenko/flowos-ops/blob/main/deploy/flowos/staging/README.md).
See [`operations/deploy-env-reference.md`](../operations/deploy-env-reference.md) for the secrets'
exact env var names.

**Production runs its own observability stack, and it is not the Aspire dashboard** (flowos-ops#1154 /
#1174, live 2026-08-17). Prod's compose project runs an OTel collector in front of **Prometheus, Loki
and Tempo**, read through **Grafana at `https://grafana.flowos.in.ua`, behind Cloudflare Access** —
mandatory, because it renders real tenant data. Retention is capped by time *and* size; the operating
detail lives in flowos-ops `docs/runbooks/prod-observability.md`. The line that used to stand here —
*"Production still has no hosted dashboard"* — was true when written and false by the time anyone read
it; the two-layer gating rule it was protecting is the part that survived, and Access is how prod
satisfies it.

The OTLP endpoint carries **all three signals** — traces, metrics and logs (#4144). Until flowos-ops#1154
prod's endpoint was configured but **empty**: the app was fully instrumented and nothing was listening,
so an exception or a crashlooping container was visible only to whoever ran `podman logs`. (This
paragraph replaces a pointer to issue #1002, which closed 2026-06-12.)

## Demo

A self-contained, reproducible stack with synthetic data — for walkthroughs and manual exploration,
not a shared/internet-exposed environment (web on `:8081`, Postgres on `127.0.0.1:5433`, isolated
`flowos_demo_pgdata` volume — runs alongside `local-up`). Run entirely from this repo via `dev.ps1`;
the compose file itself now lives in `flowos-ops/deploy/flowos/demo/compose.yaml` (flowos-ops#909)
— `dev.ps1` resolves a sibling flowos-ops checkout (`FLOWOS_OPS_PATH`, same convention as
`dev.ps1 tools`) and errors loudly if it can't find one:

```sh
./dev.ps1 demo-up      # build + start (applies migrations, seeds the `demo` profile)
./dev.ps1 demo-reset   # drop the demo DB volume, rebuild, reseed from scratch
./dev.ps1 demo-down    # stop
```

Migrations apply on web start (`FLOWOS_APPLY_MIGRATIONS=true`) and `FLOWOS_SEED_PROFILE=demo` runs
the scenario seeding — a `demo-studio` tenant with published Content Hub pages (fixed Bogus seed, so
a reset reproduces the same data). See [test data & environments](../process/test-data-and-environments.md).

## Staging & Production

Operated stands, not run from this repo — see the pointer box at the top of this page. In short:
staging deploys automatically on every merge to `main` (image build → GHCR → VPS pull, with the
compose file synced from flowos-ops); production is promoted manually, by digest, after a staging
soak. Host provisioning, the Cloudflare edge, migrations (incl. the M6 Trust Ledger gate), backups,
rollback, and health checks all live in flowos-ops's `deploy/flowos/README.md`.

**Production is live** — `https://flowos.in.ua`, publicly, since 2026-08-17, serving real tenant data
from a host that is not staging. Whether an agent can reach that host by shell **depends on the host
it runs on** — `ssh -G flowos-prod` answers it without touching the network, and on 2026-08-18 it
resolved to a real address on zenbook while flowos-dev-host had no such alias — so what keeps prod
safe is the rule, not the distance. What an agent may and may not do there is in `AGENTS.md` →
*Production*; a promotion always starts with a `pg_dump`, which is mandatory for prod in a way it is
not for staging or demo.

### Reverse proxy headers (this repo's code, not ops config)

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

> **Host provisioning, secrets (`.env` / SOPS), the build→push→deploy commands, the Cloudflare
> tunnel/DNS/Access setup, migrations (incl. the M6 gate), rollback, backups & restore, health
> checks, and the deployment flow all moved to flowos-ops** — see the pointer box at the top of
> this page. `Program.cs`'s `UseForwardedHeaders()` (above) and
> [ADR-0009](../adr/0009-hosting-region-and-ua-bank-integration.md) (payment provider secrets,
> `LiqPay__PrivateKey` / `Monobank__Token`) are this repo's side of that split — the operational
> half (where the values live, how they're rotated) is in flowos-ops's
> [`deploy/flowos/README.md`](https://github.com/DMykhalchenko/flowos-ops/blob/main/deploy/flowos/README.md).

## Constraint

- No Kubernetes in current architecture baseline.
