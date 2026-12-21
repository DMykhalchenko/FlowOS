# FlowClientPicker — spec (folded)

Board: `canvas/SelectPhone.html`, `canvas/SelectDesk.html`, `canvas/PickerRules.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Type** | `FlowClientPicker` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowClientPicker.razor` |
| **Status** | **folded** → see [`FlowEntityPicker`](../FlowEntityPicker/spec.md) |

Search+select → FlowEntityPicker<Client>.

This component is **not a separate blueprint** — its behaviour is documented under **[FlowEntityPicker](../FlowEntityPicker/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

**#6245 — inline create-new-person, gated by `AllowCreate` (default `false`).** The one behaviour that lives here rather than in `FlowEntityPicker` itself: this component is the current sole caller of `FlowEntityPicker`'s `EmptyActions` slot, supplying a create-new-person form over `ICrmAdminClient.CreateClientAsync` (name-only per #6123, email/phone optional) on the no-match state — but only when the caller passes `AllowCreate="true"`. This wrapper has 8 callers (`EventDetail`, `CreateSlotPage`, `CheckoutPage`, `PlaceOrderPage`, `JoinWaitlistSheet`, `RecordPaymentSheet`, `SendNotificationSheet`, `CreateBookingPage`), and only **`EventDetail`'s add-participant step** opts in — it is the one flow this affordance was specced, canon-checked and live-verified for (create→book→cancel, capacity 12→11→12). Every other caller renders no `EmptyActions` at all and keeps its pre-#6245 no-match state byte-identical, exactly as before this feature existed. A caller does not opt in without its own equivalent verification, since `CreateSlotPage`'s own form would otherwise nest this component's `<EditForm>` inside its own (caught in review, #6283, not reproduced at runtime). See `FlowEntityPicker`'s spec for the slot itself.

**#6453 — `PriorityClients` (optional, default `null`/empty), the checkout page's attendee-first ordering.** The other behaviour that lives here rather than in `FlowEntityPicker`: when the caller supplies a non-empty list and the operator has not yet typed a search query, the picker's **default (untyped) listing** puts those clients first, then fills the remaining slots with the ordinary tenant-wide list — the first 10 by last name, then first name, the id last (#11449; the spec said «recent», the list has always been by name, and `AttendanceAdminClient`'s walk-in search pages over that same order), de-duplicated — so opening the picker with nothing typed shows the supplied clients before anyone else. The moment the operator types and searches a name, the search is the ordinary tenant-wide `ICrmAdminClient.SearchClientsAsync` call, unaffected — a client not in the supplied list is still found. `docs/ui/pages/admin/payments/checkout/spec.md` is the only caller today: it passes the picked class occurrence's confirmed-booking roster (`IClassCheckoutClient.GetAttendeesAsync`), matching the owner's wording "сперва тех, кто на событии". Every other caller passes nothing, which keeps this byte-identical to a plain search for them.
