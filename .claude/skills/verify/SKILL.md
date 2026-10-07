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

## Screenshots — reusable script (raw CDP — canonical)

**Use [`cdpshot.js`](cdpshot.js)** — a raw Chrome DevTools Protocol shooter (no Playwright). The bundled `playwright-core` can't launch the system Chromium — `ERR_ASSERTION` in `processLauncher`, zero PNGs — so `cdpshot.js` connects to a `--remote-debugging-port` over a `ws` connection + `Page.captureScreenshot`. Version-independent; it also logs in and attempts the disciplines gate.

```bash
# 1) browser: start the container per "Prerequisites" above (CDP on 9222) and seed a page target:
podman run -d --rm --name flowos-cdp -p 127.0.0.1:9222:9222 \
  --add-host=host.containers.internal:host-gateway docker.io/chromedp/headless-shell
curl -s -X PUT "http://127.0.0.1:9222/json/new?about:blank" >/dev/null
# 2) shoot (logs in, passes the disciplines gate best-effort, mobile viewport):
node .claude/skills/verify/scripts/cdpshot.js 9222 http://host.containers.internal:5000 <email> '<password>' .tmp 390x844 /me/feed /calendar
#   → .tmp/live-<route>.png  (send with SendUserFile). Re-run the PUT to re-seed a target between shots.
# 3) put the evidence on the PR — one "Screenshots" comment, edited in place (flowos-ops#2270):
flowos pr attach <N> .tmp/<viewport>/live-me-feed.png --caption "390px dark"
```

`pr attach` takes PNG/JPEG/GIF/WebP (judged by content), up to 10 files / 2 MB each / 3 MB a call, and
reads the files on **your** host and sends the bytes — so it works from any machine. Attach per
viewport/theme (the caption is the label; `cdpshot.js` filenames omit the viewport). The images live on
a private flowos-ops branch: do not attach a shot of production data.

> Verified E2E for #2396: this exact path (container on 9222 + PUT-seeded target + unchanged `cdpshot.js`)
> logged in as `s2.student@demo.flowos.ua` and captured the gated `/me/feed` at 390px and 1440px against a
> live `dotnet run` dev server — real feed data, no host browser binary.

Login goes through the **email row**, not the phone field: DEC-121 made `/account/sign-in` ONE phone field
(`input[name="PhoneNumber"]`), and since DEC-156 the other ways in are rows under it (`.auth-ways`), the
email row being `.auth-ways [data-way="email"]`. Clicking it opens the sheet, whose fields are
`.auth-sheet #af-email input[name="Email"]`/`[name="Password"]`. The click is a REAL CDP mouse
event; a synthetic `el.click()` is ignored by the Blazor Server handlers. `fillAndSubmitLogin`
does all of this, waits for the door to actually clear, and **throws** if it does not — see gate 6.

**Seed profiles / accounts:**
- Empty (default): `dev-owner@flowos.local` / `DevOwner!2026` — Host, **no tenant**; `/admin/*` and most `/practitioner/*` gate out, `/me/*` reachable.
- Populated: restart the dev server with `FLOWOS_SEED_PROFILE=demo` for demo studios/teachers/schedules. Accounts: `sN.student@demo.flowos.ua` / `sN.teacher@demo.flowos.ua`; `s6.teacher@demo.flowos.ua` / `Demo!S6#2026`; studios `Demo!Studio#2026`.
- **The trust surfaces** (#2599): the S5 scenario conducts and SEALS one class that ended an hour ago — host + teacher + both students present. So `s5.student1@demo.flowos.ua` / `s5.student2@demo.flowos.ua` (`Demo!S5#2026`) each have a **real reflection form** at `/me/reflection/{OccurrenceId}` for the 24h after the seed ran, with two live edges (teacher · space). Get the id from the DB: `select id from attendance.act_occurrences where status = 1;`. Nothing in the app links to that route yet (#2601) — navigate to it directly. Before this, `attendance.act_occurrences` was empty and neither trust surface existed for anyone exploring the demo.

> **Disciplines hard-gate.** Every account with `disciplines.Count == 0` lands in the disciplines onboarding gate (`ShellGateState.HardGateActive`), so `/me/feed` etc. redirect to it. `cdpshot.js` attempts to pass it (real CDP `Input.dispatchMouseEvent` on two rows + Save, selected by structure — `.disc-gate .dms-rows .dms-row input[type="checkbox"]`/`.dk-act--save`, not discipline-name text, so it survives localization and discipline-list changes — #4347: was `.disc-gate .chips .chip`, FlowOS#4104's DisciplineMultiSelect replaced the chip grid this used to target), and now **verifies `.disc-gate` is actually gone afterward** — if the gate-pass fails, it prints a loud `WARNING` instead of silently screenshotting the still-gated page. **Prefer a pre-seeded demo account over relying on the gate-pass** for real populated-page shots: `FLOWOS_SEED_PROFILE=demo` accounts (below) already have disciplines set and skip the gate entirely — deterministic, no synthetic-click dependency at all. The old Playwright [`screenshot.js`](screenshot.js) is retained only as a historical reference — it does not run on this host.

## Sweep every page — `shot-all.js` (contact sheet)

**Use [`shot-all.js`](shot-all.js)** to screenshot many routes at once and get a single self-contained HTML **contact sheet** (thumbnail grid, data-URI images — one shareable file). It reuses `cdpshot.js`'s raw-CDP login + disciplines-gate pass, and logs in **once per account** (clearing cookies between accounts via `Network.clearBrowserCookies`).

```bash
# 1) browser: the same container as cdpshot (CDP on 9222) + a seeded page target:
podman run -d --rm --name flowos-cdp -p 127.0.0.1:9222:9222 \
  --add-host=host.containers.internal:host-gateway docker.io/chromedp/headless-shell
curl -s -X PUT "http://127.0.0.1:9222/json/new?about:blank" >/dev/null
# 2) sweep (built-in manifest = public + student + host routes × mobile/desktop):
node .claude/skills/verify/scripts/shot-all.js 9222 http://host.containers.internal:5000 .tmp/contact
#   → .tmp/contact/<account>-<route>-<vp>.png  +  .tmp/contact/contact-sheet.html
```

Pass a JSON manifest as a 4th arg to override the routes/accounts/viewports:
`node scripts/shot-all.js 9224 <base> .tmp/contact manifest.json` — shape `{ accounts, viewports, routes:[{path,account,label}] }`. Accounts default to the demo-seed logins (`s2.student` / `s7.host`, passwords `Demo!S{N}#2026`); `account:"public"` skips login.

> **Admin routes now sweep cleanly (#3115) — and the caveat that used to sit here was wrong about why.** It read: *"`s7.host` lands on the admin/studio disciplines hard-gate, so `/admin/*` shots capture the gate, not the page (synthetic clicks don't stick on Blazor Server). Seed that account's disciplines first."* The blame was misplaced. Clicking was never the problem: the admin gate reads **tenant-level** `place_characteristics`, no demo scenario wrote that row, and **no demo host could open a single `/admin/*` route**. No amount of clicking satisfies a fixture that does not exist — so every host contact sheet taken from the demo profile was photographing the gate, while this note explained the symptom away as a shooter quirk. #3115 seeds the row; `s7.host` and `s2.student` both sweep cleanly now.
>
> Two things worth keeping from that mistake. **A caveat that explains a failure plausibly stops anyone looking for the real cause** — this one held for a year and made the tooling look like the culprit. And `cdpshot.js`'s gate-pass targets `.disc-gate .dms-rows .dms-row input[type="checkbox"]`, which is the **student** onboarding gate; the admin gate is the settings drum at `/admin/settings/disciplines` and those selectors never matched it. The gate-pass was silently a no-op for every host account, which is exactly the shape the shooter's own `WARNING` check exists to prevent.

## Catching drift in these scripts themselves — `check-drift.js` (#4347)

The selectors and paths `_cdp.js`/`claims.js`/`shot-all.js` and `.claude/hooks/*.sh` assert against
are ordinary strings — nothing stops the component or route they name from being renamed or removed
out from under them, silently, the way FlowOS#4104 stranded `passDisciplinesGate`'s `.chips .chip`
selector for weeks before #4346/#4347 found it by hand. `node .claude/skills/verify/scripts/check-drift.js`
statically sweeps every selector/path literal in this folder's `*.js` and the hooks' `*.sh`, and
fails (exit 2) if a selector's class/id token is no longer reachable from the component it names, or
a path no longer exists on disk.

**It is not a whole-repo grep — that was tried and it lies.** A component can be *unwired* (no
longer referenced by anything) without being *deleted*: `DisciplineChips.razor(.css)` — the exact
component FlowOS#4104 replaced — still has real, live `.chip`/`.chips` CSS rules on disk, so a plain
"does this string exist anywhere in src/Web" search reports the retired selector as fine. `check-
drift.js` instead resolves the selector's first class token to the component that renders it, then
walks that component's own `<ChildComponent>` references (a few hops) and checks the REST of the
selector's tokens only within that reachable subtree — the same question a human asks when reading
the component's own markup, not "does this string appear somewhere in a million lines of CSS."

Run `node scripts/check-drift.js --self-test` before trusting a change to the checker itself (the probe rule
above, applied to a static tool): it replays the actual `.disc-gate .chips .chip:not(.chip--on)`
regression this task was filed over through the same functions the real sweep uses, alongside a
seeded bogus selector/path, and fails if either is not correctly reported missing. Run
`node scripts/check-drift.js` (no args) to sweep for real; it is not yet wired into a pre-commit/CI gate
(scoped out of #4347 — the mechanism existing and having proven it can say NO was the DoD, not
enforcement placement, which is its own decision about blocking vs. advisory).
