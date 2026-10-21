# FlowInput — spec (folded)

Board: `canvas/ValidationPhone.html`, `canvas/ValidationDesk.html`, `canvas/StatesLight.html`, `canvas/StatesDark.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Type** | `FlowInput` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowInput.razor` |
| **Status** | **folded** → see [`FlowLineField`](../FlowLineField/spec.md) |

Duplicate native input → merge into FlowLineField (keep EditContext wiring).

This component is **not a separate blueprint** — its behaviour is documented under **[FlowLineField](../FlowLineField/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).
