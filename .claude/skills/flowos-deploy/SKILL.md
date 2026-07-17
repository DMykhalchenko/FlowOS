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
> **The image is private** — before the manual `pull` the VPS must be authenticated to GHCR:
> `podman login ghcr.io -u <user> --password-stdin < <token-file>` (a token with `read:packages`).
> A stale/expired VPS login is the classic `staging-pull … 403 Forbidden` (flowos-ops#366). The
> automated pipeline now re-logins the VPS on every deploy (a `staging-login` step before the pull),
> so the 403 is self-healing there — the manual fallback still needs the login done once.
>
> **The automated deploy pins the commit sha, never `:latest`** (flowos-ops#332). `container-build`
> tags both `<image>:<sha>` and the moving tag; both are pushed, but `staging-pull` and
> `staging-deploy` use the **sha** ref, and `staging-deploy` **writes `FLOWOS_IMAGE_TAG` into the
> VPS `.env`** before running the compose command. Writing it is not belt-and-braces: verified
> against podman-compose, **a variable present in `.env` takes precedence over the same variable
> exported in the shell** — the opposite of docker compose, so an `export` alone is silently ignored.
> `compose.staging.yaml` resolves `image:` from that variable. `:latest` is still pushed (the compose
> default and `pipeline run --type cd` use it) but nothing deploys it.
>
> **`staging-prune` runs on the VPS before the pull** (flowos-ops#409): deploying by sha means the
> runtime host accumulates one image per commit, where `:latest` used to overwrite in place.
> `podman image prune -af` spares images a container references, so the running app survives and the
> superseded shas go. Pruning *after* the pull would spare the image just fetched.
>
> **`pipeline run --type cd` builds and pushes; it does not deploy.** A manual `cd` will not move
> staging — use `flowos pipeline run --type deploy-staging`.
>
> **Auto-deploy on merge to `main` is handled by the flowos-ops daemon** (`MainBranchDeployService`:
> build with a `GIT_SHA` build-arg that stamps the real commit into the image version → push GHCR →
> ssh VPS → login + pull + `up -d`). The daemon redeploys ITSELF the same way, with the recreate
> detached via `setsid` so it survives stopping its own container (flowos-ops#362). These manual
> commands are the fallback. Deploy secrets live in the flowos-ops **SOPS** store
> (`secrets/*.sops.env`, decrypted on the deploy host — not in committed files; this machine is the
> age authority). See flowos-ops `docs/runbooks/deploy-and-secrets.md`.

## Drop + reseed staging with a seed profile (#2819)

The standard staging deploy **keeps the database** (named volumes persist across `down`), and the
seeders are **idempotent** (they skip a tenant whose slug already exists) — so redeploying alone never
reseeds changed data. To wipe staging and reseed it from a specific `FLOWOS_SEED_PROFILE` (e.g. the
reference «эталон» profile `reference` → the single «Сінтез» studio), on the VPS:

```bash
# DESTRUCTIVE — drops the ENTIRE staging DB (all in-flight QA data). Coordinate before running.
# Set BOTH vars in the VPS .env (~/flowos/.env) before `up` — a shell `export` is silently ignored
# because podman-compose lets a value present in .env win over the same variable exported in the shell.
FLOWOS_SEED_PROFILE=reference        # the profile to seed the empty DB with (else falls back to demo)
FLOWOS_APPLY_MIGRATIONS=true         # REQUIRED on a fresh volume — see below
podman-compose -f compose.staging.yaml down -v       # -v drops the flowos_staging_pgdata volume
podman-compose -f compose.staging.yaml up -d          # empty DB → migrations apply, then SeedRunner seeds the profile
```

`down -v` removes the `flowos_staging_pgdata` named volume (the whole staging DB); the next `up` boots
an empty DB. `compose.staging.yaml` reads `FLOWOS_SEED_PROFILE: ${FLOWOS_SEED_PROFILE:-demo}`, so set
the var (env or `.env`) **before `up`** or it falls back to `demo`.

**`FLOWOS_APPLY_MIGRATIONS=true` is not optional on a fresh volume.** Scenario seeding runs *inside* the
`if (applyMigrations)` block in `src/Web/FlowOS.Web/Program.cs` — and in Staging `applyMigrations` is
true only when `FLOWOS_APPLY_MIGRATIONS=true`. So on an empty volume with the flag unset (the staging
`.env`'s steady state), the app boots against a **schema-less DB and runs neither migrations nor
seeding** — the drop leaves staging broken and empty, not reseeded. The flag makes the fresh boot apply
every module's migrations first, *then* seed. (A normal redeploy keeps the DB, so the flag stays unset
there and the idempotent seeders no-op.) After a successful reseed you may leave `FLOWOS_SEED_PROFILE`
at the new profile (that becomes staging's steady state) and either keep `FLOWOS_APPLY_MIGRATIONS=true`
(migrations stay current across auto-deploys — sensible during active QA) or revert it to unset to
restore the transient-per-deploy posture. SeedRunner refuses to seed under
`ASPNETCORE_ENVIRONMENT=Production`, so this is staging-only.
