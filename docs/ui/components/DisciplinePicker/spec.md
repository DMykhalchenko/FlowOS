# DisciplinePicker — spec

| field | value |
|---|---|
| **Type** | `DisciplinePicker` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/DisciplinePicker.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Chips (single) |
| **Board** | `canvas/SelectPhone.html`, `canvas/SelectDesk.html`, `canvas/TeachDisc.html`, `canvas/DiscTaxonomy.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | **retired (#2469)** — **deleted**: zero call sites anywhere in `src/`. The disciplines gates render their own chips; nothing ever rendered this. A component the app never mounts is dead code with more syntax. |

> ⚠ **This component no longer exists.** The file was deleted in #2469 — dead UI code with a live spec is
> **bait**: a future implementer reuses it, and the spec is what tells them it is real. This page is kept as the
> historical record of what the component was and why it went, not as a description of anything in the tree.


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
