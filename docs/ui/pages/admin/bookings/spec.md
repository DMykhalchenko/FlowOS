# Bookings (`/admin/bookings`) — page spec

Board: `canvas/Booked.html`, `canvas/Attend.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Route** | `/admin/bookings` — **a redirect, not a screen**. The create form (`/admin/bookings/new`) is unchanged (page-canon §6). |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Bookings/BookingListPage.razor` (a redirect: `OnInitialized` → `/me/feed?group=bookings`) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the surface is a **feed cell**, not a page |
| **Canon** | [`../../me/feed/spec.md`](../../me/feed/spec.md) → «Бронювання» · page-canon §6 |
| **Status** | **retired as a screen (#2536, epic #2473)** — the eleventh surface folded. |

## The form asked the operator to type the invariant

`Booking.Cancel` enforces:

```csharp
var cancellationDeadline = classStartUtc - cancellationWindow;
if (nowUtc > cancellationDeadline) throw new InvalidOperationException("booking.cancellation_window_expired");
```

and the retired page collected **`classStartUtc`** and **`cancellationWindowHours`** as **fields the operator filled in**, next to the reason code.

**Both sides of the check were handed to the person the check constrains.** Type a class-start far enough ahead, or a window of zero, and the deadline **always passes**. That is not a gate — it is the *shape* of one.

Neither value is the operator's to give:

- **The class start is a fact of the SLOT.** The system knows it. Asking a human to retype it invites both error and bypass.
- **The cancellation window is a STUDIO POLICY** — and it does not exist as one: the Telegram path hardcodes 24h (`TelegramBookingAdapter.DefaultCancellationWindow`). The admin page inventing a per-cancellation value was a **second, silent convention**.

The cell resolves the class start from Scheduling and applies **the same 24h** the Telegram path uses, and asks for the **reason only** — the one thing genuinely the operator's to give. **Verified live: a booking whose class starts in two hours is now refused by the domain; one five days out cancels.**

**Open question (recorded, not invented):** the window belongs in **studio settings**, not as a constant in two places. That is a domain/product decision, and a fold PR is not where it gets taken — so this converges on the existing convention rather than adding a third.

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| show one client's bookings | the **drum** — every booking of the studio, on the **class** time. |
| the **client picker** | gone. |
| the **3-field Cancel** | a **danger** dock key on `BookingDetail` that asks for the **reason only**. |
| **New booking** | a group-level trigger on the cell. |

## Discrepancies / backlog

- Anything else belongs in [`pages/me/feed/spec.md`](../../me/feed/spec.md).
