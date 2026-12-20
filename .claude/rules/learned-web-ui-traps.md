---
paths:
  - "src/Web/**"
  - "docs/ui/**"
  - ".claude/skills/verify/**"
---

# Learned gotchas — Web UI: CSS, the circuit, the UI PR gates and the screenshot tooling

Trace ID: TRC-PROC-LEARNED-RULES-001

Scoped to the UI surface: loaded when a matching file is opened. Same entry contract as `learned-gotchas.md`; guards and PR gates are in `learned-web-ui-guards.md`, live verification in `learned-web-verify.md` and `learned-web-verify-local.md`. The dates are those of the session notes these came from.

## Entries

### A one-shot «do it after render» flag is spent by a SECOND after-render pass while the first still awaits JS
- **Symptom:** the time popover opened at 00:00 although the field read 18:00 (#11585): `scrollTop` 0 in 3 of 4 live runs, 1276 in the fourth; the reveal existed and the code read right.
- **Cause / check:** opening renders twice; the second `OnAfterRenderAsync` reached `reveal` while the first was awaiting `place` (which shows the popover), scrolled a hidden panel and cleared the flag. Gate the step on the readiness flag set by the pass that does the work (`_popoverWired`). One live run proves nothing: repeat 6×, and keep the one passing run as the control. `OptionPicker` has the same shape, unmeasured.
- 2026-11-28 · Tesseract

### A mutation of a `.razor.css` leaks into the live stand's bundle once a test run rebuilds Web
- **Cause / check:** `dotnet test tests/Architecture` rebuilds Web, so the served scoped-CSS bundle came from the mutated file. After a CSS mutation test rebuild Web, restart the server, and re-measure; discard numbers taken in between.
- 2026-11-26 · Brushka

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

### A value read from the request in `OnInitialized` is gone when the circuit starts
- **Cause / check:** `InteractiveServer` initialises a page twice (prerender with `HttpContext`, then circuit start without) and the second pass wipes a plain field. Use `[PersistentState]` written only when `Http is not null`; verify in a browser past circuit start, never with `curl`.
- 2026-11-17 · Tesseract

### A CSS-only change looks like it failed: `css/app.css` is not fingerprinted
- **Check:** `fetch('/css/app.css',{cache:'no-store'})` for your rule; an injected `<style>` is dropped by the CSP, use `element.style.setProperty`. · 2026-09-04 · Tesseract

### One board holds several blocks: a line found by text may belong to another one
- **Cause / check:** #11683 took the «Сьогодні» agenda row of `ActualRent` for its «Потребує дії» row. Read which block the markup sits in before copying it.
- 2026-11-28 · Brushka

### Blazor renders `aria-checked="@bool"` as an empty attribute
- **Check:** a `bool` binds present-or-absent; write `aria-checked="@(x ? "true" : "false")"` and read the rendered attribute. · 2026-11-04 · Brushka

### An `EnterOver` sheet has no action dock from 768 px up unless it brings its own
- **Symptom:** the sheet's primary action was invisible on desktop and tablet widths while the phone looked right (#9482).
- **Cause / check:** from 768 px the shared dock is not drawn (`body:has(.fpa)`). Put `<FlowPanelActions />` inside the sheet; check the foot at 390 AND 1440 px.
- 2026-11-04 · Brushka
- **Twelve more, #11660:** each drew none. A foot inside a `FlowSheet` is also drawn by the page behind at 768 px (the dialog, `app.css` lifts the page's foot above the scrim for sheets WITHOUT one) and sits below the fold in a dialog that scrolls inside itself. Measure the foot's rect against the sheet's at 768 AND 1440 (`footsVisibleOnPage` must be 1 at 1440), not a screenshot. 2026-12-17 · Brushka
- Same from the other side (#13199): a `FlowSheet` handing keys with `Dock.Enter` draws them floating over the page from 768 px unless it holds `<FlowPanelActions />`; shoot 1440 and 768 of EVERY entry beside the board before `pr open`.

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

### Kept `[PersistentState]` is keyed by the component, not the address
- **Symptom:** a rate-limit verdict kept across the circuit start would have covered any link the circuit was then opened on (#11604, found by `/code-review`; not reproduced with a forged start).
- **Cause / check:** a value that answers «may THIS be read» is persisted together with what it judged and trusted only for it (`Web/Security/LinkVerdict.cs`, `LinkVerdictTests`). A navigation inside a circuit has no `HttpContext` and no kept value: count it against the address captured at circuit start.
- 2026-11-28 · Brushka

### Resume an action after sign-in (held twice: `follow-intent.js` #7319, `seek-intent.js` #12167)
- **Shape / check:** a tap mark in localStorage keyed by the ESCAPED path plus a `?x=1` marker on every way back; act only on the interactive pass when both are there, then `NavigateTo(replace)` without it. Test: mark present acts, absent does nothing and the marker is gone; a new phone account needs the return address allowed in `RegistrationReturnCookie`. · 2026-12-04
