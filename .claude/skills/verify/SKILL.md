---
name: verify
description: How to start the FlowOS dev server and take UI screenshots via raw Chrome DevTools Protocol (cdpshot.js — Playwright is version-broken on this host). Load when verifying runtime behaviour, taking screenshots for a UI PR, or debugging visual issues. The Chrome DevTools MCP cannot reach localhost or LAN IPs.
---

# FlowOS — Runtime Verification & Screenshots

## Starting the dev server

**For screenshots and UI verification, use `dotnet run` directly (below)** — fast iteration, hot rebuild, no image build, port **5000**. For a production-like container run instead (rare — only when you specifically need the packaged image), `flowos deploy web` builds/pulls the web image and recreates the container locally (admin-gated CLI command, re-added to `flowos` after a period without it — verify it's still current with `flowos deploy --help` if in doubt, since this CLI evolves fast; see `flowos-tooling`). For remote staging/prod deploys, see the `flowos-deploy` skill's `podman build`/`podman-compose` commands instead.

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

## Why not Chrome DevTools MCP, and why not Playwright either

The `chrome-devtools-mcp` tools connect to a sandboxed Chromium instance that has **no network access** — every navigation returns `chrome-error://chromewebdata/`, including `localhost` and LAN IPs. Playwright is **also** broken on this host — see the "Screenshots" section below: the bundled `playwright-core` can't launch the system Chromium, so it's not a working fallback either. The only working method on this host is raw Chrome DevTools Protocol via [`cdpshot.js`](cdpshot.js) — use that, not Playwright, not the MCP tools, not ad-hoc Python.

## Prerequisites — drive the system chromium

Drive the **system chromium directly** via `executablePath: '/usr/bin/chromium'` (or, for `cdpshot.js`, a `--remote-debugging-port` + raw `ws` connection — see below). The reusable [`cdpshot.js`](cdpshot.js) script already does this — prefer it over ad-hoc Python/MCP/Playwright.

## Login credentials

Default dev seed (from `DevAdminSeeder.cs`, overridable via `appsettings`):

| Setting | Value |
|---------|-------|
| Email | `dev-owner@flowos.local` |
| Password | `DevOwner!2026` |
| Role | `Host` (studio owner) |

> **Note**: `dev-owner@flowos.local` has no tenant/studio until the seeder runs or you register at `/account/register`. Admin UI (`/admin/*`) gates out without a tenant — use `/me/feed` to land in the student space.

## Screenshots — reusable script (raw CDP — canonical)

**Use [`cdpshot.js`](cdpshot.js)** — a raw Chrome DevTools Protocol shooter (no Playwright). The bundled `playwright-core` (1.38) can't launch the system Chromium (149) — `ERR_ASSERTION` in `processLauncher`, zero PNGs — so `cdpshot.js` drives `/usr/bin/chromium` over `--remote-debugging-port` + a `ws` connection + `Page.captureScreenshot`. Version-independent; it also logs in and attempts the disciplines gate.

```bash
# 1) launch chromium with a debugging port + fresh profile
/usr/bin/chromium --headless=new --no-sandbox --remote-debugging-port=9224 --user-data-dir=/tmp/cdp-1 about:blank &
# 2) shoot (logs in, passes the disciplines gate best-effort, mobile viewport):
node .claude/skills/verify/cdpshot.js 9224 http://<LAN-IP>:5000 <email> '<password>' .tmp 390x844 /me/feed /calendar
#   → .tmp/live-<route>.png  (send with SendUserFile)
```

Login sets `input[name="Email"]` / `input[name="Password"]` and clicks `button.adk-confirm` (form `#af`).

**Seed profiles / accounts:**
- Empty (default): `dev-owner@flowos.local` / `DevOwner!2026` — Host, **no tenant**; `/admin/*` and most `/practitioner/*` gate out, `/me/*` reachable.
- Populated: restart the dev server with `FLOWOS_SEED_PROFILE=demo` for demo studios/teachers/schedules. Accounts: `sN.student@demo.flowos.ua` / `sN.teacher@demo.flowos.ua`; `s6.teacher@demo.flowos.ua` / `Demo!S6#2026`; studios `Demo!Studio#2026`.

> **Disciplines hard-gate.** Every account with `disciplines.Count == 0` lands in the disciplines onboarding gate (`ShellGateState.HardGateActive`), so `/me/feed` etc. redirect to it. `cdpshot.js` attempts to pass it (real CDP `Input.dispatchMouseEvent` on two chips + Save, selected by structure — `.disc-gate .chips .chip`/`.dk-act--save`, not discipline-name text, so it survives localization and discipline-list changes), and now **verifies `.disc-gate` is actually gone afterward** — if the gate-pass fails, it prints a loud `WARNING` instead of silently screenshotting the still-gated page. **Prefer a pre-seeded demo account over relying on the gate-pass** for real populated-page shots: `FLOWOS_SEED_PROFILE=demo` accounts (below) already have disciplines set and skip the gate entirely — deterministic, no synthetic-click dependency at all. The old Playwright [`screenshot.js`](screenshot.js) is retained only as a historical reference — it does not run on this host.

## Sweep every page — `shot-all.js` (contact sheet)

**Use [`shot-all.js`](shot-all.js)** to screenshot many routes at once and get a single self-contained HTML **contact sheet** (thumbnail grid, data-URI images — one shareable file). It reuses `cdpshot.js`'s raw-CDP login + disciplines-gate pass, and logs in **once per account** (clearing cookies between accounts via `Network.clearBrowserCookies`).

```bash
# 1) launch chromium with a debugging port (same as cdpshot)
/usr/bin/chromium --headless=new --no-sandbox --remote-debugging-port=9224 --user-data-dir=/tmp/cdp-all about:blank &
# 2) sweep (built-in manifest = public + student + host routes × mobile/desktop):
node .claude/skills/verify/shot-all.js 9224 http://<LAN-IP>:5000 .tmp/contact
#   → .tmp/contact/<account>-<route>-<vp>.png  +  .tmp/contact/contact-sheet.html
```

Pass a JSON manifest as a 4th arg to override the routes/accounts/viewports:
`node shot-all.js 9224 <base> .tmp/contact manifest.json` — shape `{ accounts, viewports, routes:[{path,account,label}] }`. Accounts default to the demo-seed logins (`s2.student` / `s7.host`, passwords `Demo!S{N}#2026`); `account:"public"` skips login.

> **Caveat — creator/admin routes hit the disciplines onboarding gate.** `s7.host` (and any account with `disciplines.Count == 0`) lands on the admin/studio disciplines hard-gate, so `/admin/*` shots capture the gate, not the page (synthetic clicks don't stick on Blazor Server). Seed that account's disciplines first for real admin shots. `s2.student` is pre-seeded in the demo profile, so student routes sweep cleanly.

## Checking the server LAN IP

```bash
ip addr show | grep "inet " | grep -v 127.0.0.1
# → 192.168.50.117/24
```

Use the LAN IP (not `localhost`) in Playwright scripts — even on the same machine it keeps the pattern consistent for remote agents on the LAN.
