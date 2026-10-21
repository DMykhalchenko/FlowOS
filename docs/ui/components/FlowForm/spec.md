# FlowForm — spec

| field | value |
|---|---|
| **Type** | `FlowForm` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowForm.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §0 · §4a (editing surface) |
| **Vocabulary** | *(form layout)* |
| **Board** | `canvas/ValidationPhone.html`, `canvas/ValidationDesk.html`, `canvas/ValidationRules.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |

Form **body layout** for the §4a editing surface (ratified, smith 2026-07-07): a stack of **flat line-fields** — no width-capped bordered column, no full-bleed inputs card. Each row is `label · value · hairline underline` (lines not boxes, §0); paired numerics collapse into a **two-up row**. Actions never live inside the form — they defer to the **bottom action dock** (§4a) on `FlowCreatePanel`.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `ChildContent` | `RenderFragment?` | — | `FlowLineField` rows, two-up rows, segmented / chip fields, and the Учасники section. |
| `Class` | `string?` | `null` | Extra CSS on `.flow-form`. |

## Behaviour

- **Flat line-fields.** Each field: label (10px uppercase, `--sumi-3`) · value (15–16px, `--sumi`) · hairline bottom border (`--line-1`). Placeholder value in `--sumi-4`. No card, no box, no floating label.
- **Two-up row.** Two related numerics side by side, split by a vertical hairline (`--line-1`) — Початок/Кінець, Місткість/Ціна, Занять/Строк, Ціна/На складі.
- **Discipline dot.** A discipline field prefixes the element colour dot (`--fire`/`--water`/… §7).
- **No inline actions (§4 / §4a).** Never a stack of full-width buttons and never a centred `form-actions` row — the shell's bottom **action dock** carries Скасувати · Створити / Зберегти.

## Composition

- **Composes:** `FlowLineField` rows, `FlowSegmented`, chips, the two-up row, the Учасники participant list.
- **Composed by:** `FlowCreatePanel` (§4a editing surface) — event/class, client (CRM), membership, product, add-teacher, payment, collaboration, studio/hall.

## Discrepancies / backlog

- The old width-capped `FlowForm` (≤640px bordered column, actions on a `FlowPlate`) is retired for create/edit — folded into the §4a flat body + action dock. Auth pages that still use a centred column reconcile separately. (#1885/#1886)
