# ADR-0008: Cloud Hosting and Cloudflare Edge

- Status: Accepted
- Date: 2026-06-09
- Trace ID: TRC-ADR-0008
- Amended: 2026-06-09 — delivery revised to **no GitHub Actions and no image registry**: the
  image is built on the VPS from source and all release/deploy logic lives in the
  `flowos` CLI / direct podman commands (see §3, §4). GitHub Actions is avoided entirely
  (private-repo minutes; "use the resource we already have"). Implementation: epic #715, starting #718.
- Amended: 2026-06-09 (§3/§4 registry reversal) — the 500 MB limit cited in original §3
  applies to **GitHub Packages** (NuGet/npm/Maven), **not** to GitHub Container Registry.
  GHCR image storage is currently free with no significant limit; on GitHub Pro this removes
  the main objection to a registry. §3 and §4 revised: build off-prod → push to
  `ghcr.io/<owner>/flowos-web`, VPS pull-based deploy, promotion-by-digest.
- Amended: 2027-01-02 — records what has run since #11466: GitHub Actions builds the web image once per push to `main`
  (`.github/workflows/image.yml`) and signs its provenance. «No GitHub Actions» below now holds for **deployment** only: the
  daemon decides what reaches staging, and the owner what reaches production.

## Context

`deployment.md` (TRC-DEPLOY-001) names the target topology — Podman, Podman Compose,
Cloudflare, Traefik, PostgreSQL, environments Local/Staging/Production, no Kubernetes — and
`cd-spec.md` (TRC-CD-001) defines the delivery pipeline but leaves the **cloud phase OPEN**
(§4: hosting provider/topology, image registry, delivery mechanism, triggers, observability,
data isolation). There is currently no CI/CD workflow (`.github/workflows/` is empty) and the
app only ever runs via the local `compose.yaml`.

A decisive constraint shapes every hosting choice: the web app is **Blazor Server**
(`Program.cs` → `AddInteractiveServerRenderMode()`). Interactive circuits are **stateful
SignalR connections over WebSockets**, which require:

- a **long-running container host** — serverless / edge-compute (including **Cloudflare
  Workers/Pages**) cannot host the app: there is no long-lived .NET runtime and no place for
  the WebSocket circuits;
- an edge that proxies **WebSockets** (Cloudflare does, by default);
- **sticky sessions or a backplane** if scaled beyond one instance. For the single-studio MVP
  we run **one web instance**, so no backplane is needed yet — recorded as a scaling limit.

Therefore Cloudflare is an **edge layer**, not the compute. The app and its database run on a
container host. Project constraints also apply: free/OSS through MVP with paid traps flagged;
no Kubernetes; no Docker-only assumptions (Podman builds standard OCI images); and
CI/CD cost discipline (`cd-spec.md` §0).

## Decision

### 1. Compute — single VPS running Podman Compose

Run staging and production on a **single VPS** (e.g. Hetzner) using **Podman Compose**, with
each environment as an **isolated compose project** (its own Postgres volume). This matches the
no-Kubernetes, Podman-on-host baseline, avoids vendor lock-in, and keeps Postgres co-located
with the app for low latency. The web tier is a **single instance** for MVP.

### 2. Edge — Cloudflare (mandatory)

Cloudflare fronts every environment:

- **Cloudflare Tunnel (`cloudflared`)** runs as a compose service so the origin exposes
  **zero inbound ports**; the tunnel carries **WebSockets** for Blazor circuits.
- **DNS + Universal SSL** (proxied/orange-cloud) terminates TLS at the edge.
- **WAF + rate-limiting + DDoS** at the edge (free DDoS + baseline rules; advanced WAF/bot
  management is **Cloudflare Pro — a flagged paid upgrade**, not assumed for MVP).
- **Cloudflare Access (Zero Trust)** gates the **staging** hostname (email/SSO, free ≤50 users).
- **R2** (S3-compatible, no egress fees) stores Postgres backups now and content media later.

Traefik (named in `deployment.md`) is **not required** while a single web container sits
behind the tunnel; revisit it only if multiple origin services need host-level routing.

### 3. GHCR private registry — build off-prod, pull-based deploy

Images are built **off the production VPS** (developer machine or a future CI host) and pushed
to **GitHub Container Registry (`ghcr.io/<owner>/flowos-web`)** — a private GHCR repo on the
GitHub Pro plan. The production VPS never runs the .NET SDK or build tooling: it only
**pulls** the image by digest and runs `podman compose up`. This separates build concerns from
the prod host. (Resolves `cd-spec.md` OPEN #2 — *pull-based, GHCR*.)

**Registry model:**
- `ghcr.io/<owner>/flowos-web:<version-tag>` — pushed after a successful `podman build` + `podman push`
- Image tags follow the existing git-derived version scheme (see below)
- **Promotion-by-digest**: the staging image is identified by its immutable digest
  (`sha256:…`); the same digest is used for the production deploy without a rebuild.
  "Same image" is guaranteed — no re-build race, no tag mutation on prod.
- **Chiseled/distroless .NET runtime base** (`mcr.microsoft.com/dotnet/aspnet:10.0-jammy-chiseled`)
  keeps the production image small (~150 MB) and reduces the attack surface.
- GHCR image storage is **currently free** (separate billing from GitHub Packages/NuGet);
  no significant storage limit for private images on GitHub Pro. Risk: GitHub may introduce
  billing with ≥30 days notice — see Consequences and Rollback for the contingency.
- Image retention: **an intent that was never enforced, and the packages budget was reached on
  2026-10-23** (flowos-ops#2538). The original line was "keep the last 10 tags per environment; older
  tags pruned by `podman image prune` / GHCR UI, or a GitHub Actions retention policy". Every
  `podman image prune` in flowos-ops cleans a *host*, not the registry, and nothing deleted versions of
  `flowos-web` in GHCR: measured 2026-10-23, 2816 versions since 2026-06-10, about 700 more each month.
  A count of "the last 10 tags" is also the wrong rule here, because promotion is by digest and the image
  a stand runs, or a rollback needs, may carry no tag. The rule that is implemented is
  `flowos release images` (flowos-ops; plan by default, `--apply` deletes with the operator's own token):
  keep every digest the release catalogue says a stand runs or would roll back to, any version with a
  named tag, the newest N and anything younger than a minimum age; refuse when the catalogue cannot name
  what a stand runs. Scheduling it in the daemon and an alert on registry growth are still open
  (flowos-ops#2538).

Image **versioning** combines a semantic base with the git sha. The **semantic base** is a single
source of truth — the `/VERSION` file at the repo root (read by `Directory.Build.props` into
`VersionPrefix`; bump it there to raise the product version). The **deploy pipeline** (flowos-ops)
reads the same `/VERSION` base and passes `--build-arg VERSION=<base>+<sha>` (e.g. `0.5.0+cf66d915`),
so the version is stamped into the image (OCI labels + `FLOWOS_VERSION` env + `InformationalVersion`)
with a real base, not `0.0.0` (#2262). The git sha keeps it unique per commit so the asset
cache-bust token changes every deploy (#1796/#1797). Pure-local `podman build` with no build-arg
falls back to the Containerfile default `0.0.0-dev`.

### 4. Delivery — `flowos` CLI + direct podman commands, no GitHub Actions

There are **no GitHub Actions / workflows**. Build and deploy are command-driven on the
developer machine / VPS:

- **Build** (developer machine): `podman build -t ghcr.io/<owner>/flowos-web:<tag> -f Containerfile .`
- **Push**: `podman push ghcr.io/<owner>/flowos-web:<tag>`
- **Deploy to staging / prod** (VPS): `podman-compose -f compose.<env>.yaml pull && podman-compose -f compose.<env>.yaml up -d`
- Pre-deploy backup: `pg_dump` → R2 before `podman-compose up`

No .NET SDK or build tooling is required on the VPS. Production promotes the exact staging
image by digest (`sha256:…`) — no rebuild race, no tag mutation. Issue lifecycle (`flowos issue
start` / `flowos issue finish`) remains the process CLI; deploy is raw podman. (Resolves OPEN
#3 — *tool-driven, no Actions*; supersedes the earlier self-hosted-runner idea.)

### 5. PostgreSQL — self-hosted with pg_dump → R2

Run Postgres in a container on the host. **Nightly `pg_dump` ships to Cloudflare R2** (offsite,
no egress fee), and every deploy takes a **pre-migration dump** before the explicit, abort-safe
migration step. A managed Postgres with PITR is **deferred** to SaaS scale; the absence of PITR
is a recorded limitation, mitigated by frequent dumps + forward-fix preference. (Resolves OPEN
#7 for data safety; staging uses an isolated DB seeded via the ADR-0007 demo profile.)

### 6. Observability — reuse existing, cheap sink

The app already emits Serilog (compact JSON) + OpenTelemetry OTLP and exposes health checks.
Ship logs/metrics to a low-cost sink (e.g. Grafana Cloud free tier / Loki); a managed APM is a
flagged paid option, not required for MVP. (Addresses OPEN #6.)

## Considered Options

| Option | Verdict |
|---|---|
| **VPS + Podman Compose + Cloudflare Tunnel** | **Accepted** — cheapest, matches baseline, no lock-in, Postgres co-located |
| Container PaaS (Fly.io / Railway / Render) | Rejected for baseline — diverges from Podman-on-host, vendor coupling, usage-based cost; viable future fallback |
| Cloudflare Workers/Pages host the app | Rejected — cannot run Blazor Server (no long-lived runtime / WebSocket circuits) |
| Kubernetes | Rejected — forbidden baseline; unjustified for single-studio MVP |
| Managed Postgres (+ PITR) | Deferred — higher cost + network latency; revisit at SaaS scale |
| Direct public ingress + Traefik/Nginx + Let's Encrypt | Rejected for now — exposes origin ports; Cloudflare Tunnel hides origin with less config |
| Build on the VPS from source (no registry) | Rejected (amended) — original objection (500 MB limit) was a factual error: that limit is GitHub Packages (NuGet/npm), not GHCR; build-on-VPS removed in favour of off-prod build + GHCR pull |
| **GHCR private registry (`ghcr.io`)** | **Accepted (amended)** — GHCR image storage currently free on GitHub Pro, no significant limit; chiseled images ~150 MB; enables promotion-by-digest and keeps prod VPS build-tool-free |
| GitHub Actions (incl. self-hosted runner) | Rejected (amended) — private-repo minutes; AGENTS.md puts process automation in the `flowos` CLI + direct podman commands, not workflow YAML |
| SSH-push delivery | Rejected — secret sprawl; tool command run on the host is simpler |

## Consequences

Positive:

- Lowest-cost path (~€4.5–9/mo VPS + Cloudflare Free) that satisfies the mandatory-Cloudflare
  requirement and the no-K8s/Podman baseline.
- Origin never directly exposed (Tunnel); TLS/WAF/DDoS/Access handled at the edge.
- Pull-based deploy: prod VPS needs no build tooling; the same chiseled image pulled to staging
  is promoted to prod by digest — no rebuild, no tag mutation, guaranteed identity.
- Promotion-by-digest makes staging→prod promotion auditable and deterministic.
- Backups land offsite in R2 with no egress cost; staging is gated and data-isolated.

Trade-off — GHCR billing risk: GHCR image storage is **currently free**; GitHub may introduce
paid billing with ≥30 days' notice. Mitigation: for a single-service repo the cost would be
negligible; if unacceptable, mirror the image to ECR/ACR/Docker Hub (plan-B, not implemented
now) or revert to build-on-VPS (the removed tooling path is preserved in git history).

Trade-offs / costs:

- Single VPS + single web instance = a single point of failure and vertical-only scaling
  (acceptable for MVP; horizontal scaling needs sticky sessions/backplane — a future task).
- Self-managed host (patching, runner, monitoring) and self-managed Postgres (no PITR; dump
  cadence bounds the data-loss window).
- Advanced Cloudflare WAF/bot features require Pro (flagged), not on the free tier.

## Rollback / Revisit Criteria

Revisit if:

- GHCR introduces paid billing and the cost becomes unacceptable → mirror the image to
  ECR/ACR/Docker Hub (plan-B; implement only if triggered) or revert to build-on-VPS.
- The single web instance cannot meet load → add instances with sticky sessions or a SignalR
  backplane, or move the web tier to a container PaaS that supports stateful WebSockets.
- DB operational burden or the no-PITR window becomes unacceptable → adopt managed Postgres.
- Cloudflare free-tier limits (WAF/Access/R2) are exceeded → evaluate Pro vs alternatives.
- Multiple origin services emerge → reintroduce Traefik for host-level routing.

## Related Documents

- Epic #715 — Cloud hosting & Cloudflare edge (implements this ADR)
- `docs/architecture/cd-spec.md` (TRC-CD-001) — delivery pipeline; §4 OPEN items resolved here
- `docs/architecture/deployment.md` (TRC-DEPLOY-001) — target topology
- `docs/adr/0007-test-data-and-environment-strategy.md` — staging/demo seeding feeds this
- `docs/adr/0002-use-shared-postgresql-with-tenantid-isolation.md` — tenant isolation model
- `docs/adr/README.md` — ADR index
