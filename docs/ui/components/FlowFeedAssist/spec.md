# FlowFeedAssist — spec

| field | value |
|---|---|
| **Type** | `FlowFeedAssist` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowFeedAssist.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a · TRC-FEED-PROJECTION-001 · TRC-IA-NAV-001 |
| **Vocabulary** | *(feed assist)* |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done |

The role-contextual **action barrel** that replaces a blank empty state and continues at the tail of a non-empty feed — so an empty feed and a full feed look identical (§6a). **Assist cards look like ordinary feed-items** (same `FlowFeedItem` shape/perspective) — each card carries a **short goal + the reason for assisting** in the feed-item text (context = the reason, essence = the goal/action, next-move = forward). **No separate headline block above** — the former "«В вашій стрічці тихо»" message is now the *card's own text*, not a heading. Cards recede **upward** in the same drum, the focused/active card **lowest (front, thumb zone)**. Navigation is always toward a **named destination** (never «← Back», TRC-IA-NAV-001).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Headline` | `string` | — | Message block headline. |
| `SubHeadline` | `string?` | `null` | Secondary line. |
| `Disciplines` | `string?` | `null` | For discipline-tinted context. |
| `InlineLinkText` / `InlineLinkHref` | `string?` | — | Inline forward link. |
| `Cards` | `IReadOnlyList<FeedAssistCardView>` | `[]` | The suggested-action planes. |
| `IsEndOfFeed` | `bool` | `false` | Tail mode (one focused card) vs empty (full barrel). |

## Behaviour (§6a)

- **Empty → full barrel** of assist cards; **EndOfFeed → one focused card** at the tail.
- **Active action lowest** (front, thumb zone); others recede upward — nothing below the active (canon §0 law 3: empty-states fill the screen, active action lowest).
- Perspective on the cards follows the ratified feed law (scale + fade, no distortion).
- Every card is a **forward destination**.

## Composition

- **Composed by:** `FlowFeed` (empty state + non-empty tail).
- **Composes:** tonal action planes (`FlowPlate`-adjacent), `FlowButton`/link.

## Discrepancies / backlog

- Ensure the assist barrel shares the exact ratified perspective params with `FlowFeedItem` (one drum law). (#1886)
