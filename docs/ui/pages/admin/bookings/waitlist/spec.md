# Waitlist (`/admin/bookings/waitlist`) — page spec

Board: `canvas/TakeSeat.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Route** | `/admin/bookings/waitlist` — **a redirect, not a screen** |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Bookings/WaitlistPage.razor` (a redirect: `OnInitialized` → `/me/feed?group=bookings&view=queue`) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the surface is a **feed cell sub-view**, not a page |
| **Canon** | [`../../../me/feed/spec.md`](../../../me/feed/spec.md) → «Черга» · «Бронювання» · page-canon §6 · component-canon §6a-subview |
| **Status** | **retired as a screen (#2517, epic #2473)** — the sixth surface folded; retired **again** as a standalone ring cell (#6268, epic #6263 Principle B) — «Черга» is now the queue sub-view of «Бронювання», not a sibling cell. `?group=waitlist` still resolves through `FeedGroupPolicy`'s permanent alias, but this page's own redirect points at the fold's actual destination directly. |

## The one that wasn't a list

`/admin/bookings/waitlist` **was not a list.** It was a **lookup form**: pick a client *and* pick a slot, and only then does one entry appear, with «Leave waitlist» on it. So the first question was not *how* to fold it but **whether it could be projected at all** — page-canon §6 explicitly allows *"anything a feed would misrepresent stays as it is, with the reason stated"*.

It could. **The domain already held the list**: `WaitlistEntry` carries a client, a slot, a **position**, a joined-at and a status. What was missing was only a **read**. Nothing answered the operator's real question — *who is waiting, and for what?* — because **you had to already know the answer to ask it**. That is the «Load» smell at its most extreme: a screen that shows nothing until you tell it what to show.

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| look up **one** entry (client + slot) | the **«Черга» sub-view of «Бронювання»'s drum** (#6268) — every entry, all clients, all slots. **Queued above «зараз», ordered by POSITION** (a queue *is* an order and must read as one); **promoted and removed below**, as history. |
| **«Leave waitlist»** | the row's next-move, on `WaitlistDetail`'s **dock** (family law, #2416: tap the row, act from the dock, never a per-row button) — and offered **only for a queued entry**: removing a promoted or removed one means nothing, and a key that does nothing is the same lie as a chevron that opens nothing (#2506). |
| the **join form** | a **group-level trigger + sheet** on the cell, carrying the same client + slot pickers. **Deliberately not a redirect to `/admin/bookings/new`**: that form creates a **booking**, and you join a waitlist *precisely because a booking is impossible* (the class is full). |

## Dropped, on purpose and on the record

- **Nothing.** Both capabilities (leave, join) survive, and the lookup itself is replaced by something strictly better: the list it could never show. Recorded rather than assumed.

## The row names people and classes

The Booking module owns a `ClientId` and a `SlotId` and **neither a name nor a class title** — CRM owns one, Scheduling the other. Both are composed in the **Web layer** (#1904), one read per module for the whole window. *A row that reads `client:… waits for slot:…` names nothing and is useless to an operator.* An unresolvable slot says **«Заняття більше не існує»** rather than rendering a blank title.

## Discrepancies / backlog

- The cell's window spans **±90 days**: people queue for classes that have **not happened yet**, so a backward-only window (the shape «Оплати»/«Повідомлення» use) would hide the very rows an operator can still act on.
- **Folded into «Бронювання» as a sub-view (#6268).** «Черга» was its own top-level ring/grid cell until this fold; it is now the queue sub-view of «Бронювання» (component-canon §6a-subview) — a queued client is a status of demand for a class the parent cell already shows, not a job of its own. See [`pages/me/feed/spec.md`](../../../me/feed/spec.md) → «Черга» folds into «Бронювання» for the sub-view's own shape.
- Anything else about the waitlist surface belongs in [`pages/me/feed/spec.md`](../../../me/feed/spec.md).
