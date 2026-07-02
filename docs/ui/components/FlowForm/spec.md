# FlowForm — spec

| field | value |
|---|---|
| **Type** | `FlowForm` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowForm.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §2 · §4a (editing surface) |
| **Vocabulary** | *(form layout)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Form **layout** wrapper (TRC-UI-FORMS-FIX-001 §1): caps form width so fields don't span the full content area — reads as a designed form, not full-bleed inputs. Wraps `FlowField` rows + actions.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `ChildContent` | `RenderFragment?` | — | Field rows + action group. |
| `Class` | `string?` | `null` | Extra CSS on `.flow-form`. |

## Behaviour

- Width-capped column (`~640px` max), centred rhythm. Not full-bleed.
- **Actions** never a stack of full-width buttons (§4) — group on a `FlowPlate` or defer to the contextual dock (§4a). On the editing surface, the form distributes into **drum blocks** rather than one tall scroll.

## Composition

- **Composes:** `FlowField` / `FlowLineField` rows, `FlowPlate` action group.
- **Composed by:** auth pages, admin create/edit forms, the §4a editing surface.

## Discrepancies / backlog

- Under the §4a editing surface, a long form should become **drum blocks** (`FlowDrum`/ring cells), not a scroll inside `FlowForm`. Clarify when `FlowForm` (simple width-cap) vs the drum-editing-surface applies. (#1885/#1886)
