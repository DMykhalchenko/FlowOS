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
- fiscalization/PRRO — **required**, not conditional; see the card-checkout gate below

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

## Card checkout constraint — goods are not exempt like services (#4294)

**Every payment FlowOS takes today is a service, and that is why no fiscal receipt exists anywhere in
this repository.** Platform subscriptions and studio booking prepay are both settlement for a service,
and p.14 art.9 of Law 265/95-VR exempts services paid *exclusively* through remote banking systems or a
money-transfer service (LiqPay qualifies, per NBU letter 30.12.2020 No.57-0009/80572) from RRO/PRRO
entirely. Grep for `PRRO`, `fiskal` or `chek` in this repo matches nothing but the `FlowCheckbox` UI
component — there has never been anything to fiscalize.

**Shop sells goods, and the exemption does not reach goods.** The exemption text is "за послуги" — for
services — and for a good, the place of delivery makes the sale a *settlement operation* regardless of
how it was paid for (IPK DPS 03.11.2020 No.4520, 29.06.2021 No.2541; Supreme Court 520/7835/19,
16.04.2021). The seller of record for a Shop sale is the **studio**, not FlowOS —
`PaymentProviderCredentialResolver` already refuses the platform-wide credential in Staging and
Production, so each tenant settles through its own merchant account and carries its own fiscal
obligation. Wiring a card checkout onto a Shop `Order` the way LiqPay is wired onto booking prepay would
put the *studio* into a fiscal violation on its first sale — 100% of the transaction as a penalty, 150%
on each one after, full sanctions in force since 01.08.2025 — because that precedent is legitimate for a
service and does not carry over to a good.

**Gate: a Shop card checkout must not merge without a fiscalization path wired for the selling tenant.**
An `Order`/payment integration PR under `src/Modules/Shop` that lets a customer pay by card is blocked
unless one of the fiscalization approaches below (or a documented owner risk-acceptance, recorded in
`docs/domain/decision-log.md`) ships in the same change. `PlaceOrderHandler` confirming an order with no
payment step, as it does today, is unaffected — nothing fiscal-relevant happens until money moves by
card.

**Chosen shape: the tenant picks the fiscalization path when it connects payments, not FlowOS.**
Decided 2026-08-21 (owner call, `DEC-084`) — not because either mechanism is preferred on its own
merits, but because the two shapes are provider integrations of comparable size and FlowOS cannot know
which one fits a given studio's existing fiscal setup (some already run Checkbox/Vchasno.Kasa for
in-person sales; others have nothing yet and would take the zero-extra-cost path). Both are in scope,
selected per tenant, mirroring how `PaymentProviderConnection` already lets a tenant pick its own
merchant account rather than FlowOS picking one for all tenants:

- **LiqPay built-in PRRO (SCR Kasa)** — no new credential from the studio; rides the LiqPay merchant
  connection the studio already holds, at no extra cost on LiqPay's tariff. The natural default for a
  studio with no existing fiscal setup.
- **External provider (Checkbox, Vchasno.Kasa)** — needs a per-tenant credential, a cashier identity, and
  shift open/close handling. The path for a studio that already has fiscal infrastructure it wants Shop
  to use instead of adopting a second one.

The settings surface and credential model for the external-provider path (and whether one is needed for
LiqPay-only tenants at all) is scoped separately in #4295 — deliberately not designed here, since
building the general case before this decision would have built for a branch that might not apply to a
given tenant.

**Open question — not resolved here: are gift certificates and internal credits goods or services for
this purpose?** Both are listed in Shop's *Core Concepts* above. Two readings compete and neither is
settled: (a) the certificate/credit is a means of payment — its sale is an advance/voucher issuance, not
a supply of goods, so only the later `Product` redemption is a fiscal event; (b) the certificate/credit
is itself sold for money and must fiscalize at that point, independent of redemption. This needs the
same accountant confirmation `docs/process/pre-launch-groundwork.md` §A7 already calls for on РРО/ПРРО
applicability generally, and is out of scope for whoever builds either checkout path above until
answered.
