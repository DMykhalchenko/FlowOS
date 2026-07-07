# NinGyoshoFavicon — spec

| field | value |
|---|---|
| **Type** | `NinGyoshoFavicon` |
| **Source** | `src/Web/FlowOS.Web/Components/Brand/NinGyoshoFavicon.razor` |
| **Canon** | [`../FlowWordmark/brand/favicon/`](../FlowWordmark/brand/favicon/) · TRC-LOGO-GYOSHO-001 |
| **Vocabulary** | *(brand mark)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

Compact gyōsho (人 ningyō-shō) seal mark for **favicon / tiny brand** contexts (16–32px). Inline SVG (`viewBox 0 0 64 64`), `fill="currentColor"`, slight `-4°` rotation. Font geometry: Yuji Syuku, OFL 1.1.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Size` | `int` | `16` | Px. |
| `AriaLabel` | `string` | `FlowOS` | Accessible name + `<title>`. |
| `Class` | `string?` | `null` | Extra CSS. |

## Behaviour

Single-colour ink seal (`currentColor`), flips with theme. Distinct from `FlowWordmark` (the "flowOS" lettermark) — this is the compact seal for favicon-scale spots. `role="img"`.

## Composition

- **Composed by:** favicon, tiny brand badges, splash accents.

## Discrepancies / backlog

- Keep the path in sync with the canonical gyōsho asset; single source. (#1884)
