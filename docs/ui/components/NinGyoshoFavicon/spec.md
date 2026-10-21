# NinGyoshoFavicon — spec

| field | value |
|---|---|
| **Type** | `NinGyoshoFavicon` |
| **Source** | `src/Web/FlowOS.Web/Components/Brand/NinGyoshoFavicon.razor` |
| **Canon** | [`../FlowWordmark/brand/favicon/`](../FlowWordmark/brand/favicon/) · TRC-LOGO-GYOSHO-001 |
| **Vocabulary** | *(brand mark)* |
| **Board** | `canvas/AppIcons.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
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

- **There is no "canonical gyōsho asset" to sync against — this component *is* the master.** The former bullet ("keep the path in sync with the canonical asset; single source", #1884) asked for a diff against a source that does not exist: [`../FlowWordmark/brand/favicon/`](../FlowWordmark/brand/favicon/) holds **PNG exports only** — no vector — so the inline `<path d="…">` in `NinGyoshoFavicon.razor:5` is de facto the single source, and the PNGs are downstream of it. Nothing is out of sync; there is simply nothing to sync *to*. This needs a **brand-asset source-of-truth decision** (either bless the inline path as the master and regenerate the PNGs from it, or introduce a checked-in master `.svg` and derive both) — it is not a code fix, and no one should burn time diffing against the export folder. (canon-rot sweep #2460)
