# FlowAppView — spec

| field | value |
|---|---|
| **Type** | `FlowAppView` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowAppView.razor` |
| **Canon** | [`../../page-canon.md`](../../page-canon.md) §2 · TRC-SHELL-001 |
| **Vocabulary** | *(layout primitive)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | ratified language (master=FlowFeed, VS-Code tone) |

App-shell **master-detail with a toolbar** — three zones: **Toolbar** (full-width header row) · **Master** (list, own scroll) · **Inspector** (detail panel — right column on ≥760px / **bottom-sheet on mobile**). `100dvh` workspace contract.

## API

| Parameter | Type | Purpose |
|---|---|---|
| `Toolbar` | `RenderFragment` | Full-width header row. |
| `Master` | `RenderFragment` | List column (own scroll). |
| `Inspector` | `RenderFragment?` | Detail panel. |
| `InspectorOpen` / `InspectorOpenChanged` | `bool` | Detail open state (two-way). |
| `MasterLabel` / `InspectorLabel` | `string?` | ARIA labels. |

URL query-param state + data loading belong to the host page.

## Behaviour (§2)

- Wide (≥760px): toolbar on top, master + inspector side-by-side (tonal separator). Mobile: inspector = **bottom-sheet**; master full-width.
- CSS breakpoint only.

## Composition

- **Composed by:** admin workspaces (CRM, schedule, payments) needing a toolbar + list + detail.

## Discrepancies / backlog

- **Consolidates with `FlowMasterDetail`:** `FlowAppView` = `FlowMasterDetail` (master + detail/inspector) **+ a `Toolbar` slot**. Merge to one primitive with an optional toolbar. (#1885)
