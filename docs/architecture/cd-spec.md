# Continuous Delivery (CD) Spec

Trace ID: TRC-CD-001
Related: deployment.md (TRC-DEPLOY-001), developer-workflow.md, definition-of-done.md
Status: Phase 1 (local) actionable · Phase 2 (cloud) structure + OPEN
Amended 2026-06-09 ([ADR-0008](../adr/0008-cloud-hosting-and-cloudflare-edge.md), §3/§4 registry
reversal): delivery uses **no GitHub Actions** — build/deploy are `flowos-github` tool commands —
and the image is **built off-prod and pushed to a single GHCR package**
(`ghcr.io/dmykhalchenko/flowos-web`); the VPS **only pulls** it (by tag, or by digest for
promotion) and never builds. Sections that mention GitHub Actions runners / `workflow_dispatch` or
build-on-VPS below describe the superseded shape; the OPEN resolutions in §4 are current.

---

## Purpose

Define how built, tested code is delivered to running environments. `deployment.md`
defines the target topology (Podman, Compose, Cloudflare, Traefik, PostgreSQL,
environments Local/Staging/Production, no Kubernetes). This document defines the
**delivery pipeline** on top of that: triggers, steps, gates, migrations, rollback,
and — explicitly — how to keep CI/CD resource cost low.

Two scope realities shape this spec:
- **Phased rollout.** Deploy targets a **local machine** now (dev/single env);
  cloud hosting comes later. The pipeline is written so Phase 1 is concrete and
  Phase 2 (cloud) slots in without redesign.
- **Manual trigger.** Deploys run on `workflow_dispatch` (operator-initiated),
  not automatically on push. Cheaper and more controlled at this stage.

---

## 0. Resource-cost discipline (first-class constraint)

GitHub Actions minutes are a real, shared cost. The pipeline is designed to spend
as little as possible while staying safe. These rules are not optional polish —
they are part of the design.

- **Don't duplicate work.** CI already runs build + tests + coverage + format on
  PRs (`./dev.ps1 ci`). CD must NOT re-run the full test suite — it consumes the
  already-validated artifact / commit. Deploy verifies, it does not re-test.
- **Manual trigger only** for deploys (`workflow_dispatch`). No deploy on every
  push. No scheduled deploys.
- **Prefer local / self-hosted execution** for Phase 1: deploying to a local
  machine should run on that machine (a self-hosted runner or a plain local
  script), not burn GH-hosted minutes shipping bytes to localhost.
- **Cache aggressively** in CI: NuGet packages, Docker/Podman layer cache, build
  output. A cache hit is minutes saved.
- **Path filters & concurrency**: skip CI on docs-only changes where safe;
  `concurrency` group cancels superseded runs so two pushes don't pay twice.
- **Lean PR CI, fuller pre-release CI**: keep the per-PR job minimal (build +
  unit + format); run heavier checks (integration, coverage upload) less often
  (pre-merge to main or pre-release), not on every commit.
- **Right-size**: smallest runner that works; fail fast (cheap checks first:
  format → build → unit → integration) so expensive steps never run on a commit
  that fails a cheap one.

These map directly to the project's broader concern about efficient use of shared
resources. When in doubt, the cheaper correct option wins.

---

## 1. Pipeline overview

```
[CI — on PR]                    [CD — manual dispatch]
 format → build → unit          choose env + ref
 → integration → (coverage)      → build artifact/image (cached)
 = green PR gate                 → quality gate check (reuse CI result, don't re-run)
                                 → backup + migrate DB (explicit step)
                                 → deploy (podman compose up)
                                 → health verify (liveness/readiness/deep)
                                 → smoke (staging+) / manual confirm
                                 → record release + rollback path
```

CI gates merges. CD ships an already-green commit. The two are separate workflows.

---

## 2. CI (existing — keep lean)

Already on GitHub Actions. This spec does not redefine it, but records the
cost-shaping expectations:

- Trigger: PR to `main` (and pushes to `main`). Use `paths-ignore` for docs-only.
- Steps mirror `./dev.ps1 ci`: format check → build → unit tests → integration
  tests → coverage. Order cheap→expensive, fail fast.
- `concurrency: group=ci-${{ github.ref }}, cancel-in-progress: true`.
- Cache NuGet + build. Don't upload coverage artifacts on every PR if it costs —
  gate it to main.
- Architecture tests (module boundaries, no cross-context EF nav, append-only
  ledger) run here — they're cheap and catch hard-rule violations early.

### CI routing (`flowos-github ci route`)

The `ci route` command derives a routing decision from git diff and `domain:*`
labels before running tests. This keeps the per-PR CI lean when only part of
the codebase changed.

**Inputs:**
- `--diff-base <ref>` — the merge base to diff against (e.g. `origin/main`).
- `--label <l>` — repeatable; accepts `domain:scheduling`, bare `scheduling`, etc.
- `--format text|json` — `json` is machine-readable; `text` is for humans.

**Routing rules:**
1. **Docs-only** — if every changed file is in `docs/`, `*.md`, `.github/ISSUE_TEMPLATE/`,
   or similar non-code paths, `skipTests: true` is returned and the test run is
   skipped entirely. Format check still runs.
2. **Broad change** — `src/BuildingBlocks/`, `src/Web/`, or cross-cutting labels
   (`domain:platform`, `domain:architecture`) expand scope to all modules (no filter).
3. **Module-scoped** — `src/Modules/<Name>/` diffs and `domain:<name>` labels map to
   specific test project globs. Architecture tests always run regardless.

**Local usage:**
```powershell
# Show routing decision for the current branch
./dev.ps1 route

# Run CI with test filtering enabled (diff base defaults to main)
$env:FLOWOS_CI_ROUTE = "1"
./dev.ps1 ci

# Override the diff base (useful on CI where HEAD~1 is not meaningful)
$env:FLOWOS_CI_DIFF_BASE = "origin/main"
$env:FLOWOS_CI_ROUTE = "1"
./dev.ps1 ci
```

**GitHub Actions (future):** when GitHub Actions workflows are added, pass
`--diff-base origin/main` and `--label` values from the PR's `domain:*` labels,
then consume the JSON output to conditionally set step `if:` conditions or pass
`--filter` expressions to `dotnet test`.

CD assumes a commit that passed this is safe to ship; it will not re-run it.

---

## 3. CD — Phase 1: local machine (ACTIONABLE NOW)

Goal: a repeatable, gated deploy to a local machine acting as the dev/running
environment. Minimal external cost.

### 3.1 Trigger
- `workflow_dispatch` with inputs: `ref` (commit/tag, default current main) and
  `environment` (only `local` in Phase 1).
- Runs on the host via the tool — **`flowos-github deploy run --env <env>`** (build →
  backup → migrate → up → health → record). No GitHub Actions and no deploy script
  (ADR-0008 amendment). This avoids GH-hosted minutes entirely; the operator runs the
  command on the box.

### 3.2 Steps
1. **Checkout** the chosen `ref`.
2. **Verify green**: confirm the ref passed CI (check commit status / latest CI
   run for that SHA). Do NOT re-run tests. Abort if not green unless operator
   passes an explicit `--force` input (discouraged).
3. **Build images** with Podman, using layer cache. Tag with short SHA + `local`.
4. **Backup DB** (PostgreSQL dump) before any migration — non-negotiable, per
   deployment.md. Store locally with timestamp + the SHA being deployed.
5. **Run migrations** as an explicit step (EF Core migrations). Capture output.
   Apply contexts in order: `PlatformDbContext` → `ContentHubPlatformDbContext` → `TenantDbContext`
   (canonical order per `practitioner-infrastructure-spec.md §6`; add new platform-scoped contexts between the first two).
   On failure: stop, do not start new app containers, keep old running.
6. **Deploy**: `podman compose up -d` with the new images and env-specific config
   + local secrets (never committed).
7. **Health verify**: poll `liveness` then `readiness`; optionally deep check.
   Fail the deploy if not healthy within timeout.
8. **Record**: write a release record (SHA, timestamp, migration list, image tags,
   rollback pointer to previous SHA + pre-migration backup file).

### 3.3 Rollback (Phase 1)
- App: `podman compose` back to previous image tag (kept, not pruned immediately).
- DB: prefer **forward-fix** for risky data migrations; use the pre-migration
  backup only if a safe restore is possible and data loss window is acceptable.
- Each release record names its concrete rollback path (per deployment.md).

### 3.4 Secrets & config
- Application config lives in `appsettings.json` / `appsettings.{Environment}.json` (env vars
  override per .NET convention). **Deployment secrets** (DB password, Cloudflare token, R2 keys)
  consumed by compose/cloudflared live in a gitignored host `.env` — never in the repo. Required
  keys are documented in `deployment.md` (no committed `.env.example`).

---

## 4. CD — Phase 2: cloud (STRUCTURE + OPEN)

When cloud hosting arrives, extend — don't redesign. Same workflow shape, new
environments (`staging`, `production`) and real remote delivery.

Planned shape (to confirm at the time):
- Trigger stays manual (`workflow_dispatch`) initially; consider tag-based
  (`v*`) for production later. Staging may auto-deploy on merge to main IF the
  Actions cost is acceptable — otherwise stays manual.
- **Image registry**: push Podman images to a registry (e.g. `ghcr.io`), pull on
  the server. (OPEN — registry choice, auth.)
- **Delivery to server**: SSH + `podman compose pull && up`, or a self-hosted
  runner on the server. (OPEN — chosen mechanism.)
- **Staging gate**: mandatory smoke tests + migration validation before prod
  (deployment.md already requires this).
- **Production**: explicit manual approval (GitHub Environments protection rule),
  Cloudflare at edge, Traefik routing, health + observability verify.
- **Secrets**: GitHub Environments secrets per env; never in YAML.

### OPEN — decide when cloud is real

**Resolved by [ADR-0008](../adr/0008-cloud-hosting-and-cloudflare-edge.md)** (Cloud Hosting &
Cloudflare Edge); implementation tracked in epic #715.

1. ~~Hosting provider / server topology~~ → **single VPS + Podman Compose** (isolated
   staging/prod compose projects); Cloudflare Tunnel at the edge, no inbound ports. (ADR-0008 §1–2)
2. ~~Image registry + auth~~ → **GHCR pull-based** — build off-prod and `podman push` to a single
   package `ghcr.io/dmykhalchenko/flowos-web`; the VPS pulls by tag or digest; promotion-by-digest
   staging→prod; minimal tag set + bounded retention. (ADR-0008 §3, amended)
3. ~~Delivery mechanism~~ → **`flowos-github` tool commands on the host, no GitHub Actions**
   (`flowos-github deploy build` / `deploy run --env`). (ADR-0008 §4)
4. ~~Staging trigger~~ → **operator runs `flowos-github deploy run --env staging` on the host**
   (no GitHub Actions). (ADR-0008 §4)
5. ~~Production trigger~~ → **operator runs `flowos-github deploy run --env production`**;
   approval is an operator gate, not a GitHub Environment. (ADR-0008 §4)
6. Observability → **reuse existing Serilog/OTLP/health** into a cheap sink; managed APM flagged paid. (ADR-0008 §6)
7. Staging data → **isolated DB**, seeded via the ADR-0007 demo profile; self-hosted Postgres
   with nightly `pg_dump` → R2 + pre-migration dump (no managed PITR for MVP). (ADR-0008 §5)

---

## 5. Environments summary

| Env | Phase | Trigger | Runner | Approval | Notes |
|-----|-------|---------|--------|----------|-------|
| Local | 1 (now) | manual dispatch | self-hosted (local) or script | none | dev/running env; backup+migrate+health |
| Staging | 2 | manual (maybe auto-on-main) | self-hosted or GH-hosted | none | smoke + migration validation mandatory |
| Production | 2 | manual / tag | server | required (GH Environment) | Cloudflare edge, forward-fix preferred |

---

## 6. Definition of done for a deploy

- Ref was CI-green (not re-tested).
- DB backed up before migration.
- Migrations applied and logged, or cleanly aborted with old version intact.
- App healthy (liveness + readiness) post-deploy.
- Release recorded with rollback path.
- (Staging+) smoke tests passed.
- No secrets in repo or workflow YAML.

---

## 7. Follow-up tasks
- ~~deploy command (build → backup → migrate → up → health → release record)~~ —
  **done**: `flowos-github deploy run` (epic #715). Replaces the earlier deploy/health/backup
  scripts; the release-record format ships with it.
- Backup → R2 upload + restore runbook — #732.
- Live VPS verification — #731.
- Required deployment-secret keys documented in `deployment.md`; app config in `appsettings*.json` — done.
- Phase 2 items: see §4 OPEN (resolved by ADR-0008).

---

## References
- `docs/architecture/deployment.md` — target topology, environments, migrations, rollback, health
- `docs/process/developer-workflow.md` — branch/PR flow, dev.ps1
- `docs/process/definition-of-done.md` — completion gates
- `docs/architecture/domain/practitioner-infrastructure-spec.md` — two-DbContext migration scope
