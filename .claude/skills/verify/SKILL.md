---
name: verify
description: How to start the FlowOS dev server, take UI screenshots, and run the live claim-verification harness (claims.js) — all via raw Chrome DevTools Protocol (Playwright is version-broken on this host). Load when verifying runtime behaviour, taking screenshots for a UI PR, checking the UI Definition-of-Done gate before merge, or debugging visual issues. The Chrome DevTools MCP cannot reach localhost or LAN IPs.
---

# FlowOS — Runtime Verification & Screenshots

**Writing a new shooter or claim?** Start from [`_cdp.js`](_cdp.js) — the shared raw-CDP transport module (#800) every script in this folder now imports: connection setup, cache-disable + cookie-clear, the login-form fill, the disciplines gate-pass, the click-by-selector helper, and the `DOM.setFileInputFiles` container-path rule. Import it instead of re-typing the CDP connection dance — a fix to the shared half then reaches every caller instead of the one file it happened to land in.

## Starting the dev server

**For screenshots and UI verification, use `dotnet run` directly (below)** — fast iteration, hot rebuild, no image build, port **5000**. For a production-like container run instead (rare — only when you specifically need the packaged image), `flowos deploy web` builds/pulls the web image and recreates the container locally (**admin-gated**: on a non-admin CLI the `deploy` verb is absent entirely rather than hidden, so `flowos deploy --help` describes nothing — since flowos-ops#1241 it says so and exits non-zero instead of printing the root help at exit 0; see `flowos-tooling`). For remote staging/prod deploys, see the `flowos-deploy` skill's `podman build`/`podman-compose` commands — it lives in the `flowos-ops` repo (moved by flowos-ops#909) and cannot be invoked from a FlowOS session; read it from a `flowos-ops` checkout instead.

**Postgres must be up first** — the app applies migrations on startup and crashes (HTTP 000 / 500) without it:

```bash
podman start flowos_db_1                      # local dev DB (Host=localhost;Port=5432)
podman exec flowos_db_1 pg_isready -U flowos  # → accepting connections
```

Always set `ASPNETCORE_ENVIRONMENT=Development` — without it the app tries to write DataProtection keys to `/var/flowos` (no permission) and returns 500 on every request.

```bash
# 0) CLEAR :5000 BY THE PORT'S OWNER PID. `pkill -f FlowOS.Web.dll` is NOT enough — it exits 144
#    without killing, the follow-up `dotnet run` then silently fails to bind, and the OLD server keeps
#    serving (flowos-ops#686). Kill what actually holds the port, then assert the port is free.
PID=$(ss -ltnp | grep ':5000 ' | grep -oP 'pid=\K[0-9]+' | head -1)
[ -n "$PID" ] && kill -9 "$PID"
sleep 1; ss -ltnp | grep -q ':5000 ' && echo ":5000 STILL HELD — do not screenshot"
# 1) BUILD FIRST — a cold build takes ~2 min on this host, and .NET's terminal-logger writes
#    NOTHING to a redirected (non-TTY) stream while it runs. Skip this and background a bare
#    `dotnet run` and the log stays empty + the port stays unbound for the WHOLE build; a poll
#    shorter than the build gives up, the orphan is later signal-killed, and .NET exits 144 —
#    which reads as a crash, not "the build wasn't finished yet" (#2794).
dotnet build src/Web/FlowOS.Web/FlowOS.Web.csproj          # ~2 min cold, seconds warm; watch it finish
# 2) run with --no-build so it binds in SECONDS; backgrounded for same-session screenshotting:
ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="http://0.0.0.0:5000" \
  dotnet run --no-build --project src/Web/FlowOS.Web/FlowOS.Web.csproj > .tmp/devserver.log 2>&1 &
# 3) poll the PORT until it answers (migrations run on startup, so 200 also confirms the DB):
curl -s --retry 40 --retry-delay 2 --retry-connrefused -o /dev/null -w "%{http_code}" http://<LAN-IP>:5000/   # → 200
```

> **Why build-first (#2794).** With a bare `dotnet run`, step 3's ~80 s retry window is *shorter than the
> ~2 min cold build*, so it times out before the server ever binds — the classic "dev server won't start
> / exit-144, empty log" symptom (a backgrounded orphan that never became a server, then signal-killed).
> Building first collapses the run to a few seconds so the poll always wins. If you must skip the separate
> build, size the poll for a cold build (`--retry 90`) and expect a silent, empty log until it finishes.

The dev server reads `appsettings.Development.json` which overrides `DataProtection.KeyPath` to `.flowos/dp-keys` (relative, writable).

## The six gates, and why they are here and not in a reference

Everything below this line is a command or an invariant. The reasoning, the incidents, and the
container setup live in `references/` — but these five rules do not, because a rule that loads only
when you open a reference is not a rule (the lesson of FlowOS#4705).

1. **Prove the server is the build you just made.** A screenshot of a stale process is
   indistinguishable from a screenshot of your change. Assert the build stamp before the run —
   `references/measurement-traps.md`.
2. **A fresh server can still be photographed through a stale BROWSER** (#3013). The container
   caches CSS; set `setCacheDisabled` or you photograph the previous stylesheet.
3. **An absence assertion needs its positive half in the SAME run.** "The element is gone" passes
   for every reason it could be gone, including a selector that never matched. Assert something
   that MUST be present alongside it.
4. **A screenshot proves a key EXISTS, never that it WORKS.** The Definition of Done asks for the
   action actually taken against a live database. The claims gate (`claims.js`) is that check —
   `references/sweeps-and-claims.md`.
5. **A tall page can fail OR come back visibly corrupted, silently** (flowos-ops#1092).
   `Page.captureScreenshot({captureBeyondViewport:true})` is unreliable on `chromedp/headless-shell`
   past some page height (~2000–3939px measured at 1440 width) — sometimes an error, sometimes bytes
   that decode fine but render wrong (a duplicated hero, a blank remainder). A returned `data` field
   is not proof of a correct capture. Fixed in `cdpshot.js` by `_cdp.js`'s `captureFullPage` (scroll +
   viewport-clipped shots, composited in-browser via `<canvas>`) — never call
   `captureBeyondViewport:true` for a new full-page shooter; use `captureFullPage` —
   `references/measurement-traps.md`.

6. **A login helper that cannot log in looks exactly like a page with no login form** (#5281).
   `fillAndSubmitLogin` targeted a field DEC-121 had removed and returned `'no-form'` — the same
   string callers read as *already signed in*. `cdpshot.js`/`shot-all.js` photographed the sign-in
   page; `claims.js` reported host-only claims as INCONCLUSIVE, which reads as a missing fixture,
   not as a logged-out session, so nobody chased it. Measured before/after on one claim and one
   server: 0 PASS / 4 INCONCLUSIVE → 4 PASS. The helper now verifies the door is GONE and throws
   otherwise. **Never let a sign-in path report failure as a value a caller can mistake for
   success** — and note `check-drift.js` cannot catch this class: the selector still exists in the
   tree, it just moved behind two clicks.

## Where the detail lives

| Read this | When |
|---|---|
| `references/measurement-traps.md` | Before trusting any screenshot or assertion — the ways a run lies |
| `references/browser-containers.md` | Starting the pinned headless Chrome, or the second container that can hover (#4053) |
| `references/sweeps-and-claims.md` | Running the claims DoD gate, or a full-page sweep |
| `references/runtime-diagnosis.md` | A live bug: logs, traces, metrics — "empty cell", "nothing happened" |
| `references/lan-ip.md` | Reaching the dev server from the browser container |
| `references/screenshots.md` | The full `cdpshot.js` / `shot-all.js` usage, seed profiles and accounts, the disciplines gate-pass |
| `references/check-drift.md` | Changing a selector or path the scripts and hooks assert against |

Scripts live in `scripts/`. `scripts/probe-4129-theme-at-login.js` is kept as the worked example for
writing a new one-off probe; it is not part of any routine run.

## Why not Chrome DevTools MCP, and why not Playwright either

The `chrome-devtools-mcp` tools connect to a sandboxed Chromium instance that has **no network access** — every navigation returns `chrome-error://chromewebdata/`, including `localhost` and LAN IPs. Playwright is **also** broken on this host — the bundled `playwright-core` can't launch the system Chromium, so it's not a working fallback either. The only working method is raw Chrome DevTools Protocol via [`cdpshot.js`](cdpshot.js) — use that, not Playwright, not the MCP tools, not ad-hoc Python.

## Login credentials

> **EVERY ACCOUNT ON THIS PAGE IS LOCAL. None of them is GUARANTEED on staging (#3667).** They are written
> by `FLOWOS_SEED_PROFILE=demo` against a **local dev server**; staging's env currently reads
> `FLOWOS_SEED_PROFILE=reference` (re-verified live on `ssh flowos`, `podman exec flowos_web_1 printenv`,
> 2026-09-17), whose *create-once* seed only ever provisions the reference studio («Синтез») and the #3667
> stand. **But `platform.tenants` on staging held 21 rows, not 2, on that same date** — ten `demo-sN`
> tenants plus `demo-flow-kyiv`/`demo-lotus-dnipro`/`demo-prana-lviv`/`demo-sunrise-odesa`/`demo-studio`
> (all `DemoStudentFirstContactScenario`/`DemoStudiosWithScheduleScenario` output — i.e. the **demo**
> profile), and three manually-registered studios (`qa-test-studio-zenbook`, `симба`, `синтез-йога`) that
> no seed scenario names at all. Read together: the `demo` profile ran against staging at least once in
> the past, its scenarios are (mostly) create-once so nothing since has removed what it wrote, and switching
> the env var back to `reference` stopped new demo tenants from appearing without touching the old ones.
> **Do not treat a `demo-*` tenant's presence on staging as a guarantee** — a fresh stand (after a DB reset,
> a new environment) will not have them, only «Синтез» + `demo-stand`. `AspNetUsers LIKE '%demo.flowos.ua'`
> was `0` when first measured (2026-08-06, #3667) specifically because that sweep predates whichever run
> seeded the seventeen `demo-*` tenants above — re-run the count rather than trusting either snapshot.
>
> **What the stand GUARANTEES** is its own demo tenant (`/s/demo-stand`), deliberately not «Синтез»,
> carrying upcoming **paid**, booking-open classes that are topped up from *today* on every boot rather
> than seeded once, so the stand cannot age out from under a walk-through:
>
> | Setting | Value |
> |---|---|
> | Host | `stand.host@demo.flowos.ua` |
> | Student (throwaway) | `stand.student@demo.flowos.ua` |
> | Payer (throwaway, no membership, not the instructor) | `stand.payer@demo.flowos.ua` |
> | Password (all three) | `Demo!Stand#2026` |
>
> **Use `stand.payer` for the real pay-online checkout, not the other two.** Manual payments QA
> (2026-09-17, #5849) found neither guaranteed account above can reach it: `stand.student` had picked up
> an active membership through an earlier walkthrough (see the drift warning right below) and every
> priced class now auto-resolves to "your membership covers this"; `stand.host` IS the seeded instructor
> for every class on the stand and is correctly refused ("Ви ведете це заняття, тож не можете
> записатися на нього"). `stand.payer` is topped up unconditionally (`DemoBookableStandScenario`,
> `TopUpPayerAsync`) with no membership and no instructor/practitioner link, specifically so it stays
> usable for this.
>
> **`stand.student` is NOT guaranteed to stay a pure student.** `DemoBookableStandScenario` creates it as a
> platform user with no role and no studio, and that half is create-once — but it is a real, signable-in
> account, and manual staging walkthroughs have driven it through the "create your own studio" flow at
> least once: measured 2026-09-17, it held `Host`+`Teacher` roles and owned a second tenant
> (`stand-student`, `af08595c…`) created outside any seed scenario, which is also how it collected the
> self-collaboration rows #5744 found and this task (#5796) deleted. The seed does not and cannot undo a
> role or a tenant granted through the running app. **Query the account's roles before relying on
> "student-only" behavior** (`AspNetUserRoles` joined on its `AspNetUsers.Id`) rather than assuming the
> table above still describes it.
>
> «Синтез» itself still carries **no seeded schedule** — that is #3356's ruling, not an omission: its owner
> authors it, or we never learn whether she can.

Default dev seed (from `DevAdminSeeder.cs`, overridable via `appsettings`) — **local only**, as above:

| Setting | Value |
|---------|-------|
| Email | `dev-owner@flowos.local` |
| Password | `DevOwner!2026` |
| Role | `Host` (studio owner) |

> **Note**: `dev-owner@flowos.local` has no tenant/studio until the seeder runs or you register at `/account/register`. Admin UI (`/admin/*`) gates out without a tenant — use `/me/feed` to land in the student space.

## Screenshots and sweeps

The shooter is [`scripts/cdpshot.js`](scripts/cdpshot.js) (raw CDP — Playwright and the Chrome DevTools MCP do not work on this host). With the browser container on 9222 and a seeded page target (`references/browser-containers.md`):

```bash
node .claude/skills/verify/scripts/cdpshot.js 9222 http://host.containers.internal:5000 <email> '<password>' .tmp 390x844 /me/feed
flowos pr attach <N> .tmp/<viewport>/live-me-feed.png --caption "390px dark"   # the evidence goes ON the PR (flowos-ops#2270)
```

### One command: both widths × both themes, local or staging (#10040)

```bash
npm ci                    # once per clone — declares `ws`, the only module the CDP scripts require
node .claude/skills/verify/scripts/shoot-matrix.js 9222 <baseUrl> .tmp/<n> <auth> /me/feedback [route ...]
```

It runs `cdpshot.js` for 390x844 and 1440x900 in light and dark, seeds the page target itself, and prints the four PNG paths (`.tmp/<n>/<WxH>/live-<route>-<theme>.png`) ready for `flowos pr attach <N> <paths> --caption "390/1440, light/dark"`. Every shot asserts its own `innerWidth` and theme and aborts rather than label a wrong one.

`<auth>` — nothing is typed into a script on staging:

- `--login=<email>:<password>` — the local seed stand account only (table above).
- `--cookie=<name>=<value>` (repeat for more) — a signed-in staging session **handed in by the operator**: copy the session cookie from their own signed-in tab. Login and the gate-pass are skipped; the cookie goes in over CDP, never in a URL. A staging base URL is the `https://` host the browser container can reach.
- `--public` — an anonymous visitor.

**The Claude-in-Chrome window cannot be sized to 390.** `resize_window` is ignored there (measured 2026-11-10, #10039: `innerWidth` stayed 1850), and an iframe of the page at 390 is refused by the site. For any 390 shot use the raw-CDP path above (`setDeviceMetrics`, `mobile: true`), which is the only one that emulates a phone.

Login goes through the email row (`.auth-ways [data-way="email"]`), not the phone field, with a REAL CDP mouse event — see gate 6. Passing the disciplines gate, `shot-all.js` (contact sheet over many routes), the seed profiles and accounts: [`references/screenshots.md`](references/screenshots.md). Before trusting a change to the selectors these scripts assert against: [`references/check-drift.md`](references/check-drift.md) (`node scripts/check-drift.js`).

