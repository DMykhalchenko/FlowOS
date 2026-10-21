# FlowField — spec

| field | value |
|---|---|
| **Type** | `FlowField` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowField.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 — Fields & selection |
| **Vocabulary** | *(field wrapper)* |
| **Board** | `canvas/ValidationPhone.html`, `canvas/ValidationDesk.html`, `canvas/StatesLight.html`, `canvas/StatesDark.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |

Form-field **wrapper** (TRC-UI-FORMS-FIX-001 §1): `label → input → optional help` with consistent vertical rhythm. The label **wraps** the input (implicit association — tapping the label focuses it), so no `id`/`for` wiring. Structural — carries no control of its own; hosts a line-field / select / checkbox.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Label` | `string` | — | Field label (wraps the input). |
| `ChildContent` | `RenderFragment?` | — | The control (`FlowLineField` / `FlowSelect` / native input). |
| `Help` | `string?` | `null` | Optional help line under the control. |

## States

Stateless wrapper — visual state (focus grow-underline, error, disabled) belongs to the hosted control ([FlowLineField](../FlowLineField/spec.md) §2). `Help` renders as a quiet `--sumi-3` line; error text replaces/augments it in `--err`.

## Composition

- **Composes:** `ChildContent` (a field control).
- **Composed by:** `FlowForm` rows, settings bodies, auth pages.

## Discrepancies / backlog

- Overlaps conceptually with `FlowLineField` (which also renders its own label). Clarify the division: `FlowField` = generic label+help wrapper for **non-line-field** controls (select/checkbox); `FlowLineField` self-labels. Avoid double labels. (#1882)
