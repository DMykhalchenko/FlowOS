# FlowClassCheckoutPicker — spec (folded)

> **RETIRED (#10670).** `FlowClassCheckoutPicker` was deleted with the page `/admin/payments/checkout`, its last caller (the payment link is now the sheet «Посилання на оплату»). The text below is kept as history only.

Board: `canvas/SelectPhone.html`, `canvas/SelectDesk.html`, `canvas/PickerRules.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Type** | `FlowClassCheckoutPicker` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowClassCheckoutPicker.razor` |
| **Status** | **folded** → see [`FlowEntityPicker`](../FlowEntityPicker/spec.md) |

Load+select → `FlowEntityPicker<CheckoutableOccurrenceDto>`.

This component is **not a separate blueprint** — its behaviour is documented under **[FlowEntityPicker](../FlowEntityPicker/spec.md)**. A separate component from [`FlowSlotPicker`](../FlowSlotPicker/spec.md) rather than a parameter on it (#6443): `FlowSlotPicker`'s "upcoming, bookable-capacity" contract backs `/admin/bookings/new`'s own invariant (a booking cannot be made for a slot that has started, or one already full); this one backs `/admin/payments/checkout`'s class picker, which deliberately lists occurrences **that already happened** too (owner ruling: pay for a class after the fact) and carries price/hall for that page's amount pre-fill and payer-facing description — two different questions over the same `ScheduleSlot` read, not one picker with a flag.
