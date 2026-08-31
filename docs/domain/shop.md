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

### The tenant-side KVED barrier — earlier than the fiscal one, and independent of it

**Fiscalization is not the first thing that stops a studio from using Shop. Its КВЕД codes are.** A
Ukrainian ФОП may only carry out activities whose КВЕД codes are registered against it, and a studio
registers the codes its actual work needs — typically services (96.04 «Діяльність із забезпечення
фізичного комфорту», 85.51 «Освіта у сфері спорту та відпочинку», 93.13, 86.90). **None of those
authorise the sale of goods.** Retail trade is its own family (47.xx — 47.91 for online/mail-order,
47.71/47.72/47.19 for over-the-counter), and a ФОП selling goods without a matching registered code is
carrying out unregistered activity.

Why this is a *separate* barrier and not a footnote to the fiscal one:

- **It binds earlier.** Fiscalization governs *how* a sale is receipted; КВЕД governs whether the
  studio may make the sale at all. A studio can be perfectly ready to fiscalize and still not be
  allowed to sell.
- **It binds on the simplified system specifically.** For a single-tax ФОП, income from an activity
  outside its registered КВЕД is not merely irregular — under п.298.2.3 ПКУ it is taxed at 15% and is
  grounds for losing simplified status altogether, which is a materially worse outcome than a fiscal
  penalty on one receipt.
- **FlowOS cannot detect it.** There is no signal in the platform that distinguishes a studio with
  47.xx registered from one without. The fiscal gate has an observable counterpart — a
  `FiscalRegisterConnection` either exists or does not — and this one has none.
- **Group 2 has a second trap.** A ФОП on group 2 may sell goods only to the population and to other
  single-tax payers; a sale to a general-system legal entity throws it out of group 2. Shop's buyer is
  a studio's client, so this is usually satisfied — but it is not satisfied *by construction*, and a
  corporate gift-certificate purchase is exactly the case that breaks it.

**Consequence for the product, deliberately not a code gate.** Shop onboarding must *tell the studio*
that goods-trade КВЕД codes are a precondition, at the point it connects payments — the same surface
#4295 designs for the fiscal path. It must not attempt to verify them: FlowOS has no access to the
registry, and a check that cannot say "no" would be worse than an honest warning. Whether this becomes
a required acknowledgement or plain informational copy is a UX decision that belongs with #4295, not
here.

**This is the tenant's obligation, not FlowOS's**, and it does not touch the platform's own КВЕД
selection — that is `docs/process/pre-launch-groundwork.md` §A2, about FlowOS as an IT/platform
business, and it is a different question with different codes — §A2 was, until #4852, the **only**
mention of КВЕД anywhere in `docs/`, which is why the tenant-side barrier is easy to assume is already
covered. It is not; the two share a word and nothing else. Both need the same accountant confirmation
§A7 already calls for.

**Open question — not resolved here: are gift certificates and internal credits goods or services for
this purpose?** Both are listed in Shop's *Core Concepts* above. Two readings compete and neither is
settled: (a) the certificate/credit is a means of payment — its sale is an advance/voucher issuance, not
a supply of goods, so only the later `Product` redemption is a fiscal event; (b) the certificate/credit
is itself sold for money and must fiscalize at that point, independent of redemption. This needs the
same accountant confirmation `docs/process/pre-launch-groundwork.md` §A7 already calls for on РРО/ПРРО
applicability generally, and is out of scope for whoever builds either checkout path above until
answered.

## Fiscal register connection — the settings surface #4294 needs (#4295)

**No new aggregate for the LiqPay path.** SCR Kasa fiscalizes off the studio's already-`Connected`
`PaymentProviderConnection` for LiqPay — nothing new is stored, read, or resolved for this branch. A
tenant on this path needs no settings screen beyond the LiqPay connection it already manages.

**New aggregate for the external-provider path: `FiscalRegisterConnection`, in the Payments module
(DEC-085)** — mirroring `PaymentProviderConnection` field-for-field, because a fiscal-register credential
is the same shape as a payment-provider credential: a per-tenant secret the platform stores encrypted and
never falls back from.

```
FiscalRegisterConnection : ITenantOwned, IHasDomainEvents
  Id: FiscalRegisterConnectionId
  TenantId: TenantId
  Provider: FiscalRegisterProvider (Checkbox = 1, VchasnoKasa = 2)
  Status: FiscalRegisterConnectionStatus (Connected | Disconnected)
  CredentialRef: FiscalRegisterCredential (CipherText: string — same shape as ProviderCredential)
  CredentialVersion: int
  CashierRef: CashierIdentity (ExternalCashierId: string, DisplayName: string?)
  ShiftState: FiscalShiftState (Closed | Open) — an in-aggregate mirror of the provider's own shift,
    not authoritative over it
  CurrentShiftOpenedAt: DateTimeOffset?
  ConnectedByUserId: Guid
  ConnectedAt / UpdatedAt / DisconnectedAt / LastVerifiedAt: DateTimeOffset(?)
```

One row per `(TenantId, Provider)`, same reuse-on-reconnect and unique-index shape as
`PaymentProviderConnection` (INV-PAY-009's pattern). Invariants, `fiscal.*` namespace mirroring `payment.*`:

- `fiscal.register_already_connected` — Reconnect refuses an already-`Connected` row.
- `fiscal.credential_required` — empty ciphertext rejected on Connect/Reconnect/RotateCredential.
- `fiscal.register_not_connected` — RotateCredential/OpenShift/CloseShift/IssueReceipt all require
  `Connected`.
- `fiscal.shift_already_open` / `fiscal.shift_not_open` — shift-state guards on `OpenShift`/`CloseShift`.
- `fiscal.shift_required_for_receipt` — a receipt cannot be issued without an open shift, matching how a
  physical PRRO gates fiscal-document issuance.
- Every credential-replacing transition (Reconnect, RotateCredential, Disconnect) clears `LastVerifiedAt`,
  the same rule `PaymentProviderConnection.MarkVerified` already states explicitly.

Domain events: `FiscalRegisterConnected`, `FiscalRegisterCredentialRotated`, `FiscalRegisterDisconnected`,
`FiscalShiftOpened`, `FiscalShiftClosed`, `FiscalReceiptIssued(TenantId, OrderId, ReceiptUrl?, IssuedAt)`
— the last is the hook a future Shop checkout consumes via an `IOutboxEventHandler` to trigger buyer
delivery, never a direct cross-module call.

**No-platform-fallback rule — harder than Payments', not a mirror with an escape hatch.**
`FiscalRegisterCredentialResolver` mirrors `PaymentProviderCredentialResolver.ResolveAsync`'s refusal
behavior: no connection row, or a `Disconnected` one, throws `fiscal.register_not_connected` in Staging
and Production. Unlike Payments, there is no legitimate non-merchant fallback case here at all — a
tenant that chose the external-provider path always needs a real credential, in every environment that
is not Development/Demo/a test host. Issuing a receipt through a platform-wide key would be actively
false: it would name the platform, not the studio, as the fiscal issuer of record, which is precisely the
"half-fiscalized" outcome this task's DoD warns against.

**Settings UI must state who is responsible, for both paths.** A "Фіскалізація" group in
`PaymentsSettingsBody.razor` (or a sibling body reusing its layout), shown once the tenant's Shop
card-checkout path is decided: for the external-provider path, plainly and unconditionally — not a
tooltip — that **the studio, not FlowOS, is the fiscal issuer of record and carries the legal PRRO
obligation**; for the LiqPay path, the mirror fact — SCR Kasa fiscalizes automatically through the
existing LiqPay connection, no separate credential needed, same responsible party. Data isolation is
identical to `PaymentProviderConnection`: every read is `TenantId`-scoped, no cross-tenant fallback path
exists structurally.

**Receipt delivery to the buyer is already coverable for how Shop places orders today — narrower than
first stated here, corrected in review (caught by `flowos-devops`/Zenbook on this PR).** `Order.ClientId`
is a `ShopClientId(Guid)`, and every order today is placed by staff picking an existing client on
`PlaceOrderPage.razor` (`_selectedClient.Id` → `ShopClient.PlaceOrderAsync`) — that `Guid` is CRM's own
`Client.Id`, confirmed by tracing `ClientDto.From(Client c)`
(`src/Modules/CRM/FlowOS.Modules.CRM.Application/Queries/ClientDto.cs:24-25`), which already carries a
required `Email` and optional `Phone`. There is no public/guest checkout page anywhere in the repo today
(`src/Web/FlowOS.Web/Components/Pages/Public` has none for Shop) — every `ShopClientId` in flight
resolves to a real CRM client, so an `IOutboxEventHandler` consuming `FiscalReceiptIssued` can already
resolve a delivery address via a CRM read composed in the Web layer, the ordinary shape for that
composition (matching how `Booking.ClientId` is used elsewhere).

**The real prerequisite is narrower: a `BuyerContact` field on `Order` is needed only if a guest/anonymous
checkout — one that does not require an existing CRM `Client` record — is ever built.** No such flow
exists today and none is decided; if #4294's checkout implementation stays admin-placed-order-only (or
any customer-facing checkout still requires the buyer to have or create a CRM client first), the CRM
`Client.Email`/`Phone` already covers receipt delivery and no new `Order` field is needed at all. This is
distinct from `Tenant.BillingContactEmail` (#4304): that field is the *tenant's own* billing contact, not
the *buyer's* delivery address for a receipt of their own purchase.

**Open questions left for the implementing feature, not this design:**

1. Whether a guest/anonymous Shop checkout (no existing CRM client) is ever built — if it is, `Order`
   needs the `BuyerContact` value object described above; if Shop checkout stays CRM-client-scoped, it
   does not.
2. Whether Checkbox/Vchasno.Kasa/LiqPay SCR Kasa APIs push a receipt URL/PDF synchronously on issuance or
   require a follow-up poll — not verifiable without provider API docs/sandbox access.
3. Whether `OpenFiscalShift`/`CloseFiscalShift` should be a manual studio-staff action (mirroring a
   physical cash register) or automatic (opened on first Shop sale of the day, closed on a schedule) —
   affects whether `FiscalShiftState` needs a background trigger.

Design sources reviewed for this section: `PaymentProviderConnection` and
`PaymentProviderCredentialResolver` (Payments module, read in full); `Order` aggregate and
`PlaceOrderPage.razor` (Shop module, confirmed every order resolves an existing CRM `Client`); `ClientDto`
(CRM module, confirmed it already carries `Email`/`Phone`); `PaymentsSettingsBody.razor`; DEC-084 above.
