# Shop Domain Baseline

Trace ID: TRC-DOMAIN-SHOP-001

## Core Rule

Mini shop is part of FlowOS scope, but this is not a full marketplace platform.

Do not build a Shopify clone.

## Core Concepts

- Product
- ProductCategory
- ProductVariant
- InventoryItem
- Cart
- Order
- OrderItem
- DiscountCode
- GiftCertificate

## Initial Scope

- product catalog
- cart
- LiqPay checkout
- optional internal credits as an additional payment method
- admin order management
- studio pickup

## Future Scope

- Nova Poshta
- Ukrposhta
- fiscalization/PRRO if required

## Payments integration — not yet wired (#3911)

`src/Modules/Shop` has **zero** references to the Payments module anywhere in its Domain, Application, or
Infrastructure layers, and no `ShopOrderId`-style subject-reference convention exists in the repo (guarded
by `PaymentOutcomeConsumerCensusTests.TheParse_FindsTheKnownTransitionsAndConsumers`, which fails the day
one is added). Audited 2026-08-12, with file/line evidence:

- **No live path creates a `Payments.Domain.Aggregates.Order`/`Payment` row for a Shop transaction.**
  `PlaceOrderHandler` (`src/Modules/Shop/FlowOS.Modules.Shop.Application/Commands/PlaceOrderCommand.cs`)
  reserves stock and calls `Order.Place`, which sets `Status = OrderStatus.Confirmed` immediately — no
  payment step, no call into Payments, no money collected. The only UI surface that reaches it is the admin
  page `PlaceOrderPage.razor` (`orders.MapPost("/")` in `ShopEndpoints.cs`, staff-only + Pro-gated); there is
  no customer-facing cart or checkout page. In effect a Shop order today is an ops-manual "record a sale
  the studio already collected payment for elsewhere," not a paid checkout flow.
- **This is planned-but-not-built, not a live defect.** `LiqPay checkout` has been in this doc's *Initial
  Scope* since the module's baseline (above) — real-money Shop checkout is intended — but no backlog issue
  currently tracks building it (searched: no open/closed issue matching "shop checkout", "shop LiqPay", or
  "shop payment" targets this work). Because no live path moves real money through Shop today, there is
  nothing for a missing consumer to react to, and this does **not** meet the Task→Bug reclassification bar
  in `AGENTS.md` (no user-visible incorrect behavior exists to reclassify).
- **Decision: deferred, no tracking issue yet.** When shop-checkout-with-real-payment is built, that
  feature must mint a `ShopOrderId`-equivalent convention and register `IOutboxEventHandler`s for the
  terminal Payment events Shop actually needs (at minimum `PaymentCompleted`/`Accepted`/`Failed`/`Expired`
  to release stock, mark the order paid, or roll back the reservation) — file that consumer work as part of
  the checkout feature's own issue, not retroactively against this audit.

Tracked in the machine-checked matrix `tests/Architecture/FlowOS.Tests.Architecture/Payments/PaymentOutcomeConsumerCensusTests.cs`
(#3909 census) — every `Payment` terminal event × Shop cell is classified `"#3911 — Shop not wired to
Payments"`, and a second guard in the same test fails loudly if a `ShopOrderId` convention ever appears
without this doc being updated alongside it.
