# Schedule (`/admin/schedule`) — page spec

> **D16 (DEC-225, DEC-226, DEC-229, owner 2026-10-12):** «Розклад» of a space has the switch «Заняття · Зали»; a class is created in the wizard with «Складники практики», the place «У просторі · Інше місце» and the first row of step 4 «Розрахунок із простором». Class parts and an address with no hall are domain Tasks. **Not yet in code.**
> **D17 (DEC-231, DEC-232, owner 2026-10-12):** the step «Де» of an online or hybrid class carries the «Ліміт» indicator (1 online class a week without Pro) and «Активувати Pro» in the dock; any link, the platform is recognised.
> **D18 (DEC-235, DEC-236, owner 2026-10-12):** «Зали» opens «День залу» (hours, own schedule, rented, a request); a class moved online stays in the schedule with «онлайн · не в залі».

| field | value |
|---|---|
| **Route** | `/admin/schedule` — **a redirect, not a screen**. The create/edit forms (`/admin/schedule/new`, `/admin/schedule/{SlotId:guid}/edit`) are unchanged (page-canon §6). |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Schedule/ScheduleListPage.razor` (a redirect: `OnInitialized` → `/me/feed?group=studio&view=all` since #6269 — the «Усі» sub-view of the Host «Розклад» cell; the older `?group=slots` form still resolves through `FeedGroupPolicy`'s permanent per-facet alias) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the surface is a **feed cell**, not a page |
| **Canon** | [`../../me/feed/spec.md`](../../me/feed/spec.md) → «Заняття» · page-canon §6 |
| **Status** | **retired as a screen (#2532, epic #2473)** — the tenth surface folded. |

## This fold built the cell that was missing

The studio already had feed cells for its classes — «Студія» and «Розклад» — but they show only slots that are **BookingOpen *and* have an instructor** (`GetHostFeedQuery` → `GetBookingOpenByDateRangeAsync`, then `.Where(s => s.InstructorId.HasValue)`).

So a **DRAFT class is invisible in the app entirely**: it exists, it has a time, and it is on **nobody's screen**. The only place it could be seen was this admin list. **Folding the list away without a home for drafts would have left the studio blind to the classes it has not opened yet** — the fold would have *lost* something real while looking tidy.

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| list slots (paged) | the **drum** — every class, any status, on the ordinary time axis. Status **marks** the row; it does not move it. |
| **Check availability** (lazy per-slot fetch) | the sheet reads **capacity**. That is what the check really was. |
| **Open for booking** | a dock key on `SlotDetail`, **Draft only** (the domain refuses re-opening). |
| **Cancel** (+ reason code) | a **danger** dock key, **reason first** — a cancellation without a reason is not auditable — and never on an already-cancelled class. |
| **New slot** | a group-level trigger on the cell. |

## Why `SlotDetail` and not `EventDetail`

`EventDetail` is the class **as a student sees it**, and it cannot even resolve a Draft — `GetEventDetail` returns nothing for one (verified live: the sheet renders «Подію не знайдено»). Making it resolve drafts would change what a *class detail* means for **every** viewer, which is a decision of its own and not a fold PR's to take.

## Discrepancies / backlog

- Two sheets now describe a class: `EventDetail` (the student's view, with booking) and `SlotDetail` (the studio's, with lifecycle). If they should converge, that is the decision above — and it needs its own issue.
- Anything else belongs in [`pages/me/feed/spec.md`](../../me/feed/spec.md).
