# DisciplineChips — spec

| field | value |
|---|---|
| **Type** | `DisciplineChips` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/DisciplineChips.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Chips |
| **Trace ID** | TRC-UI-DISCIPLINE-SELECTION-001 |
| **Vocabulary** | *(field control)* |
| **Board** | `canvas/TeachDisc.html`, `canvas/TeachDiscPublic.html`, `canvas/TeachDiscDetail.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | **superseded** — replaced by [`DisciplineMultiSelect`](../DisciplineMultiSelect/spec.md) (FlowOS#4104). Spec kept as a historical record; do not build new consumers against this component. **The chip-cloud presentation itself returned in #7150** as `DisciplineMultiSelect`'s `Cloud` mode (teacher/student settings only) — rebuilt inside that component, not by reviving this one. |

Discipline category body: **line-field search + canon chips + error**. Extracted from `DisciplineGate` so the multi-category settings surface can host it inline (the host owns the drum + contextual dock).

## API

| Parameter | Type | Purpose |
|---|---|---|
| `Entries` | `IReadOnlyList<DisciplineTaxonomyEntry>` | Available disciplines. |
| `Selected` | `ISet<string>` | Selected ids (multi). |
| `OnToggle` | `EventCallback<string>` | Toggle one. |
| `Error` | `string?` | Inline error (line + label in `--err`). |

## Behaviour (§2)

- **No per-chip подложка.** Unselected = plain text tap-target (no box). **Selected = a tonal plane in the discipline's у-сін element colour** (`--wood/--fire/--earth/--metal/--water`) **+ the label in that element's `-ink` twin** (`--wood-ink/--fire-ink/--earth-ink/--metal-ink/--water-ink`, #3595).
- **Why the label is not the base tone.** The plane is a 14% wash of the element, so the label sits on something within a hair of plain paper — and the base tones measure 2.01–3.01:1 there in light (`--metal` 2.01, `--earth` 2.06, `--wood` 2.53, `--fire` 3.01, `--water` 4.05). Every one of them passes in **dark**, which is why a single-theme look never caught it. The twin holds the **same hue** (drift ≤ 0.7°) and moves only lightness/saturation, so the label still reads as the same element as its aura — the owner's explicit condition when ruling this on 2026-08-05.
- **The element is never labelled — colour is the only signal.** Flat, logically-ordered wrap. That rule is about never *spelling out* the element in words; it is not a licence for text under AA.
- Search = the ratified line-field with a leading icon.

## Composition

- **Composes:** `FlowLineField` (search), the canon chips.
- **Composed by:** `DisciplineGate`, the settings-drum disciplines category.

## Discrepancies / backlog

- ~~**Selected chips hardcode hex literals, so they do not follow the dark theme.**~~ **RESOLVED (#2458).** Found by the canon-rot sweep (#2460) and fixed the same day: `DisciplineChips.razor.css:79-88` now tones each selected chip with `var(--wood)` / `var(--fire)` / `var(--earth)` / `var(--metal)` / `var(--water)` (+ a `color-mix` wash), so `[data-theme="dark"]` re-tints them like every other element-coloured surface. **What made this survive so long is worth keeping:** the spec used to carry a bullet asking to "confirm element-colour tokens exist and each selected chip tones in its element colour" — and on its face that check *passed* (the tokens exist, the chips do tone). The defect was one layer down, in the mechanism, and invisible in the light theme. A canon check that only confirms the visible outcome, in one theme, will keep missing this class of bug.
- ~~**One still-live consumer of the pattern, not the component.** `PractitionerDirectoryPage`'s `.pd-chips` filter bar (#4007) follows this component's flat/searchable/colour-grouped shape but was never a literal composition of `DisciplineChips` — bespoke markup, kept deliberately after FlowOS#4104 superseded this component.~~ **RESOLVED (#4118).** `.pd-chips` is gone — the page now composes `DisciplineMultiSelect` (`Dropdown` mode) directly, reversing #4110's earlier defer-not-migrate ruling. See `docs/ui/pages/practitioners/spec.md` § Component choice for the current state. No component in the tree still reimplements this pattern outside `DisciplineMultiSelect` itself.
