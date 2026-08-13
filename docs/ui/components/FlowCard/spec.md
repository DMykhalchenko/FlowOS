# FlowCard — spec (folded)

| field | value |
|---|---|
| **Type** | `FlowCard` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowCard.razor` |
| **Status** | **folded** → see [`FlowFeedItem`](../FlowFeedItem/spec.md) |

The event-specific feed-item; generalise to the §6 projection frame.

This component is **not a separate blueprint** — its behaviour is documented under **[FlowFeedItem](../FlowFeedItem/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

The row laws the `/admin/*` folds added live there, not here — read them before changing this file:

- **Every NEUTRAL run in the row is `--sumi`** (#3577, component-canon §6a-ink) — the row always renders inside a depth ladder, and at the ladder's derived `.68` floor a lighter neutral cannot clear AA (`--sumi-2` → 3.04:1, `--sumi-3` → 2.57:1 in light) while `--sumi` is the top of the ink ladder with nothing darker to promote to. Hierarchy is size and weight, not tone. Semantic ink (`--take-ink`, `--ouchre`) keeps its colour and is exempt — see the FlowFeedItem spec and #3590.
- **When the row is squeezed, the HALL yields before the PRACTICE NAME** (#3589) — `.fc-loc` was `flex-shrink: 0`, so the practice name absorbed every pixel of shrinking («Ранкова Хатха» → «Ра…» beside a full-width «Головний зал»), which inverts the row's own order: essence is *who*, the practice is *what*, the room is the last detail. The hall yields first and its text ellipsises in its own `.fc-loc-name` span — a bare text node in a flex container is an anonymous flex item that `text-overflow` cannot reach. See the FlowFeedItem spec.
- **The detail line's GLYPH belongs to the projection, not to the slot** (#4023) — `.fc-loc` was written for the hall, so the pin was hardcoded: right for an event, a wrong statement on a row whose detail is not a place («Тарифи» read visits · validity · price under a location pin). `IEventFeedItem.MetaIcon` (default `location-pin`) lets each projection name its own; see the FlowFeedItem spec.
- **The accent's letter falls back to the ESSENCE when the context eyebrow is blank** (#4023) — the letter came from the eyebrow alone, which several projections legitimately leave empty, and `FlowAvatar`'s `FirstLetter` default is a literal `?`: the avatar claimed the row had no name while the essence line beside it printed one. Order is instructor → essence → `?`.
- **The letter must always name the ENTITY, never a STATUS** (#4046 / DEC-081) — a *present* eyebrow can fail the same law a *blank* one did: seven projections put a status word in `StudioName` (a withdrawn plan's «Знято з продажу», a payment/debt/slot/page status, a client's active/inactive relationship state), and `IEventFeedItem.StudioNameIsEntityName` (`false` on those seven) excludes the eyebrow as a letter candidate for them, falling through to the essence exactly as the blank case does. See the FlowFeedItem spec.
- **Read-only rows show no chevron** (#2506) — a row with no `OnOpen` opens nothing, so it must not advertise that it does.
- **An old row still says *when*** (#2506) — outside the ±week of relative words the day falls back to an absolute date, never to nothing.
- **Some rows have no time at all** (#2512) — `IFeedItem.HasTime` is false for items with no timestamp (a product), and the row then renders no clock rather than a fabricated one.
- **A row whose class has ENDED reads as past** (#3081, component-canon §6c) — `EndUtc`, not the `StartUtc` the booking gates use; grayscale avatar + a label replacing the occupancy, never opacity (the drum already spends opacity on scroll distance). A row with no time has no past to be in.
- **The capacity meter has TWO channels and never reads empty while someone is in** (#3342) — the dots and the `booked/total` ratio render **together**, not as alternatives; the filled count is `clamp(ceil(6 · booked / total), 1, 5)`, so the first booking lights the first dot (`round` drew 1-of-16 as six grey dots, identical to nobody-booked) and the sixth stays dark because six lit is what «Заповнено» means.
- **What the past label SAYS is scoped to the viewer** (#3110, component-canon §6c) — the occupancy slot carries one of four marks: **«✓ Відвідано» / «Пропущено»** for a class the viewer **booked** (their own participation, `ViewerPastMark`), the **attendance count** for a class they **run** (`RunAttendedCount`), and the plain **«Відбулося»** otherwise. FlowCard only *renders* whichever mark it is handed — the scoping (which viewer may see which) is enforced by the feed **projection**, not by the card, and the card never reads `BookingId` to decide because *booked is not attended*. A booked class that ended but was **never sealed** carries no verdict (`Unknown`), so it reads «Відбулося», never «Пропущено» — a class nobody marked cannot report a miss.
