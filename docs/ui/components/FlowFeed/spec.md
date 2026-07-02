# FlowFeed — spec

| field | value |
|---|---|
| **Type** | `FlowFeed` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowFeed.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a — Стрічка (drum) · TRC-FEED-PROJECTION-001 |
| **Vocabulary** | DrumFeed |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | `brand-assets/pages/flow-feeds.png` |
| **Status** | spec-done |

The vertical **drum** that hosts a feed group: it loads a window of items and renders each as a [`FlowFeedItem`](../FlowFeedItem/spec.md) composition with the **ratified feed perspective** (perspective on every object — line/text/avatar scale by distance from «зараз» + contrast fade, no distortion). Places the [`FlowRing`](../FlowRing/spec.md) group-tabs above, the [`FlowFeedToolbar`](../FlowFeedToolbar/spec.md) between ring and drum (when the feed has items), and the [`FlowFeedTerminus`](../FlowFeedTerminus/spec.md) cap at the end. Empty feed → [`FlowFeedAssist`](../FlowFeedAssist/spec.md) barrel instead of a blank state.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `LoadItems` | `Func<DateTimeOffset,DateTimeOffset,Task<IReadOnlyList<TItem>>>` | — | **EditorRequired.** Loads the window (week ±). |
| `OnOpenDetail` | `EventCallback<TItem>` | — | Open an item's detail (expanded FlowFeedItem). |
| `EmptyMessage` | `string` | "" | Fallback empty text (else `FlowFeedAssist`). |
| `EmptyAction` | `RenderFragment?` | — | Empty-state action. |

`@typeparam TItem : IEventFeedItem`.

## Behaviour (§6a)

- **Perspective drum:** the «зараз» item (nearest now) is the focus — largest, full contrast, lit take line, avatar aura; future recedes above, past below, **all objects scaling + line shortening + fade** (ratified — see FlowFeedItem). Time flows top→bottom.
- **Window nav:** week ± (`LoadItems(start,end)`); default active group «Актуальне».
- **States:** `loading` (skeleton cards, §4), `error` (retry), `empty` (→ `FlowFeedAssist` suggested-action barrel, never blank), `ready`.
- **Sparse feed:** assist cards continue the same drum to fill height (empty and full look identical).
- **Ends** with `FlowFeedTerminus` («в календар»), never infinite scroll.
- Toolbar sits under the ring only when the feed has items; the drum tucks up behind the toolbar (top rows emerge from under it).

## Composition

- **Composes:** `FlowFeedItem` (rows), `FlowRing` (group tabs), `FlowFeedToolbar`, `FlowFeedAssist`, `FlowFeedTerminus`, `FlowSkeleton` (loading).
- **Composed by:** the Стрічка shell (`/me/feed`), any feed-group surface.

## Discrepancies / backlog

- Current `FlowFeed` renders `FlowCard` in day-groups without the ratified perspective drum (no «зараз» focus / scaling / lit line). Rebuild to the ratified perspective + FlowFeedItem composition. (#1886)
- Focus/«зараз» resolution (which item is nearest-now) + the flat-readable-band window live here, not in the item. (#1886)
