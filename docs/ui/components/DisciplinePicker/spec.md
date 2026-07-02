# DisciplinePicker — spec

| field | value |
|---|---|
| **Type** | `DisciplinePicker` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/DisciplinePicker.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Chips (single) |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

**Single-select** discipline chooser — the single sibling of [DisciplineChips](../DisciplineChips/spec.md) (multi).

## API
| Parameter | Type | Purpose |
|---|---|---|
| `Entries` | list | Options. |
| `Selected`/`SelectedChanged` | entry? | Chosen one (two-way). |
| `Label` | string | Field label. |

## Behaviour (§2)
- Same chip language (no box); the selected discipline tones in its **element colour** (colour is the signal). Exactly one selected.

## Discrepancies / backlog
- Unify with `DisciplineChips` (one chip component, single/multi mode). (#1882)
