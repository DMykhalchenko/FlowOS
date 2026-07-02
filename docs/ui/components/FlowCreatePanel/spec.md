# FlowCreatePanel — spec

| field | value |
|---|---|
| **Type** | `FlowCreatePanel` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowCreatePanel.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a — editing surface |
| **Vocabulary** | *(form shell)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Create/edit form shell — two zones: **Toolbar** (back link + title) · **Body** (centred ≤640px form). Same `100dvh` workspace contract as `FlowAppView`.

## API

| Parameter | Type | Purpose |
|---|---|---|
| `Title` | `string` | Panel title. |
| `ParentLabel` / `ParentHref` | `string` | Back link. |
| `ChildContent` | `RenderFragment` | The form body. |

## Behaviour

- Centred form column (≤640px), quiet toolbar with a back link (a forward-nav destination, not a modal). Composes `FlowForm`/`FlowField`; actions grouped on a `FlowPlate` / contextual dock (never full-width, §4).

## Discrepancies / backlog

- **Superseded for structured forms by the §4a editing surface** (category drum + contextual dock + Guide — see the [Profile](../Profile/spec.md) owner edit-form). Keep `FlowCreatePanel` only for simple back+title+form cases; migrate multi-block forms to the drum-editing-surface. Clarify the boundary. (#1885)