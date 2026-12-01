---
name: verify
description: How to start the FlowOS dev server, take UI screenshots, and run the live claim-verification harness (claims.js) — all via raw Chrome DevTools Protocol (Playwright is version-broken on this host). Load when verifying runtime behaviour, taking screenshots for a UI PR, checking the UI Definition-of-Done gate before merge, or debugging visual issues. The Chrome DevTools MCP cannot reach localhost or LAN IPs.
---

# FlowOS — Runtime Verification & Screenshots

**The one command** — a route at 390 and 1440 px, light and dark, on a signed-in session, local or staging
(browser container on 9222 and a server answering: [`references/dev-server.md`](references/dev-server.md),
[`references/browser-containers.md`](references/browser-containers.md)):

```bash
npm ci                    # once per clone — declares `ws`, the only module the CDP scripts require
node .claude/skills/verify/scripts/cdpshot.js 9222 <baseUrl> <email> '<password>' .tmp/<n> matrix /me/feedback [route ...]
flowos pr attach <N> .tmp/<n>/*/live-*.png --caption "390/1440, light/dark"   # the evidence goes ON the PR (flowos-ops#2270)
```

`matrix` = 390x844 + 1440x900 × light + dark on ONE login; a single size is `390x844`, a theme is `--theme=dark`.
Nothing is typed into a script on staging: `--cookie=<name>=<value>` hands in a session copied from the operator's
own signed-in tab (pass `''` `''` for email and password), `--public` is an anonymous visitor. `--sheet` adds a
contact sheet; `--manifest=<file>` sweeps routes × viewports × accounts; `--pick=<file>` drives the crop editor.
Every shot asserts its `innerWidth` and theme first and aborts rather than print a mislabelled PNG. All flags, the
file names and the Claude-in-Chrome limit (its window cannot be sized to 390): [`references/screenshots.md`](references/screenshots.md).

**Writing a probe or a claim?** Import [`scripts/_harness.js`](scripts/_harness.js) — browser, login, theme,
viewport, real clicks, `check()`/`run()` and a built-in negative control; a probe states what it measures and
nothing else. The raw transport under it is `_cdp.js`. Claims live in `scripts/claims/<area>.js`; the runner is
`scripts/claims.js` (DoD gate — [`references/sweeps-and-claims.md`](references/sweeps-and-claims.md)).
**Which click?** Neither path is trusted alone (measured, #3113): on 2026-11-23 a real CDP click on a staging chip returned `true` and changed nothing while `el.click()` toggled and saved it; on 2026-08-28 the browser extension's `left_click` failed the other way. So a click whose effect matters is CHECKED — `clickWhere(pred, label, afterMs, effectSrc)` with `effectSrc` = `() => the-state-moved` — and a real click that moved nothing (read twice, to let a slow circuit render) is a FAILED check that says whether `el.click()` moved it (the click path is dead here) or not (the feature is). That fallback is a second press and it writes — use `effectSrc` where a second press is safe; `clickWhere` then returns `false` for «moved nothing» and `s.lastClick` is `real` / `synthetic` / `none`. Never report a feature dead, or alive, on a click that returned `true`.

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
   string callers read as *already signed in*. `cdpshot.js` photographed the sign-in
   page; `claims.js` reported host-only claims as INCONCLUSIVE, which reads as a missing fixture,
   not as a logged-out session, so nobody chased it. Measured before/after on one claim and one
   server: 0 PASS / 4 INCONCLUSIVE → 4 PASS. The helper now verifies the door is GONE and throws
   otherwise. **What the door looks like now** (DEC-156, flowos-ops#3185): the phone number first, and the way to
   the email form depends on the width — from 768px a row «Продовжити з email» on the door
   (`.auth-ways [data-way="email"]`), below it the «Інші способи» key (`[data-testid="welcome-more"]`) and then the
   email row of the ways sheet; either opens `.auth-sheet #af-email`. The helper clicks whichever is VISIBLE and throws,
   naming the selectors, when neither is. **Never let a sign-in path report failure as a value a caller can mistake for
   success** — and note `check-drift.js` cannot catch this class: the selector still exists in the
   tree, it just moved behind two clicks.

## Where the detail lives

| Read this | When |
|---|---|
| `references/screenshots.md` | Every `cdpshot.js` flag, seed profiles and accounts; `compare-board.js` — a board against the live screen |
| `references/credentials.md` | Which local accounts exist and what they are for (none is guaranteed on staging) |
| `references/dev-server.md` | Starting, rebuilding or restarting the server on :5000 |
| `scripts/sweep-gutters.js`, `scripts/probe-board-x.js` | Page against board at 390: left edge, width and first-heading size per route, and the same numbers for a board (#8226, #10121) |
| `references/measurement-traps.md` | Before trusting any screenshot or assertion — the ways a run lies |
| `references/browser-containers.md` | Starting the pinned headless Chrome, or the second container that can hover (#4053) |
| `references/sweeps-and-claims.md` | Running the claims DoD gate, or adding a claim |
| `references/runtime-diagnosis.md` | A live bug: logs, traces, metrics — "empty cell", "nothing happened" |
| `references/lan-ip.md` | Reaching the dev server from the browser container |
| `references/check-drift.md` | Changing a selector or path the scripts and hooks assert against (`node scripts/check-drift.js`) |
| `references/script-audit.md` | What each script is, who calls it, and what was retired |

`scripts/probe-4129-theme-at-login.js` is the worked example of a one-off probe that needs its own matrix; it is not part of any routine run.

## Why not Chrome DevTools MCP, and why not Playwright either

The `chrome-devtools-mcp` tools connect to a sandboxed Chromium instance that has **no network access** — every navigation returns `chrome-error://chromewebdata/`, including `localhost` and LAN IPs. Playwright is **also** broken on this host — the bundled `playwright-core` can't launch the system Chromium, so it's not a working fallback either. The only working method is raw Chrome DevTools Protocol via [`cdpshot.js`](cdpshot.js) — use that, not Playwright, not the MCP tools, not ad-hoc Python.
