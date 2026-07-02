# DisciplineChips — spec

| field | value |
|---|---|
| **Type** | `DisciplineChips` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/DisciplineChips.razor` |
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

- Confirm element-colour tokens exist and each selected chip tones in its element colour (not a generic take). (#1882)
