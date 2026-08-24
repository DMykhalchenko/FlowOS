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

### Before every screenshot run: prove the server is the build you just made

A screenshot gate on a stale server is a **false-negative generator**, and its output is convincing. During #2964 a dev-server with ~2h uptime kept serving pre-refactor markup while the scoped-CSS bundle *was* regenerated — so twelve screenshots plus a clean-rebuild recheck all showed the new sheets "broken and unstyled". Nothing was broken. It nearly caused a real fix for a non-existent bug (flowos-ops#686).

Do not reason about uptime — ask the kernel:

```bash
PID=$(ss -ltnp | grep ':5000 ' | grep -oP 'pid=\K[0-9]+' | head -1)
readlink "/proc/$PID/exe"
```

- ends with **`(deleted)`** → **STALE, definitively.** A rebuild replaced the executable on disk, and Linux marks it so; the process is still running the old image from memory. `kill -9 $PID`, assert `:5000` free, start again.
- a real path → compare start time against that binary's mtime; if the binary is *newer*, same conclusion:

```bash
STARTED=$(( $(date +%s) - $(ps -o etimes= -p "$PID" | tr -d ' ') ))   # etimes, not lstart — lstart is locale-formatted
BUILT=$(stat -c %Y "$(readlink /proc/$PID/exe).dll")
[ "$BUILT" -gt "$STARTED" ] && echo "STALE — rebuilt after this server started"
```

**If either value can't be read, refuse to screenshot** rather than assume fresh. The first version of this check parsed `ps -o lstart=`, which failed under a non-English locale and printed `FRESH` — a check that silently passes when it cannot check is the same defect it exists to catch.

All three states were verified live before this was written: a server matching its binary (`FRESH`), the same server after a rebuild underneath it (`(deleted)` → `STALE`), and a cleared port (`FREE`).

### The other half: a fresh server can still be photographed through a stale BROWSER (#3013)

The check above proves the *server* is current and says nothing about the *browser*. The Chrome container is deliberately reused across runs, so it keeps serving `FlowOS.Web.styles.css` **from its HTTP cache** after a rebuild — and a brand-new `.razor.css` rule then appears **not to work at all**, while `curl` shows the server serving it correctly.

This is worse than an ordinary flake because the failure is convincing and cuts both ways: it looks exactly like CSS that does not apply, so the reflex is to rewrite working code chasing a phantom; and equally it lets you screenshot a change that never applied and call it verified. It cost most of an hour on #2944 — the `::deep` rule was right the entire time.

All six shooters send `Network.setCacheDisabled` at startup via the shared [`_cdp.js`](_cdp.js) transport module (#800), so this is handled for you and a new shooter cannot forget it. Two things still worth knowing:

- **Diagnosing "my CSS doesn't work", in order** — don't touch the CSS first. (1) `cat src/Web/FlowOS.Web/obj/Debug/net10.0/scopedcss/**/<Component>.razor.rz.scp.css` — did the rule compile? (`::deep .x` becomes `.parent[b-scope] .x`). (2) `curl -s localhost:5000/FlowOS.Web.styles.css | grep <selector>` — is the server serving it? If both say yes, it is the browser, not your selector.
- **The tell** — if *another* rule from the **same new file** also fails to apply, the whole file isn't reaching the page (cache). One rule failing alone is a real selector problem.

And prefer an assertion over an eyeball: read the computed value over CDP (`getComputedStyle(el).whiteSpace`) rather than deciding from a PNG. A screenshot cannot distinguish "the rule didn't apply" from "the rule applied and I misread the pixels".

### The third shape, and the one an assertion does NOT save you from: reading a representation that transforms what you are measuring (#3543)

Both traps above are about the **subject** being stale. This one is about the **observation**: the check
reads something that *looks like* the thing it is asserting on, but has already changed it. The verdict is
then confident, precise, and about something else. The first three landed in a single session, the fourth
months later, the fifth months after that — each found by accident, none by the check that was supposedly
guarding it. The fifth is the sharpest form of the family: there, **two instruments disagreed and both were
correct**, so there was no broken tool to find and nothing to notice — only a question that had never been
asked precisely enough to have one answer.

- **A "dark" screenshot of a light page.** This one has since been fixed at the source (#4129) and is
  kept because the *shape* recurs and the fix is instructive. A public surface used to render its theme
  **server-side onto `.lp-root`**, shadowing `<html>`: setting `localStorage` alone left the page light
  and photographed it while `document.documentElement` reported `dark`, so the run *labelled* the light
  page dark. The reader's rule at the time was "read the element that actually carries the theme for
  this surface" — and the surfaces differed, so the same check then **FAILED on a working feature**
  (an *authenticated* landing page deliberately left `.lp-root` unset, #1990). A conditional carrier
  makes every reader of it conditional too. #4129 removed the shadow instead: **`<html data-theme>` is
  the one carrier on every surface**, so `documentElement` is now simply the answer, and `.lp-root` is
  `null` everywhere.

  The second, older half composes with this and is **not** fixed: the CDP browser profile is **reused
  across runs and keeps `localStorage['flowos-theme']`**, so a run that sets no theme at all inherits
  the previous one — after a dark pass, the next "light" shot is still dark and looks entirely normal
  (`cdpshot.js` clears **cookies** on start, not localStorage). Both *inputs* still matter even though
  there is one carrier: the cookie is what the server reads for first paint, localStorage is what
  theme.js reads on load. So set **both** every run and then **assert** what took effect.
- **A unit test failing on correct code.** `Uri.ToString()` renders the **decoded** form, so an assertion
  that a query is escaped can never pass through it, however correct the escaping. `OriginalString` is the
  thing that was built.
- **A fourth carrier, found later (#3623/#3624): CONSENT, which persists exactly like the theme.**
  `flowos-consent` lives in `localStorage` **plus a cookie mirror** (`wwwroot/js/consent.js`), so the
  reused CDP profile keeps a dismissal across runs — and a run of your own that clicked the banner away
  silently removes the banner from every run after it. The half that turns this from an annoyance into a
  **false verdict** is that a dismissed banner **stays in the DOM at 0×0**. So
  `!!document.querySelector('.cc')` reports `true`, a rect-overlap computes `0`, and the check returns a
  confident *"not occluded"* for a state that never existed. That is exactly what happened while
  measuring #3623: the real answer was **100% occlusion of the save dock**, recovered only by clearing
  both carriers and re-running. Two rules follow, and they generalise past this banner:
  **(1)** clear `flowos-consent` from **both** carriers before measuring anything it can overlap —
  `localStorage.removeItem('flowos-consent')` **and** `document.cookie = 'flowos-consent=; Max-Age=0; path=/'`;
  **(2)** make the precondition a **non-zero rect**, never element presence. A collapsed element makes an
  **untested** state look tested — the same empty-guard shape as *"an absence assertion needs its positive
  half"* below, one level down: there the mechanism never ran, here the *state* never existed.
- **A fifth, and the one that makes bUnit and the browser disagree while BOTH are right (#3849): a
  bUnit/AngleSharp DOM is the PARSE-TIME DOM, and Blazor's circuit can repair what the parser threw away.**
  `FlowLanguageSwitcher` is itself a `<form>`; nested inside a page's `<form>` the HTML **parser** drops it,
  so in the *server-rendered* DOM its EN|UA keys belong to the enclosing form and pressing one submits the
  password form. Once the circuit connects, Blazor re-inserts the node through **DOM APIs**, which permit
  the nesting the parser refuses — and the page silently becomes correct. So the same fact reads FAIL in a
  component test and PASS in a live probe that waited 2s, and neither instrument is broken: they are
  answering about **different windows**, and the pre-interactive one is the window a real visitor sees
  first (and the only one, with JS off, on pages whose forms deliberately post without a circuit).
  Measure the window you mean: `Emulation.setScriptExecutionDisabled` before the navigation gives you the
  parse-only DOM, and — since reading it needs script — re-enable *after* the parse, to read, never before.
  Verify the parser behaviour with a hand-written nested-`<form>` `data:` document in the **same** browser,
  or you cannot tell a real parser rule from an AngleSharp quirk. Generalises past forms: anything the
  parser is allowed to move or drop (a `<div>` inside `<table>`, a stray `</p>`) has this two-window shape.

**The check that catches all five is the same:** before trusting a verdict, ask *what would this read if
the feature were working perfectly?* If the answer is "the same thing", the observation is measuring the
wrong object. And when a run cannot confirm the state it claims to be testing — the requested theme, the
configured provider — it must **abort, not shoot**. A mislabelled screenshot is worse than a missing one:
it gets cited as evidence later, and by then nobody remembers which channel was set.

### An absence assertion needs its positive half in the SAME run

Any check whose verdict is *"X did not happen"* passes for every reason X could fail to happen — including
"the mechanism never ran". So it must carry, in the same run, an assertion that the mechanism **did** run.

The live example is #3537's proxy check. *"Zero requests to the third-party geocoder"* is exactly what a
silently broken autocomplete produces. What made the run mean something was asserting four things
together: **0** geocoder requests, **>0** requests to our own endpoint, **>0** rows rendered in the menu,
and **0** CSP violations in the console (the host had just been removed from `connect-src`, so a stray
client call would now fail *loudly* rather than quietly succeed — enable the CDP `Log` domain and read
`Log.entryAdded`). Any one of those alone is satisfiable by a dead feature.

## Why not Chrome DevTools MCP, and why not Playwright either

The `chrome-devtools-mcp` tools connect to a sandboxed Chromium instance that has **no network access** — every navigation returns `chrome-error://chromewebdata/`, including `localhost` and LAN IPs. Playwright is **also** broken on this host — the bundled `playwright-core` can't launch the system Chromium, so it's not a working fallback either. The only working method is raw Chrome DevTools Protocol via [`cdpshot.js`](cdpshot.js) — use that, not Playwright, not the MCP tools, not ad-hoc Python.

## Prerequisites — the browser (containerized, default)

**Drive a pinned headless-Chrome _container_ over CDP — this is the default (#2396).** It removes the host-browser dependency that broke `/verify` twice in one session: the host binary got renamed (`/usr/bin/chromium` → `/usr/bin/google-chrome`), and Playwright's driver couldn't launch the host Chromium (version drift). The container pins the browser inside the image, and raw CDP needs no driver, so neither failure can recur. Rationale + options evaluated: [`docs/process/ui-verification-containerized-browser.md`](../../../docs/process/ui-verification-containerized-browser.md).

```bash
# 1) start the pinned headless-Chrome container. Publish ONLY the CDP port — never --network host
#    (flowos-ops#690, see below). --add-host gives its Chrome a name for the host it can reach.
podman run -d --rm --name flowos-cdp -p 127.0.0.1:9222:9222 \
  --add-host=host.containers.internal:host-gateway docker.io/chromedp/headless-shell
# 2) seed an initial page target — the container starts with NO tab, and cdpshot.js's /json/new
#    uses GET (Chrome ≥111 requires PUT), so create one explicitly:
curl -s -X PUT "http://127.0.0.1:9222/json/new?about:blank" >/dev/null
# 3) verify CDP is live:
curl -s http://127.0.0.1:9222/json/version   # → "Browser":"Chrome/151…"
```

**Address the dev server as `http://host.containers.internal:5000`, not `http://localhost:5000`.** Inside the container `localhost` is the *container*, so a `localhost` base URL now navigates nowhere. This is the only change the shooters see — pass the new base URL as their `<baseUrl>` argument.

**Never `--network host` (flowos-ops#690).** It puts Chrome in the *host's* network namespace, where it holds ephemeral ports for the whole verification — minutes. Every machine here is also a registered build node, so a concurrent CI job asks rootlessport for a random high port, loses it to Chrome, and every Testcontainers test dies with `rootlessport listen tcp 0.0.0.0:NNNNN: bind: address already in use`. That surfaces as `ci failed: test` on a UI-only change, which reads exactly like a bug in your own diff — it cost a re-pushed commit and two red runs on FlowOS#2978 before anyone opened the step output. Chrome never needed the host namespace, only reachability, and `--add-host` gives it that.

**Pass the image no `--remote-debugging-*` arguments of your own.** `headless-shell` has its own entrypoint: Chrome listens on **9223** inside the container and `socat` forwards 9222 to it. Your arguments override the image's `CMD`, Chrome then binds `9222` directly (on `::1`), socat still knocks on 9223, and every CDP call fails with connection refused. The bare `-p` launch above is the one that works — verified independently on both hosts.

`cdpshot.js` / `shot-all.js` are **unchanged** — they still connect to `127.0.0.1:9222`; only the *launch* flags and the base URL changed. Re-seed a page target (step 2) before each shooter run, since a shot navigates and closes its target.

### The second container — a browser that can hover (#4053)

**The default container above reports `hover: none` AND `pointer: none`** — not touch, not desktop, but *no pointing device at all*. Since component-canon §1a puts every `:hover` rule in `src/Web` behind `@media (hover: hover)`, **every hover rule in the app is inert in it**, and a run there measures a correct guarded rule exactly like a rule that does not exist. That is not a hypothetical: a guard written for #4047 was measured as indistinguishable from the dead #3997 rule it replaced, and removed on that evidence.

**`Emulation.setEmulatedMedia` does not fix this, and fails silently.** It *accepts* `{name:'hover',value:'hover'}`, returns `{}`, and changes nothing — measured 2026-08-13 on Chrome 151, with `prefers-color-scheme=dark` flipping through the identical call as the control, and a bogus feature name accepted just as quietly (so "no protocol error" is not evidence the emulation applied). Do not reach for it here.

The lever that works is a **launch flag**, so there are two container configurations:

```bash
# desktop-pointer container — (hover: hover) matches, (pointer: fine) matches.
# Publish the SOCAT port (container-internal 9222) and give Chrome the port socat forwards to (9223);
# the entrypoint prepends its own args to yours, so this keeps the forward intact — see the
# "no --remote-debugging-* arguments" note above for what breaks when the two disagree.
podman run -d --rm --name flowos-cdp-hover -p 127.0.0.1:9224:9222 \
  --add-host=host.containers.internal:host-gateway docker.io/chromedp/headless-shell \
  --no-sandbox --use-gl=angle --use-angle=swiftshader \
  --remote-debugging-address=0.0.0.0 --remote-debugging-port=9223 \
  --blink-settings=primaryHoverType=2,availableHoverTypes=2,primaryPointerType=4,availablePointerTypes=4
curl -s -X PUT "http://127.0.0.1:9224/json/new?about:blank" >/dev/null
```

Measured on the two, with a page carrying one guarded and one unguarded hover rule and a real CDP mouse-move:

| container | `(hover: hover)` | `(pointer: …)` | guarded rule | unguarded rule |
|---|---|---|---|---|
| `flowos-cdp` (default, 9222) | false | `none` | **dead** | fires |
| `flowos-cdp-hover` (9224) | **true** | `fine` | **fires** | fires |

The unguarded column is the control — it fires in both, so "the guarded rule did nothing" in the default container is a fact about the browser, not about the CSS.

**Assert it, never assume it.** `cdpshot.js` takes `--hover=hover|none`: it reads `matchMedia` before logging in and **refuses to shoot** on a mismatch (the same assert-don't-mislabel contract as `--theme`), and stamps `-hover-<value>` into the filename. `claims.js` claims declare `requiresHover: true`; the runner then reports **INCONCLUSIVE with the launch line** in a non-hovering browser instead of a verdict that is really about the container. A screenshot or claim run that does not assert which container it talked to **is not evidence about a hover rule.**

```bash
node .claude/skills/verify/cdpshot.js 9224 http://host.containers.internal:5000 <email> '<password>' \
  .tmp 1440x900 --theme=dark --hover=hover /me/feed
```

**Fallback — host binary (loud-degrade only).** If podman is unavailable, drive the system chromium directly via a `--remote-debugging-port` + raw `ws` connection. This is the pre-#2396 path and is version-fragile (it broke this session) — use it only when the container can't run, and say so in the output:

```bash
/usr/bin/chromium --headless=new --no-sandbox --remote-debugging-port=9222 --user-data-dir=/tmp/cdp about:blank &
#   (substitute /usr/bin/google-chrome if chromium is absent; passing about:blank seeds the initial tab)
```

## Login credentials

> **EVERY ACCOUNT ON THIS PAGE IS LOCAL. None of them exists on staging (#3667).** They are written by
> `FLOWOS_SEED_PROFILE=demo` against a **local dev server**; staging runs the **`reference`** profile, whose
> only accounts are the reference studio's. Measured 2026-08-06 on the staging DB, with controls:
> `AspNetUsers LIKE '%demo.flowos.ua'` = **0** against `AspNetUsers` = 4 overall, so the query ran and the
> zero was real. The page read for a year as though these logins worked everywhere, and a sign-in failure
> on staging reads as a broken auth flow rather than as a user who was never seeded.
>
> **What DOES exist on staging** is the #3667 stand — its own demo tenant (`/s/demo-stand`), deliberately
> not «Синтез», carrying upcoming **paid**, booking-open classes that are topped up from *today* on every
> boot rather than seeded once, so the stand cannot age out from under a walk-through:
>
> | Setting | Value |
> |---|---|
> | Host | `stand.host@demo.flowos.ua` |
> | Student (throwaway) | `stand.student@demo.flowos.ua` |
> | Password (both) | `Demo!Stand#2026` |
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
node .claude/skills/verify/cdpshot.js 9222 http://host.containers.internal:5000 <email> '<password>' .tmp 390x844 /me/feed /calendar
#   → .tmp/live-<route>.png  (send with SendUserFile). Re-run the PUT to re-seed a target between shots.
```

> Verified E2E for #2396: this exact path (container on 9222 + PUT-seeded target + unchanged `cdpshot.js`)
> logged in as `s2.student@demo.flowos.ua` and captured the gated `/me/feed` at 390px and 1440px against a
> live `dotnet run` dev server — real feed data, no host browser binary.

Login sets `input[name="Email"]` / `input[name="Password"]` and clicks `button.adk-confirm` (form `#af`).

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
node .claude/skills/verify/shot-all.js 9222 http://host.containers.internal:5000 .tmp/contact
#   → .tmp/contact/<account>-<route>-<vp>.png  +  .tmp/contact/contact-sheet.html
```

Pass a JSON manifest as a 4th arg to override the routes/accounts/viewports:
`node shot-all.js 9224 <base> .tmp/contact manifest.json` — shape `{ accounts, viewports, routes:[{path,account,label}] }`. Accounts default to the demo-seed logins (`s2.student` / `s7.host`, passwords `Demo!S{N}#2026`); `account:"public"` skips login.

> **Admin routes now sweep cleanly (#3115) — and the caveat that used to sit here was wrong about why.** It read: *"`s7.host` lands on the admin/studio disciplines hard-gate, so `/admin/*` shots capture the gate, not the page (synthetic clicks don't stick on Blazor Server). Seed that account's disciplines first."* The blame was misplaced. Clicking was never the problem: the admin gate reads **tenant-level** `place_characteristics`, no demo scenario wrote that row, and **no demo host could open a single `/admin/*` route**. No amount of clicking satisfies a fixture that does not exist — so every host contact sheet taken from the demo profile was photographing the gate, while this note explained the symptom away as a shooter quirk. #3115 seeds the row; `s7.host` and `s2.student` both sweep cleanly now.
>
> Two things worth keeping from that mistake. **A caveat that explains a failure plausibly stops anyone looking for the real cause** — this one held for a year and made the tooling look like the culprit. And `cdpshot.js`'s gate-pass targets `.disc-gate .dms-rows .dms-row input[type="checkbox"]`, which is the **student** onboarding gate; the admin gate is the settings drum at `/admin/settings/disciplines` and those selectors never matched it. The gate-pass was silently a no-op for every host account, which is exactly the shape the shooter's own `WARNING` check exists to prevent.

### A feed screenshot photographs the top of the drum, NOT the feed — `captureBeyondViewport` cannot reach an inner scroll container (#3285)

`Page.captureScreenshot { captureBeyondViewport: true }` extends the capture to the **page's** scroll
height. The feed drum scrolls **inside itself**, so on `/admin/schedule` — and every feed cell — the page's
own `scrollHeight` equals the viewport, the shot ends at the last visible row, and the rest of the feed sits
in the DOM unphotographed.

Verified live 2026-07-27 as `flow.kyiv@demo.flowos.ua`: the desktop shot showed 29 · 28 · 27 · 23 · 22 ·
21 липня and nothing beyond, which reads exactly like *"the cell hides everything past a couple of days"*.
The DB held **16 future + 5 past** slots running to 24 серпня, and a DOM probe found **all 21 rows present,
dates through 24 серпня**. Nothing was missing; the window (`now ± 90d`, `WaitlistWindowDays`) was doing its
job. Without this note the natural next step is to go fix a query that was never broken.

**So never conclude "the feed is missing rows" from a screenshot — count them.**

```js
document.querySelectorAll('[class*="fc-card"]').length   // via Runtime.evaluate on the same target
```

Same shape as the stale-browser trap above: the picture is convincing, the conclusion is wrong.

### Sweep-account choice decides whether a sweep can see anything (#3285)

The scenario accounts (`sN.host`) own **one or two** slots each — `s7.host`'s tenant has exactly one, two
days in the past — so a contact sheet taken from them is nearly empty and hides any defect that only shows
with real data. For a populated host sweep use a **studio** account: `flow.kyiv@demo.flowos.ua` (16 future +
5 past), or `sunrise.odesa` / `prana.lviv` / `lotus.dnipro`, all `Demo!Studio#2026`. Check the fixture
*before* reading the sheet:

```bash
podman exec -i flowos_db_1 psql -U flowos -d flowos -t <<'SQL'
select t.name, count(*) filter (where s.start_utc > now()) future, count(*) filter (where s.start_utc <= now()) past
from scheduling.schedule_slots s join platform.tenants t on t.id = s.tenant_id group by t.name order by 2 desc;
SQL
```

## Claim verification — the UI Definition-of-Done gate — `claims.js` (#2475)

**A screenshot alone proves nothing an assertion cannot state.** Owner ruling (Smith,
2026-07-11): UI work must be verified LIVE, and that verification must be a repo asset, not a
throwaway in-session script. Real defects a screenshot-only pass has missed on this repo: a
100%-reproducible crash whose markup/specs/unit-tests all looked fine (#2453); a component that
ignored the dark theme because it hardcoded hex literals — invisible in a light-only pass
(#2458); CSS that reads as a working fix but can never match under Blazor scoped-CSS isolation
(#2459); two canon sweeps correcting 69 stale claims, several asserting a gap was closed when it
was open (#2449, #2460).

**Use [`claims.js`](claims.js)** — a CLAIM RUNNER, not a screenshotter. Each check is an
assertion about the live DOM/CSS with a **PASS / FAIL / INCONCLUSIVE** verdict and evidence
(a screenshot is captured automatically for every non-PASS result), not just a picture to eyeball:

```bash
# 1) browser + DB + dev server, same prerequisites as cdpshot.js above, but the dev server MUST
#    run with the demo seed profile — the built-in claims use s2.student/s7.host:
podman run -d --rm --name flowos-cdp -p 127.0.0.1:9222:9222 \
  --add-host=host.containers.internal:host-gateway docker.io/chromedp/headless-shell
curl -s -X PUT "http://127.0.0.1:9222/json/new?about:blank" >/dev/null
podman start flowos_db_1
dotnet build src/Web/FlowOS.Web/FlowOS.Web.csproj    # build FIRST — see "Starting the dev server" (#2794)
FLOWOS_SEED_PROFILE=demo ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="http://0.0.0.0:5000" \
  dotnet run --no-build --project src/Web/FlowOS.Web/FlowOS.Web.csproj > .tmp/devserver.log 2>&1 &
# 2) run the claims (poll the port is up first, per "Starting the dev server"):
node .claude/skills/verify/claims.js 9222 http://host.containers.internal:5000 .tmp/claims
#   → .tmp/claims/claims-report.json  +  .tmp/claims/evidence-<claim>-<vp>-<theme>.png for every non-PASS
# optional 4th arg = an id substring, for the fix-and-re-prove loop on ONE claim (#3370). It only ever
# narrows the set, prints "this is NOT a full sweep", and the summary counts what actually ran — so a
# filtered run cannot be mistaken for a clean full one. Run unfiltered before calling UI work verified:
node .claude/skills/verify/claims.js 9222 http://host.containers.internal:5000 .tmp/claims teacher-cannot-book
```

Two claim shapes, both driven over the same raw-CDP transport as `cdpshot.js`:
- **`single`** / **`multi-route`** — one navigation per (route × account × viewport × theme);
  the built-in set includes a crash-banner regression guard for #2453
  (`main.flow-content section.flow-page-empty[role="alert"]` — the `<ErrorBoundary>` fallback,
  matched structurally, never by localized text) swept across admin/settings + a handful of key
  routes, and an interaction claim that a tapped feed row (`.fc-card--clickable`) actually opens
  `.ev-shell` within 4s (the #2423-class lie a canon sweep can otherwise assert without checking).
- **`theme-contrast`** — the comparison IS the claim: measure a computed style value once per
  theme (same route/viewport), then compare. Catches exactly the #2458 shape (a value that reads
  as "styled" in one theme and never changes) — instantiated for a selected discipline row's
  identity-dot `background-color` (`.dms-dot`, #4347: was the chip's own background before
  FlowOS#4104/#4118 moved the per-element colour onto a small dot) and for `FlowPlate`'s themed
  background token.

**Honest INCONCLUSIVE.** A claim that cannot observe its precondition (no rows, no selected
chip, empty feed) returns `INCONCLUSIVE`, never `PASS` — silence is not evidence, and an
`INCONCLUSIVE` count in the run summary means investigate the fixture before trusting the run as
clean. The runner exits non-zero only on `FAIL`; `INCONCLUSIVE` doesn't block but is never
silently swallowed either — it's printed and written into `claims-report.json` distinctly from
`PASS`.

**Adding a claim regression-guards a specific bug for the future** — when a live check catches a
defect like #2453/#2458/#2459, encode the exact assertion that would have caught it as a new
entry in the `CLAIMS` array (structural selector, not localized text — the disciplines-gate
lesson in `cdpshot.js` applies here too), not just a fix + a manual re-screenshot. This is the
mechanism that keeps this gate from decaying back into "I eyeballed it once."

**When a claim needs a state `claims.js` cannot express, write a probe next to it.** `claims.js` sets
the theme through both stored carriers, which is the *explicit-choice* path — so it cannot express
"a visitor who never toggled", the only state #4129 was about.
[`probe-4129-theme-at-login.js`](probe-4129-theme-at-login.js) is the shape to copy: it clears both
carriers, emulates `prefers-color-scheme`, and runs the **light leg as well as the dark one** so a probe
that never applied the emulation cannot pass. Its first version *did* pass on the unfixed build — it read
`document.body`, which sits **above** the surface that carried the shadow, and printed the drift in its
own evidence line while asserting on neither. **Run every new probe against the unfixed build before
trusting it**; a probe that has not been seen to fail is not evidence.

**This is now part of the UI Definition-of-Done** — before calling UI work verified, run
`claims.js` (or the specific claims relevant to the surface touched) in addition to, not instead
of, `cdpshot.js`/`shot-all.js` screenshots for visual review.

## Catching drift in these scripts themselves — `check-drift.js` (#4347)

The selectors and paths `_cdp.js`/`claims.js`/`shot-all.js` and `.claude/hooks/*.sh` assert against
are ordinary strings — nothing stops the component or route they name from being renamed or removed
out from under them, silently, the way FlowOS#4104 stranded `passDisciplinesGate`'s `.chips .chip`
selector for weeks before #4346/#4347 found it by hand. `node .claude/skills/verify/check-drift.js`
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

Run `node check-drift.js --self-test` before trusting a change to the checker itself (the probe rule
above, applied to a static tool): it replays the actual `.disc-gate .chips .chip:not(.chip--on)`
regression this task was filed over through the same functions the real sweep uses, alongside a
seeded bogus selector/path, and fails if either is not correctly reported missing. Run
`node check-drift.js` (no args) to sweep for real; it is not yet wired into a pre-commit/CI gate
(scoped out of #4347 — the mechanism existing and having proven it can say NO was the DoD, not
enforcement placement, which is its own decision about blocking vs. advisory).

## Checking the server LAN IP

```bash
ip addr show | grep "inet " | grep -v 127.0.0.1
# → e.g. 172.20.10.3/28 on wlo1 — READ IT, never carry one over
```

**You almost certainly do not need this value.** The shooters run in the CDP container and address
`http://host.containers.internal:5000`, which resolves to the host gateway whatever DHCP hands out; from
the host itself, `http://127.0.0.1:5000` cannot go stale. The LAN IP matters only when a **remote agent on
the LAN** must reach this dev server. (This line used to say "use the LAN IP in Playwright scripts" —
wrong twice over: Playwright does not run on this host at all, per *Why not Chrome DevTools MCP, and why
not Playwright either* above, and the container path made the LAN address unnecessary.)

**This value is a DHCP lease, not a property of the host, and a stale one fails in the most misleading way there is (#3332).** This line used to print `192.168.50.117` as if it were the answer; the laptop later moved networks and became `172.20.10.3`. A readiness poll against the old address does not error — it *hangs*, so `curl` sits there and the dev server looks like it never finished starting. It cost most of an hour of restarting a perfectly healthy server, and produced a confident bug report about the demo seeder hanging on re-seed, which was pure fiction (measured afterwards: 34s to serve, seeded, against an already-seeded DB).

So: **read the IP at the start of every session**, and when a server "won't start", check `http://127.0.0.1:5000/` **before** concluding anything about the app — loopback cannot be stale. The tell is a poll that times out while `ss -ltnp` shows the port bound by a live PID: a bound port with no response is a *reachability* problem, not a startup one. (The CDP container is unaffected — it addresses `host.containers.internal`, which resolves to the host gateway whatever the LAN hands out.)

## Runtime diagnosis — logs, traces, metrics (a screenshot is not a diagnosis)

A screenshot shows what a surface *looks like*; it cannot show a query that threw server-side, a
`42P01` on a table that was never migrated, or a booking that committed under the wrong id. Those
live in the running app's telemetry. Two paths, in order of how fast they answer:

> **`ssh flowos` is STAGING, and nothing in the command says so (flowos-ops#1234).** It resolves to
> `$FLOWOS_STAGING_HOST` — the address is not written down in this repo (`AGENTS.md` → *Internal
> identifiers*); it is recorded in flowos-ops `docs/runbooks/`, and the alias resolves it for you
> without your ever needing to read it — on every agent host. **Production is a different
> machine**, live and public at `https://flowos.in.ua` since 2026-08-17. So a prod question answered
> with the command below is answered about staging, and the answer looks perfectly healthy.
>
> **Whether prod is shell-reachable depends on which host you are on — measure it, do not read it
> here.** `ssh -G flowos-prod` needs no network and answers "no" honestly: an unconfigured alias comes
> back as `hostname flowos-prod`, the alias echoed at you. On 2026-08-18 it resolved to a real address
> with a key on zenbook and answered first try; on flowos-dev-host only `flowos` and `github.com`
> exist. The prod address is in neither repo (`<ProdVpsHost>`).
>
> Where the path does exist, what stops you is the rule, not the absence: read prod through path 3 or
> ask the operator, and never run anything against it that `AGENTS.md` → *Production* forbids.

**1. Container logs — STAGING (the fast path — this is how the Telegram-bot outage was found, #2935).** The app
logs structured Serilog JSON, and every request/circuit line carries `CorrelationId` + `TenantId`.
On the staging VPS:

```bash
ssh flowos 'podman logs --since 1h flowos_web_1 2>&1 | grep -iE "error|exception|42P0|<keyword>"'
# a Telegram webhook that crashes, a scope-race (ADR-0014), a failed DbCommand — all surface here,
# with the SQL and the CorrelationId, when a screenshot shows only "empty cell / nothing happened".
```

`podman logs flowos_web_1` output is large — always `grep`/`--since`-scope it, and delegate a wide
sweep to a subagent so only the matching lines return to the main context. Confirm which image the
container runs before trusting a fix is live: `podman ps --format '{{.Names}} {{.Image}}'` (the tag
is the git sha).

**2. The .NET Aspire dashboard (traces + metrics + logs, for a human).** Staging runs
`flowos_aspire-dashboard_1` (compose.staging.yaml, #2099): the app exports **traces/metrics** via the
OTel OTLP exporter and **logs** via a Serilog OTLP sink (both to `aspire-dashboard:18889`; kept in
sync by hand — there is no single shared logs pipeline, #2119). The dashboard UI is on `:18888`
(localhost-only, `BrowserToken` auth), fronted by the Cloudflare Tunnel **flowos-dashboard**
hostname — ask the operator for the URL + browser token (they are in the SOPS/VPS `.env`, not in the
repo). Use it to read a trace end-to-end (e.g. confirm a resolver's decision at runtime) or a metric
counter (e.g. `flowos_telegram_miniapp_auth_total`). It is **staging-only** — and so is path 1, so
neither answers a prod question; use path 3.

**3. Production telemetry — Grafana, not a shell.** Prod runs its own stack in its own compose project
(Prometheus + Loki + Tempo + Alloy behind an OTel collector, flowos-ops#1154/#1174), and the OTLP
endpoint carries all three signals as of #4144. It is served at **`https://grafana.flowos.in.ua`,
behind Cloudflare Access** — it renders real tenant data, so an anonymous request is redirected to the
Access login rather than served. Ask the operator for access; there is no agent-side shell path to
prod. Operating detail lives in flowos-ops `docs/runbooks/prod-observability.md`, promotion and
rollback in `docs/runbooks/production-promotion.md`. Prod's container names are recorded there and
**differ between those two runbooks** — resolve the name against the host you are on, never from memory.

**When to reach for this over a screenshot:** an "empty" feed cell, a booking that "didn't appear", a
button that "did nothing", a payment step that "didn't show" — anything where the DOM looks fine but
the *effect* is wrong. The DB (`podman exec flowos_db_1 psql …`) tells you the persisted state; the
logs tell you *why* the request produced it. Check the effect and the log, never just the pixels.

> **That `psql` is a SHARED LIVE database — read it, do not write it.** It is staging's, not a scratch
> copy: a peer's verification run, a scheduled E2E sweep and the demo stand all read the same rows, so
> an `UPDATE`/`DELETE`/`TRUNCATE` issued "just to test something" silently invalidates someone else's
> measurement and cannot be undone from here. Diagnose with `SELECT`; change state through the app's
> own action (which is what the Definition of Done asks for anyway) or through a seeded fixture. On
> **prod** the question does not arise, because there is no agent-side path to that database — and if
> one is ever handed to you, it holds real tenant data and the rules in `AGENTS.md` → *Production*
> apply before anything else.
