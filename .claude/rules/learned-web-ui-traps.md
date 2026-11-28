---
paths:
  - "src/Web/**"
  - "docs/ui/**"
  - ".claude/skills/verify/**"
---

# Learned gotchas — Web UI: CSS, the circuit, the UI PR gates and the screenshot tooling

Trace ID: TRC-PROC-LEARNED-RULES-001

Scoped to the UI surface: loaded when a matching file is opened. Same entry contract as `learned-gotchas.md`; the live-verification entries about release flags and the board-gate in a worktree are in `learned-web-verify.md`. The dates are those of the session notes these came from.

## Entries

### A mutation of a `.razor.css` leaks into the live stand's bundle once a test run rebuilds Web
- **Symptom:** after restoring a mutated rule the stand still measured the OLD numbers (#11546).
- **Cause / check:** `dotnet test tests/Architecture` rebuilds Web, so the served scoped-CSS bundle came from the mutated file. After a CSS mutation test rebuild Web, restart the server, and re-measure; discard numbers taken in between.
- 2026-11-26 · Brushka

### A Razor component calling a `Set…Async` / `Create…Async` on ANY store trips `DomainRejectionGuardTests` until it has an unfiltered `catch`
- **Symptom:** `EveryComponentThatMutates_HasANet` failed twice in a day (#11319: a setting, then a feed row) on components that call a device-side JS store, not the domain; build and Component tests were green.
- **Cause / check:** the guard reads the `.razor` text and wants `DomainAction.TryAsync`, a domain-code catch, or a plain `catch (Exception)`; a filtered `catch … when` is no net. Wrap a best-effort store call in a plain `catch (Exception)`; run the WHOLE Architecture project.
- 2026-11-24 · Brushka

### A container query on `.flow-content` is the viewport minus the rail AND its gap (116 px at 1280) — measure it, and `H.open` takes `W`/`H`, not `vp`
- **Symptom:** a 1176 px threshold left a 1280 px window one-column (#11275); a probe passing `vp` to `H.open` printed `iw: 1080` for every width.
- **Cause / check:** the rail and gap take 116 px, and `open()` reads `o.W`/`o.H`. Print `innerWidth` and the `.flow-content` width at each size before choosing the number.
- 2026-11-23 · Tesseract

### `autofocus` on a field shows no keyboard in an installed iOS PWA, and a tap on the already-focused field often does not open one
- **Symptom:** S1 on prod (#11161): in the installed iPhone PWA the sign-in field never opened the keyboard.
- **Cause / check:** iOS standalone focuses an autofocused field without a gesture and shows no keyboard. Remove `autofocus` (`SignInPage`); a component test that the step has none proves it. Only an iPhone in PWA mode proves the keyboard.
- 2026-11-22 · owner's report, Brushka

### A sheet that is a flex item and holds a `nowrap` line is as wide as the line, whatever `min-width: 0` says
- **Symptom:** `CreditDetail` measured 504 px inside a 390 px `.fmd-master`, text clipped; `min-width: 0` changed nothing.
- **Cause / check:** the shell is `margin: 0 auto` in a flex column, so its width is the `nowrap` line's min-content. `width: 100%` with `max-width` fixes it; compare `getBoundingClientRect().width` with the container at 390.
- 2026-11-20 · Brushka

### A colour literal or an undeclared custom property in a component `.razor.css` reds CI only after the PR is open
- **Symptom:** `DesignRuleRatchetGuardTests.ColorLiterals_OutsideTokens_NeverRiseAboveBaseline` failed on a green build (a board's hex fill #9735; a hex `var()` fallback #11429); `TokenAllowlistGuardTests` failed on `var(--fold-room)`, a script-set property no stylesheet declared (#11427 merged red).
- **Cause / check:** the literal baseline only shrinks (D44-A3) and every `var(--x)` must resolve to the theme or a declaration in the SAME file. Add the `--name` to `:root` of `wwwroot/css/radzen-theme.css`, or declare a script-set property with its default (`.x { --fold-room: none; }`), no hex fallback; run the whole Architecture project before pushing `src/Web` CSS.
- 2026-11-07 … 2026-11-25 · Tesseract, Brushka

### Stylelint is the only thing that sees CSS formatting — run it, and read its exit code
- **Symptom:** `font-size: 0.96875rem` merged and `main` went red on Lint for every open PR (#10401 → #10404); build, Architecture and Component suites were green.
- **Cause / check:** `number-max-precision` refuses more than four decimals (a board's 15.5px as a rem fraction). Use the board's px; run `npx --no-install stylelint <files>` and read the real exit code. Also: `overflow-y` needs `overflow-x`, no `opacity` on `:disabled`.
- 2026-11-14 · Tesseract

### A value read from the request in `OnInitialized` is gone when the circuit starts
- **Symptom:** a page showed an address and a resend countdown, then lost both (#7537); `curl` on the server HTML showed them.
- **Cause / check:** `InteractiveServer` initialises a page twice (prerender with `HttpContext`, then circuit start without) and the second pass wipes a plain field. Use `[PersistentState]` written only when `Http is not null`; verify in a browser past circuit start, never with `curl`.
- 2026-11-17 · Tesseract

### A detail route has no row in #8226, so `board-gate` refuses the PR; and a new operator error code is three places
- **Symptom:** `/platform/studios/{studioid} has no row in #8226` at `pr open` (#11537, #11539); `ATable_HasNoRowThatWasNotRecorded` «Expected: 15, Actual: 17» after a new code.
- **Cause / check:** one row per `@page` route; `table-set.js` edits existing rows only (flowos-ops#3184): insert the row beside its list route with a guarded PATCH and check it is there exactly once. A new operator-provoked code needs its `OperatorErrorKeys` row, a key in BOTH resx files and the count in `OperatorErrorKeysTests`.
- 2026-11-26 · Brushka

### A CSS-only change looks like it failed: `css/app.css` is not fingerprinted
- **Check:** `fetch('/css/app.css',{cache:'no-store'})` for your rule; an injected `<style>` is dropped by the CSP, use `element.style.setProperty`. · 2026-09-04 · Tesseract

### `claude-in-chrome` on `localhost:5000` may be another machine's server
- **Check:** the extension's browser may not be on this host: find a string only your change adds before trusting the page, or use raw CDP (`/verify`). · 2026-10-06 · Tesseract

### The UI PR gate reads the body file BEFORE the command runs, wants a `Table:` line per route, and an override only as the first token
- **Symptom:** `flowos issue finish` / `pr open` refused: «body file … not found — write it in an earlier call» though the same Bash call had written it, or «no `Table:` line» for a route the change did not touch.
- **Cause / check:** (1) write the body with the Write tool in an earlier call. (2) Every route the PR's files serve needs `Table: #8226 · <route> · <state>`, the state equal to the live row (`—` if the row says `—`). (2b) `Board:` and `Table:` start the line, never a bullet (#11297). (3) `FLOWOS_BOARD_GATE_OFF=1` only as the FIRST token, the owner's word, named in the PR Notes. Never edit #8226's body whole (lost update).
- 2026-10-25 · Tesseract

### Blazor renders `aria-checked="@bool"` as an empty attribute
- **Check:** a `bool` binds present-or-absent; write `aria-checked="@(x ? "true" : "false")"` and read the rendered attribute. · 2026-11-04 · Brushka

### An `EnterOver` sheet has no action dock from 768 px up unless it brings its own
- **Symptom:** the sheet's primary action was invisible on desktop and tablet widths while the phone looked right (#9482).
- **Cause / check:** from 768 px the shared dock is not drawn (`body:has(.fpa)`). Put `<FlowPanelActions />` inside the sheet; check the foot at 390 AND 1440 px.
- 2026-11-04 · Brushka

### A row added to a place's «Усе про …» also becomes a tile when the place has fewer than six
- **Symptom:** after adding the row «Мої оплати» the existing test «has no MyPayments tile» went red (`Assert.DoesNotContain` matched a `.dp-tile`), though the row was never in the tile list (#11061 layer 3).
- **Cause / check:** `LauncherSheet.TileFallback` fills the tiles from the rows of `AllOf(place)`. A row that must stay a row is created with `NotATile: true` (`MenuRow`) and the fallback skips it; keep the no-tile assertion next to the positive one (the row is there, last) — the red run without the flag is the proof the guard discriminates.
- 2026-11-21 · Tesseract

### A new `ActionItemSheetKind` opens nothing from the feed until two hand-written lists name it
- **Symptom:** the row of a new action item stood in «Потребує дії» with the right title and pill, and a click did nothing (#11042 layer 6: the sheet, its client and the host case were all there).
- **Cause / check:** `ActionItemSheetHost` is only the third place: `FeedPage.OpenActionAsync` (a pattern list of kinds) and `NotificationsPage` (`case … or …`) each list the kinds that open a sheet. Grep a neighbour kind (`SpaceInvitation`) across `src/Web` for every place and press the row with a real click; a component test of the sheet cannot see it.
- 2026-11-23 · Tesseract

### An `AccentKeyFill` (absolute SVG) outside `.bk-sheet` paints the whole page
- **Symptom / cause:** prod 2026-11-25 (#11463): the pay step of a space with an accent showed a full-screen block of it. The fill is `position: absolute; inset: 0`; only `.bk-sheet .bk-confirm-btn--accent` is `position: relative`, and the pay step is a `.bk-shell` state.
- **Check:** a bUnit test cannot see CSS: assert no `svg.akf` under `.bk-shell`.
- 2026-11-25 · Tesseract

### A new `@media (max-width: 767.98px)` block placed before the footer accordion's reds `main`: a guard reads the FIRST one
- **Symptom:** #11495 (touch targets) merged and `LandingFooterAccordionGuardTests.OnAPhone_ACollapsedGroupHidesItsPanel…` failed on `main` (c87533a8, «Pattern not found»); the PR's own build and e2e were green.
- **Cause / check:** the test takes the first `@media (max-width: 767.98px)` block of `LandingLayout.razor.css` as the accordion's. Add phone rules INSIDE that block, never as a second one before it, and run the Component project after a stylesheet edit (fix: #11498).
- 2026-11-25 · Brushka (found), Tesseract (approved it with ci pending)

### Kept `[PersistentState]` is keyed by the component, not the address
- **Symptom:** a rate-limit verdict kept across the circuit start would have covered any link the circuit was then opened on (#11604, found by `/code-review`; not reproduced with a forged start).
- **Cause / check:** a value that answers «may THIS be read» is persisted together with what it judged and trusted only for it (`Web/Security/LinkVerdict.cs`, `LinkVerdictTests`). A navigation inside a circuit has no `HttpContext` and no kept value: count it against the address captured at circuit start.
- 2026-11-28 · Brushka
