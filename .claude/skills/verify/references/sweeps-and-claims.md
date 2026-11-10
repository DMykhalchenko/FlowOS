# Page sweeps and the claims gate — detail

Moved verbatim out of `SKILL.md` by FlowOS#4713 — the skill exceeded the 5,000-token
re-attach budget, so this material was silently dropped at the first compaction. Read it from
here when the router points you at it.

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

> **Where claims live (#10046).** `claims.js` is the runner and the CLI (unchanged: `node claims.js <port> <baseUrl> <outDir> [idSubstring]`). The claims themselves are in `claims/<area>.js` — `access`, `sweeps`, `public-pages`, `theme`, `consent`, `booking`, `profile`, `feed` — each exporting an array. **To add a claim**, put it in the area it belongs to and add its id to `ORDER` in `claims/index.js`; the order is part of the output, and `index.js` throws if an area holds a claim the list lacks (or the reverse), so a claim cannot be dropped silently. A helper used by one area stays in that file; one used by several goes in `claims/_shared.js`.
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
node .claude/skills/verify/scripts/claims.js 9222 http://host.containers.internal:5000 .tmp/claims
#   → .tmp/claims/claims-report.json  +  .tmp/claims/evidence-<claim>-<vp>-<theme>.png for every non-PASS
# optional 4th arg = an id substring, for the fix-and-re-prove loop on ONE claim (#3370). It only ever
# narrows the set, prints "this is NOT a full sweep", and the summary counts what actually ran — so a
# filtered run cannot be mistaken for a clean full one. Run unfiltered before calling UI work verified:
node .claude/skills/verify/scripts/claims.js 9222 http://host.containers.internal:5000 .tmp/claims teacher-cannot-book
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

