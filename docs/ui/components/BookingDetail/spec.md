# BookingDetail — spec

| field | value |
|---|---|
| **Type** | `BookingDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/BookingDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Status** | spec-done (#2621) · content (#6314) |

## What it is

A member of the **detail-sheet family**: the drill-in of one feed-item kind (§6b — one detail per kind). It renders in `FlowMasterDetail`'s detail pane, carries its actions on the **dock**, and **never opens a sheet of its own**.

**«Скасувати» obeys the cancellation window** *(#4344)* — the one behaviour worth naming here, because it was absent and its absence looked deliberate: the key was gated on `!IsCancelled` alone, so it was offered on a booking whose class had already happened, using a sheet that renders that very class's start in its own hero. It now also asks `IBookingAdminClient.CancellationWindow` — the value this sheet's own client passes to `CancelBookingCommand` — and withholds the key once `Booking.Cancel` would refuse. **An unknown `ClassStartUtc` (null) keeps the key**, deliberately unlike `EventDetail`: an unknown is not a closed window, the aggregate still decides, and this sheet already renders its refusal legibly — a refusal that costs an operator nothing here, and costs a student a typed reason there. That asymmetry is the reason the two sheets differ, and it is asserted in `BookingDetailTests`, not left to a comment.

**Whose studio** *(#6294)* — the booking's own, not the viewer's. On the Teacher facet «Бронювання» lists the classes a teacher owns or leads across studios, so a row carries its `TenantId`, and both the window and the cancel are asked of that studio. **A venue-less booking is cancelled by the owner of its slot** (#6311; it had no key at all under #6294 Q2, which left a teacher running a class in a park unable to cancel a participant's booking). It has no studio, so neither the studio's cancel path nor the studio's window applies. Instead: the authority is the slot's owner (`SlotOwner.Practitioner`) — offered on the sheet only to that viewer, and refused again by the aggregate (`Booking.CancelAsSlotOwner` → `booking.cancel_not_slot_owner`) — and the window is that **teacher's own setting**, «Бронювання» in `/practitioner/settings` ([`BookingSettingsBody`](../BookingSettingsBody/spec.md), owner rulings on #6311: a setting of the teacher, default 4h). The key is still withheld inside that window, exactly as for a studio booking. The sheet asks `IBookingAdminClient.GetVenuelessCancelEligibilityAsync` once per booking, which answers "not the owner" for every case that should withhold the key (another owner, a studio's slot, a vanished slot).

**The participant is not notified** by either kind of cancellation today — nothing subscribes to `BookingCancelled` on their behalf (the four subscribers are the waitlist, the refund obligation, the studio host's notice and the studio's open-place announcement, and a venue-less cancellation is skipped by all four: no studio, no waitlist, no order). #6311's acceptance criterion asked for the same notice a studio cancellation sends; none exists, so the owner ruled it out of this issue (2026-09-29) and it is a separate piece of work for both kinds at once.

## Content *(#6314)*

The sheet answers the three questions an operator opens a booking for — **what** it is for, **who** made it, and **what happened to it** — in the family's fact-row grammar (icon · text · right-aligned value, the rows `WaitlistDetail`/`EventDetail` use). Before #6314 it rendered only the hero, because the read model (`TenantBookingView`) carried nothing else: the booking's own timeline (`ConfirmedAtUtc`, `CancelledAtUtc`, `CancellationReasonCode`) was stored on the aggregate and never projected, and the slot's hall and price were never joined.

| Block | Row | Source | Absent when |
|---|---|---|---|
| Hero | context line (client · status) · class title · date and time | unchanged | — |
| **Заняття** | date · `HH:mm–HH:mm` · duration | slot start/end | the slot is gone (start unknown) |
| | зал | slot's hall, named per studio | venue-less, or no hall |
| | викладач | slot's instructor | no named instructor |
| | ціна | slot `PriceKopecks` — `0` reads «Безкоштовно», same shape as `SlotDetail` | no price set |
| | **opens the class** — the row is a button → `EventDetail` for that slot | `SlotId` | the slot is gone |
| **Клієнт** | name, **opens the client** — a button → `ClientDetail` | CRM client of the booking's studio | venue-less booking (subject is a platform actor, not a CRM client): the name renders, not as a link |
| | телефон · email — `tel:` / `mailto:` links | CRM client | not recorded |
| **Бронювання** | requested at | `RequestedAtUtc` | — |
| | confirmed at | `ConfirmedAtUtc` | not confirmed |
| | **cancelled at** | `CancelledAtUtc` | not cancelled |
| | **reason** | `CancellationReasonCode` — a known system code (`client_request`, `reschedule`, `host_transfer`, `host_added_in_error`, `payment_expired`, `payment_failed`, `payment_never_started`) is localized; anything else is the text a person typed and renders verbatim | not cancelled |

**The client link and the contact are the studio's CRM record, shown only on the Host facet of the booking's own studio.** On the Teacher facet (#6294) a row may be another studio's client; leading a class there does not give a teacher that studio's client contact, so the Teacher facet shows the name only. Whether it should is an open question for the owner, not a default to guess.

**Opening the class or the client replaces this sheet; it does not stack on it.** The family law forbids a nested sheet, so the feed swaps its selection — the same pane now shows `EventDetail` or `ClientDetail`, and «Назад» returns to the list, exactly as if that row had been tapped in its own cell. A back-stack across sheets is not introduced here.

**Its behaviour is specified by the family, not restated here.** See [the family spec](../DetailSheet/spec.md) for the law (no nested sheets · actions on the dock · a destructive key is Danger, confirmed, and does not wear the dismissal's glyph · the keys are the aggregate's rules, not the retired screen's habits) and for this sheet's own row in the members table — what it opens from, which dock keys it shows, and which domain guard each key respects.

Restating it here is exactly what this spec refuses to do: eleven copies of one law drift apart at the first change to it.
