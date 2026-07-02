# <FlowComponent> — spec

| field | value |
|---|---|
| **Type** | `FlowComponent` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowComponent.razor` |
| **Canon** | [`../component-canon.md`](../component-canon.md) §N — <section name> |
| **Vocabulary** | Header / Plate / DrumFeed / FeedGroup / Feed / FeedItem / Calendar / Profile / Settings / Editor-Form / *(primitive)* |
| **Mockup** | [`./mockup.html`](./mockup.html) — **required** beside this spec |
| **Status** | scaffolded / spec-done / washi-done |

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| … | … | … | … |

EventCallbacks: `…`. Slots (`RenderFragment`): `…`.

## Variants

Style × size × state matrix, and the CSS class each maps to (`flow-…`).

## States

`default` · `hover` · `press` · `disabled` · *(component-specific)* — obey the press/interaction law ([`../component-canon.md`](../component-canon.md) §1).

## Accessibility

Semantics (native element vs role), keyboard, focus ring, label requirements. Flag any gap.

## Composition

- **Composes:** which other Flow components it renders.
- **Composed by:** where it is used (pages/shells/other components).

## Discrepancies / backlog

- #NNN — …
