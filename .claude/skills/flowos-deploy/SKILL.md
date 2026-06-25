---
name: flowos-deploy
description: FlowOS deployment runbook — building and pushing the OCI image, deploying to staging/production via Podman Compose, Postgres backup, the GHCR pull-based single-image model, and ADR-0008 rules. Deployment is command-driven, never GitHub Actions. Load when building/pushing the image, deploying to staging or production, or backing up Postgres.
---

# FlowOS Deployment Runbook (local, no GitHub Actions)

Deployment is **command-driven, not GitHub Actions** — there are no `.github/workflows/`. Per ADR-0008
(§3/§4), the image is **built off-prod and pushed to GHCR** — a **single package**,
`ghcr.io/dmykhalchenko/flowos-web`, shared by all environments (staging/production differ by tag or
digest only, never by a separate image). The VPS **only pulls** that image and runs the app/DB via
Podman Compose (`compose.staging.yaml` / `compose.prod.yaml`) behind a Cloudflare Tunnel (no inbound
ports).

Never add a GitHub Actions workflow for build/deploy. Operational detail: `docs/architecture/deployment.md`
(runbook) and `docs/architecture/cd-spec.md` (pipeline).

## Command summary

| Purpose | Command |
|---------|---------|
| Derive image tag (git-derived) | `git describe --tags --dirty` or `git rev-parse --short HEAD` |
| Build OCI image (dev/CI host) | `podman build -t ghcr.io/dmykhalchenko/flowos-web:<tag> -f Containerfile .` |
| Push to GHCR | `podman push ghcr.io/dmykhalchenko/flowos-web:<tag>` |
| Deploy to staging (VPS) | `podman-compose -f compose.staging.yaml pull web && podman-compose -f compose.staging.yaml down && podman-compose -f compose.staging.yaml up -d` |
| Deploy to production (VPS) | `podman-compose -f compose.prod.yaml pull web && podman-compose -f compose.prod.yaml down && podman-compose -f compose.prod.yaml up -d` |
| Backup Postgres → R2 (nightly cron) | `pg_dump` → R2 via `rclone` or `aws s3 cp` — see `deployment.md` for retention policy |

> **`down` then `up -d` is required** — a plain `up -d` does not pick up a freshly-pushed image
> (deploy-lag), and `--force-recreate web` errors on the VPS's podman-compose (cloudflared
> `depends_on web`, and that podman-compose has no `rm`). Named volumes persist across `down`.
>
> **Auto-deploy on merge to `main` is handled by the flowos-ops daemon** (`MainBranchDeployService`:
> build → push GHCR → ssh VPS → the command above); these manual commands are the fallback. Deploy
> secrets live in the flowos-ops **SOPS** store (`secrets/*.sops.env`), decrypted on the deploy host —
> not in committed files. See flowos-ops `docs/runbooks/deploy-and-secrets.md`.
