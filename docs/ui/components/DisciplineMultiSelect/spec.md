# DisciplineMultiSelect — spec

| field | value |
|---|---|
| **Type** | `DisciplineMultiSelect` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/DisciplineMultiSelect.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Discipline multiselect |
| **Trace ID** | TRC-UI-DISCIPLINE-SELECTION-001 |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — replaces `DisciplineChips` (settings/gate) and `.ob-disc-row` (onboarding), FlowOS#4104 |

The single discipline-selection component for every surface that lets someone pick disciplines: settings (`Practitioner/SettingsPage`, `Student/SettingsPage`, `StudioSettingsBody`, `AdminDisciplinesSettingsBody` — not `PracticeSettingsBody`, a sibling section on the same page with no discipline picker of its own), `DisciplineGate`, and onboarding (`/onboarding/host` step 3). **Closes the deferred path-B unification** (owner ruling 2026-07-16 deferred it; #2815/#2889 shipped onboarding-only path A) — one component, two render `Mode`s, not two implementations.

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
| `MaxSelected` | `int?` | FlowOS#5318. `null` (default) = no cap — studio/admin taxonomy (what the studio OFFERS) and `PractitionerDirectoryPage`'s filter never set it. When set (personal role selection: `Practitioner/SettingsPage`, `Student/SettingsPage`, `DisciplineGate`), caps how many of `Entries` may be selected at once. |

## Behaviour (§2)

- **Trigger (`Dropdown` mode only).** The canon Select shape: a line + chevron, small label above, **no box**. Shows a summary of the current selection (`N обрано` / the single name when exactly one is selected / **`Усі` when none**) — never a raw comma-joined list, which would overflow the line. Clicking opens the panel.
  - **The empty state says `Усі`, not the label (FlowOS#4964).** It read *the label alone when none* until then, which — combined with §2's own "small label above" — printed the same words twice, one line above the other, in the control's DEFAULT state: `dms-label` rendered `Label`, and `TriggerText`'s `0 => Label` rendered it again. Both rules were being obeyed; obeying both is what doubled it, which is why this is a canon fix and not a code slip. It was visible on production `/practitioners` as «Фільтр за дисципліною» twice over, and a screen reader read the span and then the button with the same accessible name.
  - The rule the three cases now share: **the trigger states the SELECTION, the label above states what is being selected.** Repeating the label in the empty slot states nothing — `Усі` states that nothing is narrowed, which is the one fact the other two summaries already carry. Generic on purpose (`Common.All`), not «Усі дисципліни»: the trigger sits directly under its own label, so the noun is already on screen, and the component is driven by whatever `Label` its consumer passes.
- **Panel — same no-JS-interop idiom as `FlowAccountMenu`/`CreateMenu` (§6b).** A `bool _open` flips on trigger click; closing is the trigger again, `Escape`, or an invisible full-viewport catch-click behind the panel — no portaling, no nested-sheet stacking-context trap (component-canon §detail-sheet rule). In `Inline` mode the panel content renders unconditionally, with no trigger and no open/close state.
- **Search.** When `EnableSearch`, a line-field with a leading search icon sits at the top of the panel (reused from the old `DisciplineChips` toolbar, unchanged). Matches against the raw taxonomy `Name` **or** the RESOLVED (localized) display name (`DisciplineDisplayName.Resolve`, fixed FlowOS#4118) — a uk-UA visitor must be able to search for exactly the text a row shows them ("Цигун"), not only its English taxonomy key ("Qigong").
- **Select-all row.** A **native checkbox** (`accent-color: --take`, per §2's Checkbox rule — this is the one native checkbox on the surface) in a **tri-state**: checked when every filtered entry is selected, unchecked when none is, `indeterminate` (set via the DOM property post-render — HTML has no attribute for it) otherwise. Clicking it fires `OnToggleAll` with the *opposite* of "all selected" (so a partial or empty selection selects all; a full selection clears).
- **Discipline rows ARE checkbox rows (owner ruling, 2026-08-15, FlowOS#4118 — supersedes the 2026-08-14 scoping ruling).** Each row is a `FlowCheckbox` (native input, `accent-color: --take`, same idiom as select-all) plus a small element-identity dot (`.dms-dot`, ~8px circle, coloured with the raw `--wood/--fire/--earth/--metal/--water` token — a "discipline identity token" per component-canon §2, not the `-ink` twin: the dot carries no text, so #3595's AA-contrast requirement doesn't apply to it) before the name. Ordered by taxonomy `Element`; **the element is still never spelled out in words** — the dot's colour is the only signal.
- **Width (FlowOS#5475).** The root carries `min-width: min(280px, 100%)`, so the panel can never be narrower than one of its own option rows. Without it the component inherits whatever intrinsic width its consumer's layout gives it, and a **flex** consumer gives it `max-content` — whose widest line is the uppercase `dms-label`, not the trigger value. That shipped as a **152px** panel on `/practitioners` at every viewport (1280, 1440 and 390 alike), listing 37 disciplines through a 140px window. The floor lives on the component, not on the consumer: the panel is pinned `left:0;right:0` to this root, so this is the only place that can hold the invariant for every call site.
- **Scrolling — one axis, and it is stated.** The panel's row list scrolls (`overflow-y:auto`, the global thin brand-tinted scrollbar rule, §4) with a bounded `max-height` so a long taxonomy never pushes the select-all row or the panel itself off-screen; the trigger/panel positioning keeps the panel on-screen (flips above the trigger near the viewport bottom). **`overflow-x: hidden` is declared explicitly** — CSS computes an unspecified axis from `visible` to `auto` as soon as the other one is not `visible`, so a horizontal scrollbar appears without anyone authoring it the first time a name outgrows the box. A long name **wraps** instead (`overflow-wrap: anywhere` on `.dms-name`, `min-width: 0` to release the flex min-content floor); it is never clipped and never opens a second scroll axis.
- **Keyboard.** Trigger: `Enter`/`Space` opens. Panel: `Tab` moves through search → select-all → rows in order; `Escape` closes and returns focus to the trigger; every row and the select-all control are natively focusable `<input type="checkbox">`s, so no custom roving-tabindex is needed.
- **Error.** Same as `DisciplineChips` — a line + label in `--err` below the panel/trigger.
- **Capped selection (`MaxSelected`, FlowOS#5318).** The select-all row is replaced by a live `N / Max` count (`Common.SelectedOfMax`) — bulk-selecting past a personal cap makes no sense to offer. A row not already selected disables (`FlowCheckbox.Disabled`, with `Title` stating the reason) once `Selected.Count` reaches `MaxSelected`; an already-selected row stays togglable so the person can still deselect. A `Common.SelectionLimitReached` note appears below the row list once the cap is hit, so the reason is visible in-panel, not only as a disabled-row tooltip. The count renders as soon as `MaxSelected` is set, so it is visible on the way to the limit, not only once it's hit; the note itself renders only once the cap is actually reached.

## Composition

- **Composes:** `FlowLineField`-equivalent search markup (inline, mirrors `DisciplineChips`'s toolbar), the canon Select trigger shape, `FlowCheckbox` (select-all and, since FlowOS#4118, every discipline row).
- **Composed by, `Inline` mode:** `DisciplineGate`, `AdminDisciplinesSettingsBody`, `Practitioner/SettingsPage` and `Student/SettingsPage` (both role settings pages), `HostOnboardingPage` step 3.
- **Composed by, `Dropdown` mode:** `StudioSettingsBody`, and — since FlowOS#4118 — `PractitionerDirectoryPage`'s discipline filter (reversing #4110's earlier defer-not-migrate ruling).
- **Supersedes:** `DisciplineChips` (spec retained, marked superseded — see [`../DisciplineChips/spec.md`](../DisciplineChips/spec.md)) and the onboarding-only `.ob-disc-row` markup (folded into this component's `Inline` mode, no longer a separate code path).

## Discrepancies / backlog

None open — the previous entry (the "Composed by" list not naming each consumer's `Mode`, found during #4118's research) is resolved above, verified against the shipped `Mode="…"` attributes in each `.razor` file (FlowOS#4103).
