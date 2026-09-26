# BookingDetail — spec

| field | value |
|---|---|
| **Type** | `BookingDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/BookingDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Status** | spec-done (#2621) |

## What it is

A member of the **detail-sheet family**: the drill-in of one feed-item kind (§6b — one detail per kind). It renders in `FlowMasterDetail`'s detail pane, carries its actions on the **dock**, and **never opens a sheet of its own**.

**«Скасувати» obeys the cancellation window** *(#4344)* — the one behaviour worth naming here, because it was absent and its absence looked deliberate: the key was gated on `!IsCancelled` alone, so it was offered on a booking whose class had already happened, using a sheet that renders that very class's start in its own hero. It now also asks `IBookingAdminClient.CancellationWindow` — the value this sheet's own client passes to `CancelBookingCommand` — and withholds the key once `Booking.Cancel` would refuse. **An unknown `ClassStartUtc` (null) keeps the key**, deliberately unlike `EventDetail`: an unknown is not a closed window, the aggregate still decides, and this sheet already renders its refusal legibly — a refusal that costs an operator nothing here, and costs a student a typed reason there. That asymmetry is the reason the two sheets differ, and it is asserted in `BookingDetailTests`, not left to a comment.

**Whose studio** *(#6294)* — the booking's own, not the viewer's. On the Teacher facet «Бронювання» lists the classes a teacher owns or leads across studios, so a row carries its `TenantId`, and both the window and the cancel are asked of that studio. **A venue-less booking has no «Скасувати»** (owner ruling on #6294 Q2): it has no studio, no cancel path accepts it, and there is no studio window to check its deadline against. The key is absent rather than offered against the viewer's tenant; teacher-side cancellation of such a booking is a follow-up with its own window decision.

**Its behaviour is specified by the family, not restated here.** See [the family spec](../DetailSheet/spec.md) for the law (no nested sheets · actions on the dock · a destructive key is Danger, confirmed, and does not wear the dismissal's glyph · the keys are the aggregate's rules, not the retired screen's habits) and for this sheet's own row in the members table — what it opens from, which dock keys it shows, and which domain guard each key respects.

Restating it here is exactly what this spec refuses to do: eleven copies of one law drift apart at the first change to it.
