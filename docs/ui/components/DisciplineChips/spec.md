# DisciplineChips — spec

| field | value |
|---|---|
| **Type** | `DisciplineChips` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/DisciplineChips.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Chips |
| **Vocabulary** | *(field control)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Discipline category body: **line-field search + canon chips + error**. Extracted from `DisciplineGate` so the multi-category settings surface can host it inline (the host owns the drum + contextual dock).

## API

| Parameter | Type | Purpose |
|---|---|---|
| `Entries` | `IReadOnlyList<DisciplineTaxonomyEntry>` | Available disciplines. |
| `Selected` | `ISet<string>` | Selected ids (multi). |
| `OnToggle` | `EventCallback<string>` | Toggle one. |
| `Error` | `string?` | Inline error (line + label in `--err`). |

## Behaviour (§2)

- **No per-chip подложка.** Unselected = plain text tap-target (no box). **Selected = a tonal plane + text in the discipline's у-сін element colour** (`--wood/--fire/--earth/--metal/--water`).
- **The element is never labelled — colour is the only signal.** Flat, logically-ordered wrap.
- Search = the ratified line-field with a leading icon.

## Composition

- **Composes:** `FlowLineField` (search), the canon chips.
- **Composed by:** `DisciplineGate`, the settings-drum disciplines category.

## Discrepancies / backlog

- ~~**Selected chips hardcode hex literals, so they do not follow the dark theme.**~~ **RESOLVED (#2458).** Found by the canon-rot sweep (#2460) and fixed the same day: `DisciplineChips.razor.css:79-88` now tones each selected chip with `var(--wood)` / `var(--fire)` / `var(--earth)` / `var(--metal)` / `var(--water)` (+ a `color-mix` wash), so `[data-theme="dark"]` re-tints them like every other element-coloured surface. **What made this survive so long is worth keeping:** the spec used to carry a bullet asking to "confirm element-colour tokens exist and each selected chip tones in its element colour" — and on its face that check *passed* (the tokens exist, the chips do tone). The defect was one layer down, in the mechanism, and invisible in the light theme. A canon check that only confirms the visible outcome, in one theme, will keep missing this class of bug.
