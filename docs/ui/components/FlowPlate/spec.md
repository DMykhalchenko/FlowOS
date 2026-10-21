# FlowPlate — spec

| field | value |
|---|---|
| **Type** | `FlowPlate` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowPlate.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §3 (dock-plate keys) · §4 (grouped actions) |
| **Vocabulary** | Plate |
| **Board** | `canvas/ConnLost.html`, `canvas/ConnReloaded.html`, `canvas/MainAlarm.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |

The grouping container in the **dock-plate visual language** (TRC-UI-CONTROLS-001): a flat tonal plate (`--paper-1`, rounded, `overflow`-clipped) that holds a group of **keys** as its **cells**. Justified by **semantic grouping, not decoration** (§4: full-width single-action buttons are forbidden — group them here). Inherits the ratified [FlowButton](../FlowButton/spec.md) interaction language.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `ChildContent` | `RenderFragment?` | — | The grouped keys / rows. |
| `Class` | `string?` | `null` | Extra CSS on `.fp`. |
| `Role` | `string?` | `null` | ARIA role (e.g. `group`, `toolbar`). |
| `AriaLabel` | `string?` | `null` | Accessible name for the group. |

## Behaviour

- The plate is **one flat tonal panel** — no fill per child, no shadow, no border. Depth is tone, curvature is radius.
- Children are **cells**: each fills its slot edge-to-edge; the plate's `overflow:hidden` clips the outer cells to the panel radius (**key boundary = panel boundary**).
- **Two arrangements:** inline keys (a key row — vertical separators between cells) or stacked rows (e.g. the provider list — horizontal separators between rows).

## Separators

Hairline slits between cells: **vertical** between inline keys (ratified variant A), **horizontal** between stacked rows. Static, faded at the ends, **do not move on press**.

## States

Per **cell**, inherited from the ratified key language: `hover` (faint cell-tone) · `press` (full cell-recess, content sinks 1.5px — the panel showing through) · `focus` (soft cell-tone, no outline) · `disabled`. The plate itself is stateless.

## Composition

- **Composes:** `ChildContent` — `FlowButton` keys / links / rows.
- **Composed by:** `AuthDock` (auth key row), the provider list inside «Соцмережі», `CrmClientDetail` action row (Написати · Записати ▸ · Оплата ▸ — two keys disclose an inline sub-row, #6433), and every grouped-action surface. `FlowDock` is the floating-pill sibling in the same language.

## Discrepancies / backlog

- **LIVE — separators are owned by children, not the plate.** Each child adds its own `::before` slit — fragile and easy to forget (a child without one breaks the rhythm); the ratified language treats separators as the **plate's structure**, so the plate should own/derive them between its cells. Candidate refactor under #1885.
  - ⚠ **The plate's own CSS used to make this look already-fixed — it no longer does (#2459).** `FlowPlate.razor.css` carried `.fp > * + *::before`, which *reads* as plate-owned separators but **can never match**: Blazor scoped CSS stamps the rule with **FlowPlate's** scope attribute while `ChildContent` markup carries the **consumer's**. The rule was inert, and anyone opening that file would have closed this bullet believing the work was done. #2459 deleted the dead rules and left a comment in their place explaining why they cannot work. The real slit is still the child-owned one (`wwwroot/css/app.css:183`, `.auth-dock .adk + .adk::before`) — so the gap above stands, it just no longer lies about itself. (Found by the canon-rot sweep, #2460.)
- **`AuthDock` folds into `FlowPlate`** (its comment: "a FlowPlate of `.adk` keys") — a component-consolidation decoration (`AuthDock` → `FlowPlate`).
