# DisciplineMultiSelect — spec

| field | value |
|---|---|
| **Type** | `DisciplineMultiSelect` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/DisciplineMultiSelect.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Discipline multiselect |
| **Trace ID** | TRC-UI-DISCIPLINE-SELECTION-001 |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — replaces `DisciplineChips` (settings/gate) and `.ob-disc-row` (onboarding), FlowOS#4104 |

The single discipline-selection component for every surface that lets someone pick disciplines: settings (Practitioner/Student/Admin `DisciplinesSettingsPage`, `PracticeSettingsBody`, `AdminDisciplinesSettingsBody`), `DisciplineGate`, and onboarding (`/onboarding/host` step 3). **Closes the deferred path-B unification** (owner ruling 2026-07-16 deferred it; #2815/#2889 shipped onboarding-only path A) — one component, two render `Mode`s, not two implementations.

Owner reference for the *interaction* shape (dropdown trigger, "select all" affordance, scrollable checkbox-style list): https://mdbootstrap.com/docs/standard/extended/multiselect/. The *visual chrome* of that reference — a bordered box input with floating label — is **not** adopted: it conflicts with this system's flat, no-box law (§0; see also the retired `.flow-panel` boxed-root fix). The trigger instead reuses the canon **Select** shape (§2: line + chevron, small label above, no box).

## API

| Parameter | Type | Purpose |
|---|---|---|
| `Entries` | `IReadOnlyList<DisciplineTaxonomyEntry>` (required) | Available disciplines, taxonomy order (by `Element`). |
| `Selected` | `ISet<string>` (required) | Selected discipline names (multi). |
| `OnToggle` | `EventCallback<string>` | Toggle one discipline. |
| `OnToggleAll` | `EventCallback<bool>` | Select-all row: `true` = select every entry, `false` = clear. |
| `Label` | `string` (required) | The trigger's small label above the line (e.g. «Дисципліни»). Unused in `Inline` mode. |
| `Mode` | `DisciplineMultiSelectMode` | `Dropdown` (default) — collapsed Select-shaped trigger, opens a panel. `Inline` — the panel content renders directly, no trigger/collapse (onboarding step 3, which has nothing else on the step to save space for). |
| `Error` | `string?` | Inline error (line + label in `--err`). |
| `EnableSearch` | `bool` | Shows the line-field search above the list when `true` (default `true`; long taxonomies benefit, a short one may opt out). |

## Behaviour (§2)

- **Trigger (`Dropdown` mode only).** The canon Select shape: a line + chevron, small label above, **no box**. Shows a summary of the current selection (`N обрано` / the single name when exactly one is selected / the label alone when none) — never a raw comma-joined list, which would overflow the line. Clicking opens the panel.
- **Panel — same no-JS-interop idiom as `FlowAccountMenu`/`CreateMenu` (§6b).** A `bool _open` flips on trigger click; closing is the trigger again, `Escape`, or an invisible full-viewport catch-click behind the panel — no portaling, no nested-sheet stacking-context trap (component-canon §detail-sheet rule). In `Inline` mode the panel content renders unconditionally, with no trigger and no open/close state.
- **Search.** When `EnableSearch`, a line-field with a leading search icon sits at the top of the panel (reused from the old `DisciplineChips` toolbar, unchanged).
- **Select-all row.** A **native checkbox** (`accent-color: --take`, per §2's Checkbox rule — this is the one native checkbox on the surface) in a **tri-state**: checked when every filtered entry is selected, unchecked when none is, `indeterminate` (set via the DOM property post-render — HTML has no attribute for it) otherwise. Clicking it fires `OnToggleAll` with the *opposite* of "all selected" (so a partial or empty selection selects all; a full selection clears).
- **Discipline rows are NOT checkbox rows.** Owner ruling, 2026-08-14 (resolving the conflict between the native-checkbox canon rule and the discipline element-colour law at scoping time): each row keeps the **existing** discipline visual law verbatim — unselected = plain tonal-free row + name (a tap target, no box); selected = the row **tones in its element colour** (`--wood/--fire/--earth/--metal/--water`) with the label in that element's `-ink` twin (#3595) **+ a trailing check glyph** (not a checkbox input). Ordered by taxonomy `Element`; **the element is never spelled out in words** — colour + the check glyph are the only signals, identical to `DisciplineChips` and the retired `.ob-disc-row`.
- **Scrolling.** The panel's row list scrolls (`overflow-y:auto`, the global thin brand-tinted scrollbar rule, §4) with a bounded `max-height` so a long taxonomy never pushes the select-all row or the panel itself off-screen; the trigger/panel positioning keeps the panel on-screen (flips above the trigger near the viewport bottom).
- **Keyboard.** Trigger: `Enter`/`Space` opens. Panel: `Tab` moves through search → select-all → rows in order; `Escape` closes and returns focus to the trigger; each row and the select-all control are natively focusable (`<input type="checkbox">` / `<button>`), so no custom roving-tabindex is needed.
- **Error.** Same as `DisciplineChips` — a line + label in `--err` below the panel/trigger.

## Composition

- **Composes:** `FlowLineField`-equivalent search markup (inline, mirrors `DisciplineChips`'s toolbar), the canon Select trigger shape, a native tri-state checkbox.
- **Composed by:** `DisciplineGate`, the three role `DisciplinesSettingsPage`s, `PracticeSettingsBody`, `AdminDisciplinesSettingsBody` (all `Dropdown` mode); `HostOnboardingPage` step 3 (`Inline` mode).
- **Supersedes:** `DisciplineChips` (spec retained, marked superseded — see [`../DisciplineChips/spec.md`](../DisciplineChips/spec.md)) and the onboarding-only `.ob-disc-row` markup (folded into this component's `Inline` mode, no longer a separate code path).

## Discrepancies / backlog

- None yet — new component, FlowOS#4104.
