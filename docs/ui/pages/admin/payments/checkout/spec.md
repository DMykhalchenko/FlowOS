# Generate checkout (`/admin/payments/checkout`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/payments/checkout` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Payments/CheckoutPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin (create-form) |
| **Board** | `canvas/Pay.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | page-canon §8 (Admin archetype) — no dedicated TRC for Payments |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Manually generate an online checkout for a client — order id, amount — reached from the feed's «Новий чек» (the «Оплати» cell) or, with the client locked, from the client card's «Оплата» ▸ «Чек» (#6433). **Through whichever online rail the studio has Connected**, not through a named one (#5180).

## Component inventory

`FlowSegmented` (#6453/#6488, Type — the first field: "Без прив'язки" / "Заняття" / "Товар", §4a form-segmented treatment) · `FlowClientPicker` · `FlowClassCheckoutPicker` (#6443, conditional on Type) · `FlowShopOrderCheckoutPicker` (#6488, conditional on Type + client) · `FlowLineField` (amount, UAH) · `FlowButton` (back-link, submit) · an inline-SVG QR plate on the monobank success state (#6360) · `FlowPresentationOverlay` (#6455, monobank success state only — component-canon §4c) — **no `FlowForm`/`EditForm` validation wrapper for per-field errors** (see Discrepancies). The order number is generated internally but **not rendered as a field** (#6454) — see *Behaviour*.

## Field order (#6453, owner-requested reorder, 2026-09-28; #6488 added the Shop branch)

The form leads with **type**, not client: **Type → Instance/Order (conditional, position depends on
Type) → Client → Amount + description (auto-filled)**. Two conditional pickers exist and they sit on
**opposite sides of Client**, because what each one is scoped to differs:

| Step | Field | Notes |
|---|---|---|
| 1 | **Type** (`FlowSegmented`, Filled) | "Без прив'язки" (free amount, today's default), "Заняття" (class occurrence), or "Товар" (Shop order, #6488) — extensible; Leasing rental is scoped separately (#6452) and is not an option here yet. |
| 2a | **Instance** (`FlowClassCheckoutPicker`) — Type = "Заняття" only | Renders BEFORE Client: the occurrence is tenant-wide, not client-scoped. Picking one pre-fills the amount below from its price (still editable) and loads the occurrence's roster for step 3. |
| 3 | **Client** (`FlowClientPicker`, or the locked bar — #6433) | For a class-occurrence Type, the picked occurrence's **confirmed-booking roster is listed ahead of the general search** (owner ruling, "сперва тех, кто на событии") — every confirmed booking regardless of check-in state. The general tenant-wide search still finds anyone not on that roster the moment the operator types a name. A `?clientId=`-locked entry (#6433) still renders the client LOCKED regardless of Type — locking pre-answers "who", not "what for". |
| 2b | **Order** (`FlowShopOrderCheckoutPicker`, #6488) — Type = "Товар" only | Renders AFTER Client, not before: unlike a class occurrence, a Shop order's list IS the picked client's own placed-but-unsettled orders — there is nothing to list until a client is picked. Picking pre-fills the amount below from the order's outstanding balance and its internal description from the order's own line items (see *Behaviour*). |
| 4 | **Amount + description** | Amount pre-fills from the occurrence's price on a class-bound Type (unchanged from #6443) or from the picked order's outstanding balance on a Shop-bound Type (#6488), and stays editable in both cases. The description is never a visible field on this page (see *Behaviour*) — it is built internally: the bare occurrence title for a class-bound checkout, the order's own line-item description for a Shop-bound one, matching the free-amount path's own generic order-based description in kind, not content. |

Switching Type away from "Заняття"/"Товар" clears the picked instance/order (and the class roster, for
"Заняття") — a stale selection cannot silently ride along on the free-amount path, and switching between
"Заняття" and "Товар" cannot leave one type's pick attached to the other's submit. Submitting with Type =
"Заняття"/"Товар" and nothing picked is refused (the submit key stays disabled) — the Type now states
intent up front, so an unfinished pick is an incomplete form, not a silent fall-through to the free-amount
path.

## Live card from 1024 px (D52-M2, #9665 layer 3)

The form is a column plus a live card at its right (the `Summary` slot of `FlowCreatePanel`, as `DeskWizard`); below 1024 px there is no card. The card «Посилання на оплату» is rows **Тип · Клієнт · Сума · За що** («ще не обрано» in grey until chosen; «За що» is the picked class or Shop order, «Без прив'язки» on the free-amount path), updated on every field, with the line «Клієнт побачить сторінку оплати з цією сумою.» Nothing is written about how long the link lives: the checkout command does not return a lifetime, and the decision is «if the domain has none — no row». After «Створити посилання» the card carries the link itself, «Копіювати» and the QR (as `InviteStudentCreated`); from 1024 px the column does not draw its own copy of the QR, below it the column keeps it. The no-provider and no-access states have no card.

## Picking a Shop order to pay for (#6488)

The free-amount form is still the default (Type = "Без прив'язки"). Picking the "Товар" Type instead
requires a client first (step 3 above) — the order list is scoped to that client, unlike the class
picker, which lists tenant-wide before any client is chosen:

- **Which orders.** That client's **placed-but-unsettled** Shop orders only: `SubjectRef` prefix
  `"shop-order-"` (`ShopOrderPaymentOrderId`) over the existing `GetOutstandingOrdersInWindowQuery`
  (Payments.Application, reused read-only — no new Application-layer query, matching #6443's own
  precedent of Web-side composition over an existing query) filtered to the picked `ClientId`. Window:
  90 days back to now (`ShopOrderCheckoutClient`'s own constant) — a Shop order carries no future
  "upcoming" half the way a class occurrence does (it is always placed in the past), so this is
  look-back only, sized the same way the class picker's window is: to keep the list short rather than
  showing the client's whole order history.
- **Amount.** Pre-fills from the order's `OutstandingKopecks` (its remaining balance — a partially
  settled order pre-fills the remainder, not the original total) but stays **editable** (owner ruling,
  same as the class-bound path) — a partial payment is still expressible. Checked against the order's
  outstanding balance exactly as any other bound payment is (`Order.EnsureChargeable`, inside the same
  `GenerateOnlineCheckoutCommand` pipeline every other checkout on this page already goes through).
- **Description.** The order's own description, as `OrderPlacedProvisionsPaymentsOrderHandler` built it
  at provisioning time — the product name(s), e.g. "Килимок для йоги ×2", or "Shop order" as its own
  fallback when no line item can be read. No richer format is built here, matching the class-bound
  path's #6453 ruling: one convention for a bound checkout's description, not a page-specific one.
- **Binding to the order.** The existing Shop-provisioned Payments order, by its `SubjectRef`
  (`ShopOrderPaymentOrderId.For(shopOrderId)`) — **no new order is created.** Submitting calls the same
  `PaymentClient.GenerateCheckoutAsync` the free-amount path already uses, with the picked order's
  `SubjectRef` as the `orderId` argument instead of a freshly generated one. `GenerateOnlineCheckoutCommand`'s
  own handlers call `OrderProvisioner.EnsureAsync` internally (as they do for every checkout on this
  page) — idempotent by subject ref, so against an already-provisioned Shop order it finds and returns
  the existing order rather than creating a second one. **This page's own code never calls
  `OrderProvisioner.EnsureAsync` directly** — see the *Task objective*'s own warning against
  reintroducing the #5566 double-writer race; going through the existing command pipeline is what keeps
  that true.
- **A client with no unsettled Shop orders** sees the picker's own empty state (`FlowEntityPicker`'s
  `EmptyMessage`), not a broken or silently-hidden field — matching the class picker's own empty-window
  handling.

## Behaviour

## Picking a class to pay for (#6443, owner ruling 2026-09-27; narrowed #6460, owner ruling 2026-09-28; reordered by #6453)

The free-amount form is still the default (Type = "Без прив'язки"). Picking the "Заняття" Type instead:

- **Which occurrences.** Upcoming AND recent-past (owner ruling): a studio may generate a checkout for a
  class that already happened, not only one still ahead. Filtered to `BookingOpen` status only — a draft
  is not yet published and a cancelled one no longer happens, so neither is a class to charge for. Window:
  14 days back, 60 days ahead (`ClassCheckoutClient`'s own constants — no product requirement pins these
  exactly, they exist so the list stays short rather than showing the studio's whole history). **Also
  excluded (#6460, owner ruling 2026-09-28): an occurrence a checkout can never be generated for —
  already Sealed, or already started with no roster ever opened.** Until #6460 both stayed in the
  dropdown and only refused on submit (cases 2 and 4 below); the picker now asks the same roster state
  those refusals were already reading and drops the dead ends before the operator can pick one
  (`ClassCheckoutClient.GetOccurrencesAsync`, via `IAttendanceAdminClient.GetOccurrenceStatusesForSlotsAsync`
  — a batch roster-state read, not `GetRosterForSlotAsync` looped over the window, which would also
  compose CRM/walk-in detail the filter does not need and, for a Sealed occurrence, drain the trust
  ledger as a side effect once per candidate on every page load).
- **Amount.** Pre-fills from the occurrence's price (`Money`-formatted, same live-formatting field as
  today) but stays **editable** (owner ruling) — a discount or partial payment is still expressible. Amount
  is checked against the resulting order's outstanding balance exactly as any other class-bound payment is
  (`Order.EnsureChargeable`) — raising it above the class price is refused, same as it is everywhere else
  this order-ref convention is used.
- **Description.** **#6453 (owner ruling 2026-09-28, supersedes #6443's own ruling below): the BARE
  occurrence title — no date/time, instructor, or hall.** This matches self-booking's own convention
  exactly (`BookingPage.razor` passes `Slot.Title`, nothing else, into `GenerateOnlineCheckoutCommand`)
  and the roster's own «Оплата» step (`WalkInPaymentClient`'s other callers) — one convention for the
  field, not two. ~~Built from the occurrence's metadata — title, studio-time date/time, instructor,
  hall — instead of the generic «Замовлення {orderId}». Scoped to this one flow (owner ruling): the
  roster's own «Оплата» step (`WalkInPaymentClient`) still sends the bare class title, unchanged.~~ (the
  #6443 ruling this replaces, kept struck through rather than deleted — the two rulings were in direct
  tension for the same field, and #6453 is the one that held.)
- **Binding to the class**, in order of preference:
  1. **An existing confirmed booking** for the picked client on that occurrence — the checkout goes through
     exactly as the roster's own resumed payment would (`ClassPaymentSubject.Booking`,
     `BookingPaymentOrderId`), so it is visible from that occurrence's `EventDetail` and cannot duplicate.
  2. **No booking, occurrence not yet conducted** (no `ActOccurrence` opened) — a plain booking is created
     first (the same path `/admin/bookings/new` uses), then bound as above. `Booking.Create` itself still
     refuses once the occurrence has already started (`booking.class_already_started`) — the page names it
     rather than falling through to the generic "unexpected error" line (found live, dev-server
     verification, #6443: this code has no `DomainErrorLocalizer` entry, since it names no aggregate an
     operator recognises as "booking") — but since #6460 that refusal is no longer reachable from THIS
     picker: an already-started, never-opened occurrence is excluded from the dropdown before the operator
     can select it. The refusal remains live for `/admin/bookings/new`'s own picker, which this page does
     not narrow.
  3. **No booking, occurrence conducting now** (Open or Closing) — a walk-in participation is created
     (`ClassPaymentSubject.WalkIn`), matching `EventDetail`'s own walk-in flow, and gated by the same
     conductor rule that flow already enforces (DEC-147, owner ruling: the operator must be the named
     conductor, or no conductor is named yet).
  4. **No booking, occurrence already Sealed** — refused in the domain (nothing can be retroactively
     attached to a sealed roster today; owner ruling: refuse rather than build that capability for this
     page), but since #6460 a Sealed occurrence is excluded from the dropdown outright, so this case is no
     longer reachable from the picker either — kept here as the reason the exclusion exists.
- **Known gap: a client with no linked platform actor cannot be added as a walk-in to a conducting
  occurrence from this page.** The only existing capability for an actor-less person is
  `AddAnonymousVisitorWalkInAsync`, which mints a brand-new anonymous CRM client — not the one already
  picked here — so this page refuses instead (`checkout.client_has_no_platform_actor`) rather than silently
  charging a different person than the one shown. Affects only case 3 above; cases 1, 2 and 4 need no
  platform actor at all. No product decision has ruled on closing this gap.

## Behaviour

The order number is generated by the page on load (`CO-{yyyyMMdd}-{6 hex}`) — there is nothing for the operator to type or source (#5607; before this it was an empty required text box with no stated source). **It is not rendered as a field at all (#6454)** — the string carries no information the operator can act on: it exists only as the order's internal reference (`uq_payments_tenant_order_id`) and as an interpolation source for the default «Замовлення {orderId}» payment description (`Checkout.OrderDescription`). Showing it as a disabled `FlowLineField` (#5607's own shape) gave the operator a value to look at with no decision it informs — an unreadable reference string, not a hint. `_orderNumber` keeps being generated and used exactly as before; only the visible field is gone. 6 hex chars is 24 bits of entropy against `RecordPaymentSheet`'s full-GUID precedent for the same `uq_payments_tenant_order_id` uniqueness constraint — a smaller space, deliberately, because a collision here is not a crash: `GenerateOnlineCheckoutCommand` reports `payment.order_id_exists` (localized) exactly as a hand-typed duplicate would, and expected admin-checkout volume per tenant per day keeps the odds low. Widen if that assumption stops holding. Submit is gated by a computed `CanSubmit` (client selected + amount parses as a positive UAH decimal). The amount field is entered as UAH and converted to kopecks via the shared `Money.FromUah` formatter (`FlowOS.BuildingBlocks.Domain.Monetary.Money`, #874) at the Web boundary — the same convention `/admin/shop/products/new`'s price field uses — rather than as a raw kopecks integer typed by hand. **`SubmitAsync` always regenerates** — it unconditionally resets `_checkoutResult`/`_checkoutQr` and calls the checkout command again, so a click after a checkout already exists mints a fresh one rather than being a no-op (#6486). The `FlowCreatePanel` save label follows that: it reads «Створити посилання» before a checkout exists for the current form state and «Оновити» once `_checkoutResult` is set, so a further click is understood as regenerating a fresh code rather than repeating the first one.

**The amount field is money, not a bare number (#5727).** It renders `Type="text"` (a native `type="number"` box cannot show a grouping space or the ₴ mark at all) with a `data-money-input` marker `money-format.js` (`wwwroot/js/money-format.js`) watches: as the operator types, the box live-reformats into grouped, ₴-suffixed text — `1200` → `1 200 ₴`, `1200,5` → `1 200,5 ₴` — the same delegated-on-`document`, per-keystroke, no-Blazor-round-trip shape `phone-format.js` already uses for the tel field (`FlowLineField`'s own class-level comment: binds on `change`, never `oninput`, so a per-keystroke round-trip would reset the box mid-typing). On commit (`OnAmountChanged`, mirroring `FlowLineField`'s tel-normalization backstop) the page reformats the field to its canonical two-decimal shape via `AdminMoneyDisplay.Format` (`FlowOS.Web.Payments.AdminMoneyDisplay`) — `1 200 ₴` → `1 200,00 ₴` — the same formatter the payments feed row now renders its amount with, so a value looks the same wherever an operator reads it. Parsing back to a decimal (`TryParseAmountUah`) strips everything but a leading sign, digits, and the last comma/dot typed, so the grouping separator and the ₴ mark never reach `decimal.TryParse`. `callbackUrl`/`returnUrl` are computed by the page itself from `NavigationManager.BaseUri` (`{baseUrl}/payments/callback?tenantId={id}`, `{baseUrl}/admin/payments`) — the same pattern `BookingPage.razor`/`MembershipPurchasePage.razor` use — rather than typed by the host; a host has no reason to know LiqPay's integration URLs (#4781). On success it renders the payer handoff for the rail that actually generated the checkout (#5180). **Two shapes, and the result says which:** LiqPay is a native `POST` to its hosted checkout carrying the generated `Data`/`Signature`, opening in a new tab (the Blazor Server circuit survives the navigation; LiqPay returns the payer to `result_url`), and its hosted page renders card **and Apple Pay / Google Pay** on a supported device via the payload's `paytypes=card,apay,gpay,privat24,liqpay` (#2869). Monobank mints one invoice page per checkout and answers with its address, so the handoff is a plain link — there are no fields to post, and a link is the scriptless equivalent of the form: one user gesture, no auto-navigate, matching `BookingPage`'s treatment of the same pair. It is no longer a raw-data debug surface. **Beside the monobank link, the same address is also drawn as an on-screen QR code (#6360)** — for a client standing at the desk, who scans it with their own phone camera and pays on monobank's hosted page instead of being handed the operator's device or read a link aloud. It is an *alternative*, never a replacement: the link stays, for an operator whose client cannot scan. The QR encodes `OnlineCheckoutResult.MonobankRedirectUrl` verbatim — no shortener, no redirect of our own — so the scan lands on exactly the page the link opens. It is drawn server-side as inline SVG (`QrCodeSvg`, `FlowOS.Web.Presentation`, over the MIT-licensed, dependency-free `Net.Codecrete.QrCodeGenerator`), not by a vendored script: no `wwwroot/js` QR library existed, a client-side one would need JS interop to receive the URL, and the address carries nothing the plain link does not already expose. **Classification is unchanged — this is still the ONLINE, Pro-gated rail** (owner ruling 2026-09-26, #6358): the payer being physically present does not make it an in-person rail, because what `PaymentProviderRail.IsOnline()` distinguishes is which rail moves the money (a remote hosted checkout page vs an NFC-present terminal, #6359), and a scanned PageUrl is the same hosted checkout as a clicked one. The QR plate is dark-on-light in **both** themes: an inverted (light-on-dark) code is not read by every phone camera, so the plate does not follow the theme. LiqPay gets no QR — its handoff is a signed form POST, not an address a camera can carry. (Known IA follow-up: this is still an admin-initiated checkout; a customer-facing entry point to online payment is a separate surface.)

**Client-facing full-screen presentation (#6455).** Beside the inline QR plate, a `FlowIcon="visibility"` trigger («Показати клієнту») opens a `FlowPresentationOverlay` (component-canon §4c — a canon gap this issue closes): the same QR at a large, arm's-length-legible size, the checkout amount (`AdminMoneyDisplay.Format`), and nothing else — no admin nav, no page chrome, no the operator's own result panel behind it. It exists for the shared-device handoff itself: the operator hands their phone/tablet across the counter, the client scans, the operator dismisses («Закрити», Escape, or the backdrop) back to their own unchanged result panel — no navigation, no state change, no re-submit. **Monobank only** — LiqPay has no address to encode (same reason it has no inline QR, above), so it has nothing this overlay could show; a customer-facing view of a form-POST handoff is not this issue's scope. The overlay's own background/close-key follow the active theme; the QR plate inside it keeps the same dark-on-light-in-both-themes rule as the inline plate (component-canon §4c).

## Entry from a client card — locked client and «Назад» (#6433, owner ruling 2026-09-27)

Two entries reach this form: the feed's «Новий чек» (no client — `FlowClientPicker` as above) and the
client card's **«Оплата» ▸ «Чек»** (`components/CrmClientDetail/spec.md` → *FlowPlate grouped by intent*),
which navigates to `/admin/payments/checkout?clientId={ClientId}`.

- **`?clientId=` renders the client LOCKED**, not preselected — no picker, the name shown read-only — the
  same bar `/admin/bookings/new?clientId=` set for the card's «Заняття» (`DetailSheet/spec.md` → *Body
  handoffs*). The id is resolved through the tenant-scoped client lookup; an id this tenant does not own,
  or one that does not parse, falls back to the unlocked picker rather than to an error — a stale link is
  not an attack surface and must not reveal whether the id exists elsewhere.
- **«Назад» follows where the operator came from, then where the money is** (owner ruling: back goes to
  payments, focused on the payment):

  | State | «Назад» (`FlowCreatePanel.ParentHref`) |
  |---|---|
  | entered with `?clientId=`, nothing generated yet | the client card — `/me/feed?group=clients&client={ClientId}` |
  | entered from «Новий чек», nothing generated yet | `/admin/payments` (→ the «Оплати» cell), unchanged |
  | a checkout was generated (either entry) | the created payment — `/me/feed?group=payments&item={PaymentId}` (`OnlineCheckoutResult.PaymentId`; `pages/me/feed/spec.md` → `?item=`) |

- **Where each side lands after paying (owner ruling 2026-09-27):** the **payer** (the client, on their
  own phone after scanning) is returned to the **event card** of what they paid for — `/me/event/{SlotId}`
  — and the **operator** lands on the **payment card** (`/me/feed?group=payments&item={PaymentId}`, the
  «Назад» row above). Today both rails send the payer to an admin route (`/admin/payments` here) or the
  site root (`/`, the walk-in step in `EventDetail`), neither of which is theirs. Implemented by the
  returnUrl task under #6433. **Open:** a checkout issued from the client card has no event behind it —
  where its payer lands is not yet ruled.
- **After «Чек», manual operations stay minimal** (owner ruling): the payment settles by the provider's
  callback. The landing (`PaymentDetail` for a pending online payment) is specified by #6436.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden | Dedicated `flow-state-panel` (no tenant resolved) |
| no online rail (#5175, widened by #5180) | Dedicated `flow-state-panel`, distinct from *forbidden* — the tenant resolves fine, but has no Connected **online** rail at all. This is now the same generic `PaymentProviderRail.IsOnline()` (Monobank-or-LiqPay) check `BookingPage` gates its own online-pay option with (#5014), and it is only correct because #5180 rewired the submit path onto the provider-agnostic `GenerateOnlineCheckoutCommand`. It was deliberately NARROWER (LiqPay only) between #5175 and #5180, and that narrowness was itself a defect being held in place on purpose: a Monobank-only studio was refused a form it could in fact have used. Names what's missing and links to `/admin/settings?active=payments` rather than showing a form that can only fail after being filled in (page-canon: a product must not offer an action it cannot perform, #5014's precedent on `BookingPage`). `/me/feed`'s «Оплати» cell hides the «Новий чек» trigger that leads here for the same reason (`docs/ui/pages/me/feed/spec.md` §«Оплати»), but this page's own gate is what protects a direct URL visit. |
| validation failure | **Gap** — submit button just stays disabled; no per-field inline errors (contrast `/admin/shop/products/new`, which uses `DataAnnotationsValidator`) |
| mutation success | Inline success message + the handoff for **whichever rail generated the checkout** (#5180), in the shape that rail uses, **and copy that names no rail the checkout did not use** — the CTA is neutral («Сплатити»), and the hint follows the rail, because LiqPay's Apple Pay / Google Pay promise is a property of LiqPay's hosted page and not of paying online. Shapes: a native form POST for LiqPay (opens in a new tab — card + Apple Pay + Google Pay via `paytypes`, #2869), or, for Monobank, a plain link **plus an on-screen QR code of the same address** (#6360), **plus a «Показати клієнту» trigger opening the full-screen presentation overlay** (#6455) — whose hosted page is a redirect with no fields to post. The QR's caption names monobank's payment page and nothing else: not a new method, not an in-person rail. Which one is `OnlineCheckoutResult.Provider`'s answer, not the page's guess — the page switches on it rather than null-checking the payload halves. |
| mutation failure | Inline `flow-inline-message-error` (domain error localized, or generic) |

## Discrepancies / backlog

- No `EditForm`/`DataAnnotationsValidator` — unlike the sibling create-forms in `/admin/shop/products/new` and `/admin/crm/new`, invalid input (e.g. non-numeric amount) just leaves the submit button disabled with no explanatory per-field message. A user can't tell *why* the button won't enable.

## Change log

- **#6488** — added "Товар" (Shop product) as a third Type option, offering an existing
  placed-but-unsettled Shop order as a payment-type entry alongside "Заняття" (see *Picking a Shop
  order to pay for* above). Existing-order-only scope, per #6452's own scoping: the picker offers an
  order already placed, it does not create one inline (that is deferred to a follow-up issue pending an
  owner ruling — see the Feature's own *Open question*). No Payments/Shop domain or Application-layer
  change: reuses `GetOutstandingOrdersInWindowQuery` (filtered to the `shop-order-` `SubjectRef` prefix
  and the picked client) and the existing `GenerateOnlineCheckoutCommand` pipeline, exactly as the
  free-amount path already does — new composition-only Web-layer type `ShopOrderCheckoutClient`
  (`src/Web/FlowOS.Web/Payments/ShopOrderCheckoutClient.cs`), mirroring `ClassCheckoutClient`'s own
  shape (#6443).
- **#6486** — fixed two live-reported defects in the monobank success state. (1) The inline QR plate
  rendered visually detached, offset toward the bottom-right of the viewport: `FlowPresentationOverlay`'s
  `.fp-overlay` rule set `display: flex` unqualified, and Blazor's CSS-isolation scope attribute
  (`.fp-overlay[b-xyz]`) raised that rule's specificity above the browser's own `dialog:not([open]) {
  display: none }` default, so the overlay's own amount+QR duplicate rendered in-flow and always-on, even
  before `showModal()` ever set `[open]`. Fixed by gating the rule on `.fp-overlay[open]` — no design
  change, this restores the layout component-canon §4c already specifies. (2) The save label stayed
  «Створити посилання» after a checkout was already generated, even though `SubmitAsync` silently
  regenerates on every click; it now reads «Оновити» once `_checkoutResult` is set (see *Behaviour*
  above).
- **#6453** — reordered the form to type → instance → client → amount+description (owner-requested,
  2026-09-28): a new `FlowSegmented` Type field leads, `FlowClassCheckoutPicker` is now conditional on it
  instead of always visible, and `FlowClientPicker` moved below it, gaining `PriorityClients` so a
  class-occurrence Type lists the picked occurrence's confirmed-booking roster ahead of the general
  search. Also **replaced #6443's richer class-bound description** («title · date/time · instructor ·
  hall») with the bare occurrence title, matching self-booking's own convention exactly — the two rulings
  were in direct tension for the same field, and this is the one that held (see *Picking a class to pay
  for* → *Description*, above). No backend change: `GenerateOnlineCheckoutCommand`,
  `IWalkInPaymentClient`, and `Order.EnsureChargeable` are untouched — this is a Web-layer flow-order and
  string change over the existing #6443 plumbing, plus one new read (`IClassCheckoutClient.GetAttendeesAsync`,
  confirmed bookings joined to their client, mirroring `SignUpListClient`'s existing roster resolution).
- **#6460** — narrowed the #6443 picker (owner ruling 2026-09-28): a Sealed occurrence and an
  already-started, never-opened occurrence are excluded from `FlowClassCheckoutPicker` outright, instead
  of staying selectable and refusing only after submit (cases 2 and 4 of *Picking a class to pay for*
  above). New batch query `IAttendanceAdminClient.GetOccurrenceStatusesForSlotsAsync` (backed by a new
  `IActOccurrenceRepository.FindStatusesBySlotIdsAsync` / `GetOccurrenceStatusesBySlotIdsQuery`) — one
  roster-state read for the whole picker window rather than `GetRosterForSlotAsync` looped per candidate,
  which would also compose CRM/walk-in detail this filter does not need and, for a Sealed occurrence,
  drain the trust-eligibility ledger as a side effect on every page load. No domain model change; no
  change to `ResolveSubjectAsync`'s own refusals, which remain the reference for what the filter excludes.
- **#6455** — the monobank success state gained a «Показати клієнту» trigger opening a full-screen
  `FlowPresentationOverlay` (component-canon §4c, new — this issue closed the canon gap for a
  client-facing presentation dialog): the same QR at arm's-length-legible size + the amount, no admin
  chrome, dismissible with one action. Monobank only — LiqPay's handoff is a form POST with no address a
  camera or an overlay could present. No backend change: `GenerateOnlineCheckoutCommand` and
  `OnlineCheckoutResult` are untouched, the overlay renders data the page already fetched.
- **#6454** — removed the visible, disabled order-number `FlowLineField` from the form (owner
  clarification: the original ask, mis-scoped around the monobank link, was actually about this field).
  It named a reference the operator has no use for and nothing to act on. `_orderNumber` keeps being
  generated and used internally (uniqueness reference, default description interpolation) — only the
  operator-facing field is gone. No command/query change.
- **#6443** — added the optional `FlowClassCheckoutPicker` (see *Picking a class to pay for* above): the
  operator can bind this checkout to a class occurrence instead of only a bare client + free amount.
  `GenerateOnlineCheckoutCommand`/`Order` untouched — the class-bound path reuses the existing
  `ClassPaymentSubject`/`BookingPaymentOrderId`/`WalkInPaymentOrderId` conventions and delegates to
  `IWalkInPaymentClient.RequestAsync`/`OpenCheckoutAsync` (which gained an optional `description` override,
  scoped to this one call site). New composition-only Web-layer type: `ClassCheckoutClient`
  (`src/Web/FlowOS.Web/Payments/ClassCheckoutClient.cs`), built entirely from existing scope-isolated
  clients (`IScheduleAdminClient`, `IBookingAdminClient`, `IAttendanceAdminClient`, `ICrmAdminClient`) —
  no new Scheduling/Attendance/Payments Application-layer query or command.
- **#6362 PR 4b** — the QR plate moved into the shared `FlowQrCode` component (`Components/Shared/FlowQrCode.razor`), which EventDetail's walk-in payment step renders too, so the two plates cannot drift. The rendering is unchanged (same colours, size, caption; the CSS moved with it), and the amount parse moved to `AdminMoneyDisplay.TryParseUah` for the same reason.
- **#6360** — the monobank handoff gained an on-screen QR code of the same `MonobankRedirectUrl`, next to the link rather than instead of it, so a client at the desk can pay from their own phone. Server-rendered SVG (`QrCodeSvg`), no new script, no backend change: `GenerateOnlineCheckoutCommand` and `CreateMonobankInvoiceCommand` are untouched. Deliberately still the online/Pro rail (owner ruling 2026-09-26, #6358/#6359). The mockup's success state was also stale — it still showed LiqPay's raw `Data`/`Signature` textareas that #5180 retired — and now shows the monobank handoff it actually renders.
- **#5727** — follow-up to #5607, reported on staging 2026-09-16: the amount field was `type=number` and still showed a bare `1500.5` after blur, and the payments feed rendered the invariant `Money.ToDisplay()` shape (`"1500.50 UAH"`) rather than money. The field is now `Type="text"` with `money-format.js` live-formatting it (`1 500,50 ₴`) and a commit-time reformat to the same canonical shape via the new `AdminMoneyDisplay`, which the payments feed row (`PaymentFeedItem.Location`) now also uses.
- **#5607** — the order id was an empty required text box with no stated source (owner-reported on staging, 2026-09-13); it is now generated by the page and shown read-only, matching `RecordPaymentSheet`'s existing `manual:{Guid}` convention for an admin-initiated order with no natural aggregate, but in a short human-legible shape since this one also feeds the payer-facing checkout description (`Checkout.OrderDescription`). The amount field switched from raw kopecks-as-a-string to a UAH decimal converted via `Money.FromUah`, the same convention `/admin/shop/products/new`'s price field uses (closes the money-entry-convention discrepancy this spec previously listed).
- **#5180 (review, second pass)** — the *no online rail* panel's BODY still read «Підключіть LiqPay». True while the gate was LiqPay-only; false the moment #5180 widened it to `IsOnline()`, because connecting Monobank then satisfies the very gate whose text sends the studio to configure the acquirer that refused their merchant activation on 2026-09-03. Now names no rail, with its own assertion. **The pattern across all three review findings on this PR: widening a gate silently invalidates every string written when the gate was narrow** — the copy is part of the behaviour, and a rail-neutral surface has to be neutral in its words as well as its links.
- **#5180 (review)** — the CTA read «Сплатити через LiqPay» and the hint promised LiqPay's wallet methods, both rendered unconditionally. Correct while LiqPay was the only rail this page could use; the moment the page could hand off to Monobank, the one studio the change exists for would have been shown the wrong acquirer's name on a button leading somewhere else. CTA is now neutral (matching `BookingPage`'s `Booking.PayNow`, which names no rail on the same pair) and the hint branches. **Caught in review, not by the tests** — they asserted `a[href]` and `form[action]`, which a wrong label passes; the copy now has its own assertion, with the LiqPay branch as its control.
- **#5180** — the submit path was rewired onto the provider-agnostic `GenerateOnlineCheckoutCommand` (#5047), the same one `BookingPage`/`MembershipPurchasePage` already use, and the *no online rail* gate widened to match. Before this the page called `GenerateLiqPayCheckoutHandler` directly and was typed to `LiqPayCheckoutResult`, so it never read the connected rail at all: a Monobank-only studio was either refused by the narrow gate or, had the gate been widened alone, would have filled the whole form and failed on submit. **The gate and the submit path had to move together** — widening one without the other converts a refusal into a dead end one click later, which is why #5175 deliberately left the narrow gate in place and filed this instead.
- **#5175** — added the *no online rail* required state: the page rendered the full form unconditionally for a tenant with only in-person payment configured, which could only fail after «Згенерувати» with a domain error — the same class of defect #5014 fixed on `BookingPage`'s client-facing entry point.
- **#4781** — removed the mandatory Callback URL / Return URL fields, which required a host to know LiqPay's integration URLs to submit the form at all. The page now computes both itself from `NavigationManager.BaseUri`, matching `BookingPage.razor`/`MembershipPurchasePage.razor`.
- **#4758** — removed two fields the owner reported as internal/confusing on a form a studio admin fills by hand: the `10000 = 100.00 грн` kopecks-conversion helper text under the amount field, and the description field entirely. LiqPay's checkout still receives a description (it renders on the payer-facing hosted page) — the page now builds one itself from the order id (`Замовлення {orderId}`) instead of asking the admin to type it.
