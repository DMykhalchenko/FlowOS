---
name: verify
description: How to start the FlowOS dev server and take UI screenshots with Playwright. Load when verifying runtime behaviour, taking screenshots for a UI PR, or debugging visual issues. The Chrome DevTools MCP cannot reach localhost or LAN IPs — use Playwright instead.
---

# FlowOS — Runtime Verification & Screenshots

## Starting the dev server

**Canonical run:** `flowos deploy web` builds the OCI image, recreates the `flowos_web_1` container (port **8080**), and wires it to `flowos_db_1` — production-like, one command. Use it when you want the real container. For **fast UI iteration** (hot rebuild, no image build, port **5000**), run `dotnet run` directly as below.

**Postgres must be up first** — the app applies migrations on startup and crashes (HTTP 000 / 500) without it:

```bash
podman start flowos_db_1                      # local dev DB (Host=localhost;Port=5432)
podman exec flowos_db_1 pg_isready -U flowos  # → accepting connections
```

Always set `ASPNETCORE_ENVIRONMENT=Development` — without it the app tries to write DataProtection keys to `/var/flowos` (no permission) and returns 500 on every request.

```bash
# from repo root; run in background when screenshotting in the same session
ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="http://0.0.0.0:5000" \
  dotnet run --project src/Web/FlowOS.Web/FlowOS.Web.csproj > .tmp/devserver.log 2>&1 &
# poll until up (also confirms DB connectivity — migrations run on startup):
curl -s --retry 40 --retry-delay 2 --retry-connrefused -o /dev/null -w "%{http_code}" http://<LAN-IP>:5000/   # → 200
```

The dev server reads `appsettings.Development.json` which overrides `DataProtection.KeyPath` to `.flowos/dp-keys` (relative, writable).

## Why not Chrome DevTools MCP

The `chrome-devtools-mcp` tools connect to a sandboxed Chromium instance that has **no network access** — every navigation returns `chrome-error://chromewebdata/`, including `localhost` and LAN IPs. Use **Playwright** instead; it spawns its own Chromium with full host-network access.

## Prerequisites — drive the system chromium

The `playwright` **pip module is not installed**, and the Playwright-MCP / system Node package (`/usr/share/nodejs/playwright`) expect a bundled-browser revision that drifts from the cached chromium (and the MCP server expects Chrome at `/opt/google/chrome/chrome`). Avoid all of that: drive the **system chromium directly** via `executablePath: '/usr/bin/chromium'`. The reusable [`screenshot.js`](screenshot.js) below already does this — prefer it over ad-hoc Python/MCP.

## Login credentials

Default dev seed (from `DevAdminSeeder.cs`, overridable via `appsettings`):

| Setting | Value |
|---------|-------|
| Email | `dev-owner@flowos.local` |
| Password | `DevOwner!2026` |
| Role | `Host` (studio owner) |

> **Note**: `dev-owner@flowos.local` has no tenant/studio until the seeder runs or you register at `/account/register`. Admin UI (`/admin/*`) gates out without a tenant — use `/me/feed` to land in the student space.

## Screenshots — reusable script

Use [`screenshot.js`](screenshot.js) (Node + system chromium; logs in via the dev seed):

```bash
node .claude/skills/verify/screenshot.js /me/feed /me/settings/disciplines
#   options: --base http://<LAN-IP>:5000  --theme light|dark
#            --viewports 390x844,1440x900  --no-login  --out .tmp
```

Captures each route at mobile (390) + desktop (1440) into `.tmp/v-<route>-<vp>-<theme>.png` (gitignored) — send with `SendUserFile`. Login clicks the AuthDock confirm key **`button.adk-confirm`** (submits form `#af`); fields are `input[name="Email"]` / `input[name="Password"]`.

> `dev-owner@flowos.local` has **no tenant**, so `/admin/*` and most `/practitioner/*` gate out — `/me/*` (student space) is reachable. Register at `/account/register` or run the seeder to get a tenant for admin/practitioner pages.

## Checking the server LAN IP

```bash
ip addr show | grep "inet " | grep -v 127.0.0.1
# → 192.168.50.117/24
```

Use the LAN IP (not `localhost`) in Playwright scripts — even on the same machine it keeps the pattern consistent for remote agents on the LAN.
