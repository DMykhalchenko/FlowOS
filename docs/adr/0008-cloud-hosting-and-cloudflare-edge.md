# ADR-0008: Cloud Hosting and Cloudflare Edge

- Status: Accepted
- Date: 2026-06-09
- Amended: 2026-06-09 — delivery revised to **no GitHub Actions and no image registry**: the
  image is built on the VPS from source and all release/deploy logic lives in the
  `flowos-github` tool (see §3, §4). GitHub Actions is avoided entirely (private-repo
  minutes; "use the resource we already have"). Implementation: epic #715, starting #718.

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

### 3. No registry — build on the VPS from source

There is **no image registry**. The VPS checks out the target ref and **builds the OCI image
locally** (`podman build` from the `Containerfile`), then `podman compose up`. This removes
registry storage limits (private GHCR is only 500 MB — roughly one or two ~250 MB .NET images)
and the push/pull round-trip, and needs no image retention policy (`podman image prune`
suffices). The build host is the resource we already have. (Resolves `cd-spec.md` OPEN #2 —
*no registry*.)

Image **versioning** is git-derived and embedded at build time: an exact, clean semver tag
→ `X.Y.Z` + `sha-<short>` + `latest`; otherwise a pre-release `…-dev[.<ahead>]+<sha>` tagged
`sha-<short>` + `dev`. The version is stamped into the image (OCI labels + `FLOWOS_VERSION`
env + `InformationalVersion`) so the running app can report it.

### 4. Delivery — `flowos-github` tool commands, no GitHub Actions

There are **no GitHub Actions / workflows**. Per AGENTS.md ("FlowOS.Tools.GitHub is the single
source of all process automation"), build and deploy are **commands in the `flowos-github`
tool** run on the host (dev machine or VPS): `flowos-github deploy version` / `deploy build`
now, and `deploy run --env <staging|production>` (build → backup → migrate → compose up →
health → release record) next. These are token-free local commands. The operator triggers a
deploy by running the command on the box (or via a thin host cron), not through GH-hosted
minutes. (Resolves OPEN #3 — *tool-driven, no Actions*; supersedes the earlier
self-hosted-runner idea.)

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
| **Build on the VPS from source (no registry)** | **Accepted (amended)** — no 500 MB GHCR limit, no push/pull, no retention; uses the host we already have |
| GHCR image registry | Rejected (amended) — private GHCR storage (500 MB) fits ~1–2 .NET images; registry adds no value when the VPS can build |
| GitHub Actions (incl. self-hosted runner) | Rejected (amended) — private-repo minutes; AGENTS.md puts process automation in the `flowos-github` tool, not workflow YAML |
| SSH-push delivery | Rejected — secret sprawl; tool command run on the host is simpler |

## Consequences

Positive:

- Lowest-cost path (~€4.5–9/mo VPS + Cloudflare Free) that satisfies the mandatory-Cloudflare
  requirement and the no-K8s/Podman baseline.
- Origin never directly exposed (Tunnel); TLS/WAF/DDoS/Access handled at the edge.
- CI-green GHCR image is the single deploy artifact; pull-based deploy is auditable and cheap.
- Backups land offsite in R2 with no egress cost; staging is gated and data-isolated.

Trade-offs / costs:

- Single VPS + single web instance = a single point of failure and vertical-only scaling
  (acceptable for MVP; horizontal scaling needs sticky sessions/backplane — a future task).
- Self-managed host (patching, runner, monitoring) and self-managed Postgres (no PITR; dump
  cadence bounds the data-loss window).
- Advanced Cloudflare WAF/bot features require Pro (flagged), not on the free tier.

## Rollback / Revisit Criteria

Revisit if:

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
