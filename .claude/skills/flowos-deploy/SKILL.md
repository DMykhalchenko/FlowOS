---
name: flowos-deploy
description: FlowOS deployment runbook — the flowos-github deploy * commands (version / build / run / backup), the GHCR pull-based single-image model, and ADR-0008 rules. Deployment is tool-driven, never GitHub Actions. Load when building/pushing the image, deploying to staging or production, or backing up Postgres.
---

# FlowOS Deployment Runbook — `flowos-github deploy *` (local, no GitHub Actions)

Deployment is **tool-driven, not GitHub Actions** — there are no `.github/workflows/`. Per ADR-0008
(§3/§4), the image is **built off-prod and pushed to GHCR** — a **single package**,
`ghcr.io/dmykhalchenko/flowos-web`, shared by all environments (staging/production differ by tag or
digest only, never by a separate image). The VPS **only pulls** that image (by tag, or by digest for
promotion) and runs the app/DB via Podman Compose (`compose.staging.yaml` / `compose.prod.yaml`)
behind a Cloudflare Tunnel (no inbound ports). `deploy build` runs on the dev/CI host and needs a
GHCR **push** token; `deploy run` runs on the VPS and needs **pull** access — the VPS never builds:

- `deploy version` — git-derived image version (exact clean semver tag → `X.Y.Z` + `sha-<short>` + `latest`; else `…-dev[.<ahead>]+<sha>` → `sha-<short>` + `dev`).
- `deploy build` — `podman build` (version build-arg + OCI labels) then `podman push` the tags to the single GHCR package; `--no-push` for offline/local builds.
- `deploy run --env <staging|production>` — `podman pull` (by tag, or `--image-digest <sha256:…>` to promote the exact staging image by digest) → `pg_dump` backup → bring up (migrations apply on web start via `FLOWOS_APPLY_MIGRATIONS=true`) → health-verify → release record. The VPS never builds. Production requires a clean release tag **or** a promoted `--image-digest`.
- `deploy backup --env <staging|production>` — `pg_dump` → Cloudflare R2 (when `R2_*` is set; local-only otherwise) + retention prune (`--keep`, default 14). For nightly host cron. Restore runbook in `deployment.md`.

Never add a GitHub Actions workflow for build/deploy; extend these tool commands instead. Operational
detail: `docs/architecture/deployment.md` (runbook) and `docs/architecture/cd-spec.md` (pipeline).

## Command summary

| Purpose | Command |
|---------|---------|
| Image version (git-derived) | `flowos-github deploy version [--format text\|json]` |
| Build + push the OCI image to GHCR (dev/CI host) | `flowos-github deploy build [--no-push] [--dry-run]` |
| Deploy to a VPS environment (pull-based) | `flowos-github deploy run --env <staging\|production> [--image-digest <sha256:…>] [--dry-run] [--skip-backup]` |
| Backup Postgres → R2 (nightly cron) | `flowos-github deploy backup --env <staging\|production> [--keep <N>] [--dry-run]` |
