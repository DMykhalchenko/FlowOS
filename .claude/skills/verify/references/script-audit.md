# Script audit (#10046)

Every script under `scripts/`, its callers, and what happens to it. Retired scripts stay in git
history (`git log --diff-filter=D -- .claude/skills/verify/scripts/probe-<N>-*.js`).

## Rule for a one-off `probe-<issue>-*.js`

| Issue / PR state | Referenced from a doc, a test comment or a guard | Verdict |
|---|---|---|
| closed or merged | no | **retired** — the fix is on `main` and a probe nobody calls guards nothing |
| closed or merged | yes | **kept** until the harness layer migrates it onto `_harness.js` |
| open | — | **kept** — its issue is still moving |

227 numbered probes (1.1 MB of 1.2 MB) fell under the first row.

## Shared scripts

| Script | Callers | Verdict |
|---|---|---|
| `_cdp.js` | every other script, `docs/ui/redesign/shot-surfaces.js` | keep — becomes the core of `_harness.js` |
| `claims.js` (190 KB) | SKILL.md, `check-drift.js`, hooks docs | keep — runner and CLI only (33 KB); claims in `claims/<area>.js` (layer 3) |
| `cdpshot.js` | SKILL.md, CLAUDE.md, `canon-remind.py` | keep — the one screenshot entry point |
| `check-drift.js` | SKILL.md, `references/check-drift.md` | keep — extended to the new layout |
| `screenshot.js`, `shoot-matrix.js`, `shot-all.js`, `cropshot.js` | SKILL.md, `references/*` | **merged** into `cdpshot.js` flags (layer 4) |
| `crop-claims.js` | `route-map.md`, comments in the crop tests | keep — a claim script (crop arithmetic on a real image), not a shooter |
| `role-persistence.js` | `route-map.md` only | **retired** (layer 5): the login it carried was retired by DEC-121 and `.rfm-current`, `.fr-next`, `.active-role-rows` exist nowhere in `src/Web` — it could only fail for the wrong reason |
| `shot-7121-platform-messenger.js`, `_scrollshot.js` | none | **retired** |

## Kept probes

Referenced: `4129-theme-at-login` (SKILL.md worked example), `5267-sheet-email-detail`
(check-drift), `5542-gallery-click` (Gallery spec), `6932-resume-timeline` (security.md),
`7251-loader`, `7263-handoff-attribution`, `7265-attribution-cookie-restored` (unit-test
comments), `8293-calendar-phone-layout`, `page-width` (architecture guard).

Open issue: `7258`, `7431-*` (6), `8226-*` (6).

Unreferenced without an issue number — `fab-under-menu`, `menu-open` — decided when probes move onto the shared harness.

`dock-more` and `detail-panel` were **retired** too: `check-drift.js` showed their selectors
(`.dms-key`, `.facet-opt`, `.fc-open`) no longer exist in `src/Web`, so they could only pass or fail
for the wrong reason.

## check-drift state

On `main` it exited 2 with 111 findings and its `--self-test` failed: the positive control used
`.disc-gate …`, a component deleted from `src/Web`. After this layer: the control uses a selector
that exists today, and the remaining findings are in `claims.js`, `_cdp.js` and `probe-7431-rented.js`
(`disc-gate`, `cls-book-btn`, `ss`, `ev-opt`, `msg`) — fixed in the layers that touch those files.

## Layer 2 — the shared harness

`scripts/_harness.js` is the module a probe imports: `args()` (positional CLI + `--theme --hover
--cookie --public`), `open()` (browser, theme, login / cookie / anonymous, viewport), `goto()`
(asserts `innerWidth` **and** the theme on every navigation), `click()` / `clickWhere()` (real mouse
events), `setValue()`, `shot()` / `fullShot()`, `check()` and `run()` (a failed check is exit 1). `open()`
runs a **negative control** before anything is reported: the page must answer YES for what exists, NO for
what does not, and a click on a missing element must report that nothing was clicked.
`harness-selftest.js` proves the refusals: a wrong width, a wrong theme, an unfound element, a red
`check()`.

| Script | State after layer 2 |
|---|---|
| `cdpshot.js` | on the harness — its login, cookie, theme and width code is gone; same flags, same file names |
| `probe-page-width`, `probe-menu-open`, `probe-8226-{boards,edit,find-slot,g4,g6,tail}`, `probe-7431-*` (6), `probe-8293-calendar-phone-layout`, `probe-5542-gallery-click` | on the harness |
| `probe-4129-theme-at-login`, `probe-5267-sheet-email-detail` | own matrix and own two-direction control (they clear both theme carriers / sweep a theme x viewport grid itself) — transport only from `_cdp.js` |
| `probe-6932-resume-timeline`, `probe-7251-loader`, `probe-7258-widget-circuit-memory`, `probe-7263-handoff-attribution`, `probe-7265-attribution-cookie-restored` | no standard login/viewport (frames, tab farms, a process pid, a SMS log) — transport only; 7263 carries its own control, the rest are timelines/measurements |
| `probe-fab-under-menu` | **retired**: the filter FAB it measures was removed in #9616 (the harness reported `no-fab` on every route) |

Findings that surfaced while migrating, not hidden: `probe-8293` measured `.ff-fab`, gone with
#9616 — its filter-button measurements were dropped; against the demo account `s7.host` it still
reports a day header over the empty month at 360x640 (`no day header over the empty day`), which is
the probe doing its job, not a harness fault.

## Layer 3 — `claims.js` split

`claims.js` 190 KB → 33 KB (accounts, matrix, preflight, runner; same CLI). The 33 claims moved,
verbatim, into `claims/{access,sweeps,public-pages,theme,consent,booking,profile,feed}.js`; helpers used by
one area went into it, helpers used by several into `claims/_shared.js`; `claims/index.js` states the
run order and throws if an area and the list disagree. `check-drift.js` now walks `claims/` and its
self-test proves it (a claims file missing from the sweep fails it).

Equivalence, measured: the list of claims before (`git show` of the previous `claims.js`, CLAIMS array
evaluated without the runner) and after (`require('./claims/index')`) was serialised with every
function as its source text — **429 lines each, byte-identical, 33 claims in the same order**
(`cmp` exit 0). That proves the moved code is unchanged; it does **not** replace a live run, which needs
a dev server newer than the sources (`claims.js`'s own preflight refuses a stale one) — see the PR.

## Layer 4 — one screenshot entry point

`cdpshot.js` on the harness; `matrix`, `--sheet`, `--manifest`, `--pick` replace `shoot-matrix.js`, `shot-all.js`,
`cropshot.js`; `screenshot.js` (Playwright, does not launch on this host) is gone. SKILL.md 22.7 KB → 6.8 KB; flags in
`references/screenshots.md`.

## Layer 5 — drift fixed, controls, speed

**check-drift: exit 0, `--self-test` exit 0** (it was 111 findings and a failing self-test on `main` before layer 1).

| Where | What was stale | What was done |
|---|---|---|
| `.disc-gate` (`_cdp.js`, `claims/feed.js` ×2, `claims/sweeps.js`) | the disciplines hard-gate is gone from `src/Web` | `isDisciplinesGateActive`/`passDisciplinesGate` and the claims' "redirected to the gate" branches removed |
| `claims/sweeps.js` `div.ss` | `/admin/settings` is now a redirect to `/settings` (`.settings-surface`) | the claim checks `div.settings-surface`: **4 INCONCLUSIVE → 4 PASS** (live) |
| `claims/booking.js` (4 claims: `booking-step-is-reachable-not-buried`, `booking-actually-books`, `trial-badge-*` ×2) | `.ev-opt`, `.cls-book-btn` exist nowhere in `src/Web`; every run was INCONCLUSIVE | **retired**; the end-to-end claim "booking actually books" has no replacement on the redesigned flow — recorded on the PR |
| `probe-7431-rented.js` | `.msg`, `.flow-msg`, `.create-msg` | alert lookup narrowed to `[role="alert"]` |
| `role-persistence.js` | see above | retired |

Still INCONCLUSIVE before and after, reason named, not touched: `feed-record-payment-row-opens-its-sheet` (no `.fd-pay > .asr`
trigger on the payments group) and `cover-file-input-is-visually-hidden` (no `.cs-cover-input` on `/admin/schedule/new?type=series`).

**Negative control per retained script** — the harness's own (`open()` runs it; `harness-selftest.js` proves the refusals)
covers every probe that imports `_harness.js`. The scripts that keep their own shape each state theirs:
`probe-4129` (both theme legs must report their own scheme and the painted background), `probe-5267` (the door is
asserted before every case), `probe-7251` (the same snippet on an origin the studio never declared), `probe-7263` (a bare-URL
booking beside the hand-off one), `probe-7265` (the cookie is written on the first landing, then cleared), `probe-7258`
(`N=0` shows the sampling noise), `probe-6932` and `crop-claims.js` (named in their headers).

**Speed** (same host, same server, same routes, measured 2026-11-10):

| Run | Before | After |
|---|---|---|
| `shoot-matrix` → `cdpshot matrix` (2 routes × 2 sizes × 2 themes, 8 PNGs) | 42 s (four processes, four logins) | 24 s (one login), twice 24 s |
| `shot-all` → `cdpshot --manifest` (20 shots, 3 accounts) | 94 s | 90 s |
| full `claims.js` (152 verdicts) | 667 s | 656 s (layer 3) |

Not done: running viewports in parallel. The sweep and claims runs are dominated by fixed settles after each navigation, on one
page target; parallel targets would need one login each and would race the shared cookie jar of the container. Not measured, so not claimed.
