# FlowShopOrderCheckoutPicker — spec (folded)

> **RETIRED (#10670).** `FlowShopOrderCheckoutPicker` was deleted with the page `/admin/payments/checkout`, its last caller (the payment link is now the sheet «Посилання на оплату»). The text below is kept as history only.

| field | value |
|---|---|
| **Type** | `FlowShopOrderCheckoutPicker` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowShopOrderCheckoutPicker.razor` |
| **Status** | **folded** → see [`FlowEntityPicker`](../FlowEntityPicker/spec.md) |

Load+select → `FlowEntityPicker<CheckoutableShopOrderDto>`, scoped to one client's own
placed-but-unsettled Shop orders.

This component is **not a separate blueprint** — its behaviour is documented under
**[FlowEntityPicker](../FlowEntityPicker/spec.md)**, mirroring
[`FlowClassCheckoutPicker`](../FlowClassCheckoutPicker/spec.md)'s own shape (#6443) for
`/admin/payments/checkout`'s Shop-order picker (#6488). One difference from the class picker worth
naming: this one is **scoped to a picked client**, not tenant-wide — its `Load` reads that client's own
`GetOutstandingOrdersInWindowQuery` rows (filtered to the `shop-order-` `SubjectRef` prefix), so the
caller (`CheckoutPage.razor`) renders it only once a client is picked, keyed on the client's id
(`@key`) so switching clients forces a fresh load rather than showing the previous client's orders.
See `docs/ui/pages/admin/payments/checkout/spec.md` → *Picking a Shop order to pay for* for the full
behaviour (window, amount pre-fill, description, binding).
