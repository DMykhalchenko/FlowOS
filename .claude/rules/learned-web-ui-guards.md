---
paths:
  - "src/Web/**"
  - "docs/ui/**"
  - "tests/Architecture/**"
---

# Learned gotchas — Web UI: the guards and PR gates a change trips

Trace ID: TRC-PROC-LEARNED-RULES-001

What reds CI or refuses the PR; runtime traps of the circuit and CSS are in `learned-web-ui-traps.md`. Same entry contract as `learned-gotchas.md`.

## Entries

### A Razor component calling a `Set…Async` / `Create…Async` on ANY store trips `DomainRejectionGuardTests` until it has an unfiltered `catch`
- **Cause / check:** the guard reads the `.razor` text and wants `DomainAction.TryAsync`, a domain-code catch, or a plain `catch (Exception)`; a filtered `catch … when` is no net. Wrap a best-effort store call in a plain `catch (Exception)`; run the WHOLE Architecture project.
- 2026-11-24 · Brushka

### CSS gates that only the push shows: colour literals, undeclared properties, breakpoints, stylelint
- **Symptom:** `DesignRuleRatchetGuardTests` on a board's hex (#9735, #11429), `TokenAllowlistGuardTests` on `var(--fold-room)` (#11427), `BreakpointScaleCssGuardTests` on a 1200 px `@media` (#7553): red `main`.
- **Cause / check:** the literal baseline only shrinks; every `var(--x)` resolves to the theme or the SAME file (a script-set one declares its default); a `@media` width is a scale step (600 / 768 / 1024 / 1366). `npx --no-install stylelint <files>` for formatting (four decimals at most, `overflow-y` needs `overflow-x`, no `opacity` on `:disabled`). Run the whole Architecture project before pushing `src/Web` CSS.
- 2026-11-07 … 2026-11-26 · Tesseract, Brushka

### A detail route has no row in #8226, so `board-gate` refuses the PR; and a new operator error code is three places
- **Symptom:** `/platform/studios/{studioid} has no row in #8226` at `pr open` (#11537, #11539); `ATable_HasNoRowThatWasNotRecorded` «Expected: 15, Actual: 17» after a new code.
- **Cause / check:** one row per `@page` route (and one in `docs/ui/sitemap.md`; a JS import via `OptionalJsModule`, #7632); a detail route has none, so add it: `table-set.js --add '<route>' --after '<list route>' --boards=… --state=…` (dry run, `--apply` writes; same guards as an edit, flowos-ops#3184; `board-gate` names it). A new operator-provoked code needs its `OperatorErrorKeys` row, a key in BOTH resx files and the count in `OperatorErrorKeysTests`.
- 2026-11-26 · Brushka

### The UI PR gate reads the body file BEFORE the command runs, wants a `Table:` line per route, and an override only as the first token
- **Symptom:** `pr open` / `issue finish` refused: «body file … not found — write it in an earlier call», or «no `Table:` line» for a route the change did not touch.
- **Cause / check:** write the body with the Write tool in an EARLIER call (`--body-file <literal path>`, no `$VAR`). `Board:` and `Table:` start a line (`Board: <file>.html`, or `Board: N/A - <reason>`); each served route needs `Table: #8226 · <route> · <state>` equal to the live row, the route NOT in backticks (#11964), a component-only diff `Table: none - <component>`. `FLOWOS_BOARD_GATE_OFF=1` only as the FIRST token, on the owner's word. Never edit #8226's body whole.
- 2026-10-25 … 11-29 · Tesseract, Brushka

### A new `@media (max-width: 767.98px)` block placed before the footer accordion's reds `main`: a guard reads the FIRST one
- **Cause / check:** the test takes the first `@media (max-width: 767.98px)` block of `LandingLayout.razor.css` as the accordion's. Add phone rules INSIDE that block, never as a second one before it, and run the Component project after a stylesheet edit (fix: #11498).
- 2026-11-25 · Brushka (found), Tesseract (approved it with ci pending)

### A new anonymous `@page` route reds four Architecture guards at once
- **Check:** `SitemapPolicy` (advertised or excluded), `SitemapCoverageTests.Excluded/Indexed`, `docs/ui/sitemap.md`, `FlowSheetPresentationGuardTests` for a `Centered` sheet; when dark, the 404 regex of `PublicSurfaceExistenceMiddleware`; a #8226 row (#12238). · 2026-12-05

### A CSS rewrite or a razor `@code` literal reds the design ratchets one at a time
- **Check:** a file that reaches 0 colour literals leaves the baseline; `outline: none` needs `:focus-visible`; use `outline: var(--focus-ring); outline-offset: var(--focus-ring-offset)` (OwnTakeRing). A Cyrillic literal in `@code` (data too) goes in a `.cs` file. A `.razor.css` rule never reaches `MarkupString` markup: `::deep` under a scoped parent (#7619). Run `tests/Architecture` before pushing. · 2026-12-08 … 12-11 · Brushka, Tesseract

### A new string renders as its own key: the component uses another resource than the one edited
- **Cause / check:** `EventDetail` / `EventStudentView` localise from `PublicResource`, most pages from `SharedResource` (#13219). `grep -n IStringLocalizer <component>` before editing a `.resx`; a plural suffix is `.One/.Few/.Many`, capitalised. · 2026-12-19 · Brushka

### A stack layer cut on its own branch: `push` and `pr open` refuse, or the PR closes the issue early
- **Cause / check:** the work context stays on the issue's branch, so pass `--branch <layer>`; `pr open --relates` also needs `--title`. A branch cut by `issue start` is GitHub-linked, so its PR closes the issue even with `Related:`: open a non-closing layer from a new unlinked branch (#12592 → #12593). `EMPTY_COMMANDS_RUN` wants the text on the `Commands run` line itself. · 2026-12-04 … 12-11
