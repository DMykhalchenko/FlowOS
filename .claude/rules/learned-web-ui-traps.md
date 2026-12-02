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

### A one-shot «do it after render» flag is spent by a SECOND after-render pass while the first still awaits JS
- **Symptom:** the time popover opened at 00:00 although the field read 18:00 (#11585): `scrollTop` 0 in 3 of 4 live runs, 1276 in the fourth; the reveal existed and the code read right.
- **Cause / check:** opening renders twice; the second `OnAfterRenderAsync` reached `reveal` while the first was awaiting `place` (which shows the popover), scrolled a hidden panel and cleared the flag. Gate the step on the readiness flag set by the pass that does the work (`_popoverWired`). One live run proves nothing: repeat 6×, and keep the one passing run as the control. `OptionPicker` has the same shape, unmeasured.
- 2026-11-28 · Tesseract

### A mutation of a `.razor.css` leaks into the live stand's bundle once a test run rebuilds Web
- **Cause / check:** `dotnet test tests/Architecture` rebuilds Web, so the served scoped-CSS bundle came from the mutated file. After a CSS mutation test rebuild Web, restart the server, and re-measure; discard numbers taken in between.
- 2026-11-26 · Brushka

### A Razor component calling a `Set…Async` / `Create…Async` on ANY store trips `DomainRejectionGuardTests` until it has an unfiltered `catch`
- **Cause / check:** the guard reads the `.razor` text and wants `DomainAction.TryAsync`, a domain-code catch, or a plain `catch (Exception)`; a filtered `catch … when` is no net. Wrap a best-effort store call in a plain `catch (Exception)`; run the WHOLE Architecture project.
- 2026-11-24 · Brushka

### A container query on `.flow-content` is the viewport minus the rail AND its gap (116 px at 1280) — measure it, and `H.open` takes `W`/`H`, not `vp`
- **Cause / check:** the rail and gap take 116 px, and `open()` reads `o.W`/`o.H`. Print `innerWidth` and the `.flow-content` width at each size before choosing the number.
- 2026-11-23 · Tesseract

### `autofocus` on a field shows no keyboard in an installed iOS PWA, and a tap on the already-focused field often does not open one
- **Symptom:** S1 on prod (#11161): in the installed iPhone PWA the sign-in field never opened the keyboard.
- **Cause / check:** iOS standalone focuses an autofocused field without a gesture and shows no keyboard. Remove `autofocus` (`SignInPage`); a component test that the step has none proves it. Only an iPhone in PWA mode proves the keyboard.
- 2026-11-22 · owner's report, Brushka

### A sheet that is a flex item and holds a `nowrap` line is as wide as the line, whatever `min-width: 0` says
- **Cause / check:** the shell is `margin: 0 auto` in a flex column, so its width is the `nowrap` line's min-content. `width: 100%` with `max-width` fixes it; compare `getBoundingClientRect().width` with the container at 390.
- 2026-11-20 · Brushka

### CSS gates that only the push shows: colour literals, undeclared properties, breakpoints, stylelint
- **Symptom:** `DesignRuleRatchetGuardTests` on a board's hex (#9735, #11429), `TokenAllowlistGuardTests` on `var(--fold-room)` (#11427), `BreakpointScaleCssGuardTests` on a 1200 px `@media` (#7553): red `main`.
- **Cause / check:** the literal baseline only shrinks; every `var(--x)` resolves to the theme or the SAME file (a script-set one declares its default); a `@media` width is a scale step (600 / 768 / 1024 / 1366). `npx --no-install stylelint <files>` for formatting (four decimals at most, `overflow-y` needs `overflow-x`, no `opacity` on `:disabled`). Run the whole Architecture project before pushing `src/Web` CSS.
- 2026-11-07 … 2026-11-26 · Tesseract, Brushka

### A value read from the request in `OnInitialized` is gone when the circuit starts
- **Cause / check:** `InteractiveServer` initialises a page twice (prerender with `HttpContext`, then circuit start without) and the second pass wipes a plain field. Use `[PersistentState]` written only when `Http is not null`; verify in a browser past circuit start, never with `curl`.
- 2026-11-17 · Tesseract

### A detail route has no row in #8226, so `board-gate` refuses the PR; and a new operator error code is three places
- **Symptom:** `/platform/studios/{studioid} has no row in #8226` at `pr open` (#11537, #11539); `ATable_HasNoRowThatWasNotRecorded` «Expected: 15, Actual: 17» after a new code.
- **Cause / check:** one row per `@page` route (and one in `docs/ui/sitemap.md`; a JS import via `OptionalJsModule`, #7632); a detail route has none, so add it: `table-set.js --add '<route>' --after '<list route>' --boards=… --state=…` (dry run, `--apply` writes; same guards as an edit, flowos-ops#3184; `board-gate` names it). A new operator-provoked code needs its `OperatorErrorKeys` row, a key in BOTH resx files and the count in `OperatorErrorKeysTests`.
- 2026-11-26 · Brushka

### A field added to a command is missed at a door that lives in a `.razor` file
- **Symptom:** #7635 layer 2: every `.cs` caller of `CreateBookingCommand` passed `BookedThrough`, the tests were green, and a live `/s` booking stored it empty: `BookingPage.razor` builds the command itself (two calls).
- **Check:** `grep -rn "TheCommand(" src --include=*.cs --include=*.razor`, then read one stored row after a live action through each door.
- 2026-12-02 · Tesseract

### A CSS-only change looks like it failed: `css/app.css` is not fingerprinted
- **Check:** `fetch('/css/app.css',{cache:'no-store'})` for your rule; an injected `<style>` is dropped by the CSP, use `element.style.setProperty`. · 2026-09-04 · Tesseract

### The UI PR gate reads the body file BEFORE the command runs, wants a `Table:` line per route, and an override only as the first token
- **Symptom:** `pr open` / `issue finish` refused: «body file … not found — write it in an earlier call», or «no `Table:` line» for a route the change did not touch.
- **Cause / check:** write the body with the Write tool in an EARLIER call (`--body-file <literal path>`, no `$VAR`). `Board:` and `Table:` start a line (`Board: <file>.html`, or `Board: N/A - <reason>`); each served route needs `Table: #8226 · <route> · <state>` equal to the live row, with the route NOT in backticks (refused for `/s/{Slug}/book/{SlotId}`, #11964), a component-only diff `Table: none - <component>`. `FLOWOS_BOARD_GATE_OFF=1` only as the FIRST token, on the owner's word. Never edit #8226's body whole.
- 2026-10-25 … 11-29 · Tesseract, Brushka

### One board holds several blocks: a line found by text may belong to another one
- **Cause / check:** #11683 took the «Сьогодні» agenda row of `ActualRent` for its «Потребує дії» row. Read which block the markup sits in before copying it.
- 2026-11-28 · Brushka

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
- **Cause / check:** the test takes the first `@media (max-width: 767.98px)` block of `LandingLayout.razor.css` as the accordion's. Add phone rules INSIDE that block, never as a second one before it, and run the Component project after a stylesheet edit (fix: #11498).
- 2026-11-25 · Brushka (found), Tesseract (approved it with ci pending)

### Kept `[PersistentState]` is keyed by the component, not the address
- **Symptom:** a rate-limit verdict kept across the circuit start would have covered any link the circuit was then opened on (#11604, found by `/code-review`; not reproduced with a forged start).
- **Cause / check:** a value that answers «may THIS be read» is persisted together with what it judged and trusted only for it (`Web/Security/LinkVerdict.cs`, `LinkVerdictTests`). A navigation inside a circuit has no `HttpContext` and no kept value: count it against the address captured at circuit start.
- 2026-11-28 · Brushka
