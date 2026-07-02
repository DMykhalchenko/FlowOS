# Gallery — spec

| field | value |
|---|---|
| **Type** | `Gallery` *(public name — no `Flow` prefix, §10)* |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Gallery.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §5a / §6a — the gallery is the same drum, horizontal |
| **Vocabulary** | DrumFeed *(horizontal)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

The canonical **horizontal photo barrel** — a scrollable drum of photos, the centred one forward, neighbours receding (§6a: "the gallery is the same drum, horizontal"). One implementation for profile / venues / public.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Items` | `IReadOnlyList<string>` | `[]` | **EditorRequired.** Photo srcs. |
| `Label` | `string?` | `null` | `aria-label` for the list. |
| `Alt` | `string?` | `null` | Alt text for images. |

## Behaviour (§6a)

- Horizontal drum: **centre tile in focus** (largest, full), neighbours recede sideways (scale + fade) — the **same perspective law as the feed, turned 90°** (perspective on the objects, no distortion). `role="list"` / `listitem`; lazy images.
- No section eyebrow («Галерея» label) — self-evident (§4).

## Composition

- **Composed by:** `Profile` (practitioner/host — a student carries no gallery), venue pages, public profile.

## Discrepancies / backlog

- Current impl is a plain horizontal scroll — align to the ratified horizontal drum focus (centre-forward + recede/fade), sharing the feed perspective params. (#1886)
