# Generate checkout (`/admin/payments/checkout`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/payments/checkout` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Payments/CheckoutPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin (create-form) |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | page-canon §8 (Admin archetype) — no dedicated TRC for Payments |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Manually generate a LiqPay checkout for a client — order id, amount, callback/return URLs — reached from `/admin/payments`'s "New checkout" action.

## Component inventory

`FlowClientPicker` · `FlowField`/`FlowInput` (order id, amount) · `FlowButton` (back-link, submit) — **no `FlowForm`/`EditForm` validation wrapper for per-field errors** (see Discrepancies).

## Behaviour

Submit is gated by a computed `CanSubmit` (client selected + order id non-empty + amount parses as a positive integer of kopecks). `callbackUrl`/`returnUrl` are computed by the page itself from `NavigationManager.BaseUri` (`{baseUrl}/payments/callback?tenantId={id}`, `{baseUrl}/admin/payments`) — the same pattern `BookingPage.razor`/`MembershipPurchasePage.razor` use — rather than typed by the host; a host has no reason to know LiqPay's integration URLs (#4781). On success (#2869), it renders a real **LiqPay checkout form** — a native `POST` to LiqPay's hosted checkout (`https://www.liqpay.ua/api/3/checkout`) carrying the generated `Data`/`Signature`, with a «Сплатити через LiqPay» submit that opens LiqPay in a new tab (the Blazor Server circuit survives the navigation; LiqPay returns the payer to `result_url`). LiqPay's hosted page renders card **and Apple Pay / Google Pay** on a supported device — the wallet methods are enabled by the payload's `paytypes=card,apay,gpay,privat24,liqpay`. It is no longer a raw-data debug surface. (Known IA follow-up: this is still an admin-initiated checkout; a customer-facing entry point to online payment is a separate surface.)

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden | Dedicated `flow-state-panel` (no tenant resolved) |
| no online rail (#5175, narrowed by #5180) | Dedicated `flow-state-panel`, distinct from *forbidden* — the tenant resolves fine, but has no Connected **LiqPay** rail. Not the generic `PaymentProviderRail.IsOnline()` (Monobank-or-LiqPay) check `BookingPage` gates its own online-pay option with (#5014): this page still submits through `GenerateLiqPayCheckoutHandler`, hardcoded to LiqPay, so a Monobank-only studio would pass an `IsOnline()` check and still fail on submit (#5180, filed and deliberately not fixed alongside this — that's what rewires the submit path onto the provider-agnostic `GenerateOnlineCheckoutCommand`, at which point this gate should widen to match). Names what's missing and links to `/admin/settings?active=payments` rather than showing a form that can only fail after being filled in (page-canon: a product must not offer an action it cannot perform, #5014's precedent on `BookingPage`). `/me/feed`'s «Оплати» cell hides the «Новий чек» trigger that leads here for the same reason (`docs/ui/pages/me/feed/spec.md` §«Оплати»), but this page's own gate is what protects a direct URL visit. |
| validation failure | **Gap** — submit button just stays disabled; no per-field inline errors (contrast `/admin/shop/products/new`, which uses `DataAnnotationsValidator`) |
| mutation success | Inline success message + a LiqPay checkout **form** (native POST to LiqPay, opens in a new tab) — card + Apple Pay + Google Pay via `paytypes` (#2869) |
| mutation failure | Inline `flow-inline-message-error` (domain error localized, or generic) |

## Discrepancies / backlog

- No `EditForm`/`DataAnnotationsValidator` — unlike the sibling create-forms in `/admin/shop/products/new` and `/admin/crm/new`, invalid input (e.g. non-numeric amount) just leaves the submit button disabled with no explanatory per-field message. A user can't tell *why* the button won't enable.
- Amount is entered and validated as raw kopecks-as-a-string (`Type="number"`), rather than a UAH amount converted via `Money.FromUah` the way `/admin/shop/products/new`'s price field does — an inconsistent money-entry convention between two sibling admin forms.

## Change log

- **#5175** — added the *no online rail* required state: the page rendered the full form unconditionally for a tenant with only in-person payment configured, which could only fail after «Згенерувати» with a domain error — the same class of defect #5014 fixed on `BookingPage`'s client-facing entry point.
- **#4781** — removed the mandatory Callback URL / Return URL fields, which required a host to know LiqPay's integration URLs to submit the form at all. The page now computes both itself from `NavigationManager.BaseUri`, matching `BookingPage.razor`/`MembershipPurchasePage.razor`.
- **#4758** — removed two fields the owner reported as internal/confusing on a form a studio admin fills by hand: the `10000 = 100.00 грн` kopecks-conversion helper text under the amount field, and the description field entirely. LiqPay's checkout still receives a description (it renders on the payer-facing hosted page) — the page now builds one itself from the order id (`Замовлення {orderId}`) instead of asking the admin to type it.
