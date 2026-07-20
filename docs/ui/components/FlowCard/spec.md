# FlowCard — spec (folded)

| field | value |
|---|---|
| **Type** | `FlowCard` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowCard.razor` |
| **Status** | **folded** → see [`FlowFeedItem`](../FlowFeedItem/spec.md) |

The event-specific feed-item; generalise to the §6 projection frame.

This component is **not a separate blueprint** — its behaviour is documented under **[FlowFeedItem](../FlowFeedItem/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

The row laws the `/admin/*` folds added live there, not here — read them before changing this file:

- **Read-only rows show no chevron** (#2506) — a row with no `OnOpen` opens nothing, so it must not advertise that it does.
- **An old row still says *when*** (#2506) — outside the ±week of relative words the day falls back to an absolute date, never to nothing.
- **Some rows have no time at all** (#2512) — `IFeedItem.HasTime` is false for items with no timestamp (a product), and the row then renders no clock rather than a fabricated one.
- **A row whose class has ENDED reads as past** (#3081, component-canon §6c) — `EndUtc`, not the `StartUtc` the booking gates use; grayscale avatar + a label replacing the occupancy, never opacity (the drum already spends opacity on scroll distance). A row with no time has no past to be in.
