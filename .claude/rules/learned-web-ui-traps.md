---
paths:
  - "src/Web/**"
  - "docs/ui/**"
  - ".claude/skills/verify/**"
---

# Learned gotchas — Web UI: CSS, the circuit, the UI PR gates and the screenshot tooling

Trace ID: TRC-PROC-LEARNED-RULES-001

Scoped to the UI surface on purpose: loaded when a matching file is opened, not in every session. Same entry contract as `learned-gotchas.md`; the live-verification entries about release flags and the board-gate in a worktree are in `learned-web-verify.md`. The dates are those of the session notes these came from.

## Entries

### A container query on `.flow-content` is the viewport minus the rail AND its gap (116 px at 1280) — measure it, and `H.open` takes `W`/`H`, not `vp`
- **Symptom:** a wide-frame threshold of 1176 px «content» (1280 less a 104 px rail) left the 1280 px window in the one-column layout (#11275); a probe that looped `H.open({...a, vp})` printed `iw: 1080` for every width.
- **Cause / check:** the rail column and its gap are 116 px (`content` 1163 at 1279, 1164 at 1280, 908 at 1024), and `open()` reads `o.W`/`o.H`, which `args()` already filled from the CLI `vp`. Print `innerWidth` and `.flow-content` width at each size (`.tmp/probe-11275-width.js` pattern, pass `W` and `H`) before choosing the number; a screenshot pair at 1279 and 1280 is the proof the switch is where the ruling says.
- 2026-11-23 · Tesseract

### `autofocus` on a field shows no keyboard in an installed iOS PWA, and a tap on the already-focused field often does not open one
- **Symptom:** S1 on prod (#11161): on an iPhone, in the installed PWA, the sign-in door's number field never opened the keyboard, so nobody could sign in by phone; Chrome here showed nothing wrong.
- **Cause / check:** iOS standalone gives an autofocused field focus without a gesture and shows no keyboard. Remove `autofocus` from the field (on `SignInPage` both the number and the code field) so focus comes from the person's tap; a component test that the rendered step has no `[autofocus]` is red on the old markup. Only an iPhone in PWA mode proves the keyboard, so the PR says what to tap and the owner runs it.
- 2026-11-22 · owner's report, Brushka

### A sheet that is a flex item and holds a `nowrap` line is as wide as the line, whatever `min-width: 0` says
- **Symptom:** `CreditDetail` (the merge variant of #7486 8d) measured 504 px inside a 390 px `.fmd-master`; the sub-title and note were clipped, and `min-width: 0` on the shell changed nothing.
- **Cause / check:** the shell is `margin: 0 auto` in a flex column, so its width is fit-content = the `nowrap` sub-title's min-content. `width: 100%` with `max-width` fixes it (the ellipsis then works); measure `shell.getBoundingClientRect().width` against its container at 390, not only `scrollWidth` of the page — the page does not scroll, the content is cut.
- 2026-11-20 · Brushka

### A colour literal in a component `.razor.css` reds CI only after the PR is open
- **Symptom:** `DesignRuleRatchetGuardTests.ColorLiterals_OutsideTokens_NeverRiseAboveBaseline` failed on a PR whose build and component tests were green (a board's hex fill copied into `Avatar…razor.css`, #9735).
- **Cause / check:** the baseline of literals outside the token file only shrinks (D44-A3 / DEC-345), and `dotnet build` and the component tests do not run it. Add a `--name` token to the theme-independent `:root` block of `src/Web/FlowOS.Web/wwwroot/css/radzen-theme.css` and use `var(--name)`; before pushing any `src/Web` CSS: `dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter FullyQualifiedName~DesignRuleRatchetGuardTests`.
- 2026-11-07 · Tesseract

### Stylelint is the only thing that sees CSS formatting — run it, and read its exit code
- **Symptom:** `font-size: 0.96875rem` merged and `main` went red on Lint for every open PR (#10401 → #10404); the build, Architecture and Component suites were all green.
- **Cause / check:** `number-max-precision` refuses more than four decimals, and a board's 15.5px / 12.5px written as rem fractions is how they appear. Use the board's own px values; `npx --no-install stylelint <files you touched>` once with a control (the old content must exit non-zero), reading the real exit code, not `| tail`. The other guards only a linter or a guard test shows: `overflow-y` needs `overflow-x`, no `opacity` on `:disabled`.
- 2026-11-14 · Tesseract

### A value read from the request in `OnInitialized` is gone when the circuit starts
- **Symptom:** a page showed an address and a resend countdown for a beat and then lost both (#7537 «Перевірте пошту»); `curl` on the server-rendered HTML showed them.
- **Cause / check:** the app renders `InteractiveServer`, so a page initialises twice — prerender (the `HttpContext` cascading value exists) and again when the circuit starts (it is null) — and a plain field is wiped by the second pass. Put request-derived values on public properties with `[PersistentState]` (.NET 10), written only when `Http is not null`; verify with a browser flow that waits past circuit start, never with `curl` alone.
- 2026-11-17 · Tesseract

### A CSS-only change looks like it failed: the browser serves the cached stylesheet
- **Symptom:** the container was rebuilt and the page still rendered the old rule.
- **Cause / check:** `css/app.css` is not fingerprinted, so the loaded `<link rel=stylesheet>` stays cached after the rebuild. Reload with the cache ignored and confirm the served file: `fetch('/css/app.css',{cache:'no-store'})` and look for your rule. Do not probe with an injected `<style>` — the CSP (`style-src 'self'`) drops it silently; use `element.style.setProperty` or fix and cache-bust.
- 2026-09-04 · Tesseract

### `getComputedStyle(...).backgroundColor` is `color(srgb 0..1)` for anything built with `color-mix()`
- **Symptom:** a contrast probe reported 3.98:1 on `rgb(200,190,172)`, a surface that exists nowhere in the palette, and a correct token was nearly retuned.
- **Cause / check:** every tinted plane here is a `color-mix()`, which computes to `color(srgb 0.43 0.54 0.31 / 0.14)` with channels in 0..1; a regex that reads three numbers as 0..255 sees a near-black plane. Handle the `color(srgb …)` form before trusting a ratio — print the parsed channels once.
- 2026-08-05 · Tesseract

### `claude-in-chrome` on `localhost:5000` may be another machine's server
- **Symptom:** the tab showed a peer's build (a raw resource key, a different category list, a signed-in session) while this host's server held `:5000` with a different DLL; clicks acted on the peer's app.
- **Cause / check:** the extension's browser is not necessarily on this host, so loopback can be elsewhere. Before using it against localhost, find a string only your change adds on the page; otherwise use the raw-CDP path (`/verify`, `_cdp.js`, the headless-shell container).
- 2026-10-06 · Tesseract

### The UI PR gate reads the body file BEFORE the command runs, wants a `Table:` line per route, and an override only as the first token
- **Symptom:** `flowos issue finish` / `pr open` refused with «body file … not found — write it in an earlier call» (older: «body cannot be read from the command») when the same Bash call had just written the body; or «no `Table:` line» for a route the change did not touch.
- **Cause / check:** (1) write the body with the Write tool in an earlier call. (2) Every route the PR's files serve needs `Table: #8226 · <route> · <state>` (`CreateSlotPage.razor` serves two), the state exactly equal to the live #8226 row (сверяется / совпадает / дефект P# #N / нет доски, and `—` for a row not checked yet — accepted since #11000; if the row says `—` the PR says `—`). (2b) `Board:` and `Table:` start the line: written as a bullet (`- Board: …`) the gate answers «no `Board:` line» (#11297, 2026-11-23). (3) `FLOWOS_BOARD_GATE_OFF=1` is read only as the FIRST token (not after `cd … &&`), is the owner's word to use, and the PR Notes say the gate was overridden and why. Never edit #8226's body whole — ask the row's holder (lost update).
- 2026-10-25 · Tesseract

### Blazor renders `aria-checked="@bool"` as an empty attribute
- **Symptom:** a custom checkbox row passed every test and a screen reader (and a DOM read) saw `aria-checked=""`.
- **Cause / check:** a `bool` binds as a boolean attribute (present or absent), not as the strings ARIA needs. Write `aria-checked="@(x ? "true" : "false")"` and read the rendered attribute in the browser, not the markup.
- 2026-11-04 · Brushka

### An `EnterOver` sheet has no action dock from 768 px up unless it brings its own
- **Symptom:** the sheet's primary action was invisible on desktop and tablet widths while the phone looked right (#9482).
- **Cause / check:** from 768 px the shared dock is not drawn (`body:has(.fpa)`), so a sheet that relied on it has no foot. Put `<FlowPanelActions />` inside the sheet and check the foot at 390 px AND 1440 px.
- 2026-11-04 · Brushka

### A row added to a place's «Усе про …» also becomes a tile when the place has fewer than six
- **Symptom:** after adding the row «Мої оплати» the existing test «has no MyPayments tile» went red (`Assert.DoesNotContain` matched a `.dp-tile`), though the row was never in the tile list (#11061 layer 3).
- **Cause / check:** `LauncherSheet.TileFallback` fills the tiles from the rows of `AllOf(place)`. A row that must stay a row is created with `NotATile: true` (`MenuRow`) and the fallback skips it; keep the no-tile assertion next to the positive one (the row is there, last) — the red run without the flag is the proof the guard discriminates.
- 2026-11-21 · Tesseract

### A new `ActionItemSheetKind` opens nothing from the feed until two hand-written lists name it
- **Symptom:** the row of a new action item stood in «Потребує дії» with the right title and pill, and a click did nothing (#11042 layer 6: the sheet, its client and the host case were all there).
- **Cause / check:** `ActionItemSheetHost` is only the third place: `FeedPage.OpenActionAsync` (a pattern list of kinds) and `NotificationsPage` (`case … or …`) each list the kinds that open a sheet. Grep the neighbour kind (`SpaceInvitation`) across `src/Web` for every place, and press the row with a real click before calling it done — a component test of the sheet cannot see it.
- 2026-11-23 · Tesseract

