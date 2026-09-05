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

Manually generate an online checkout for a client — order id, amount — reached from `/admin/payments`'s "New checkout" action. **Through whichever online rail the studio has Connected**, not through a named one (#5180).

## Component inventory

`FlowClientPicker` · `FlowField`/`FlowInput` (order id, amount) · `FlowButton` (back-link, submit) — **no `FlowForm`/`EditForm` validation wrapper for per-field errors** (see Discrepancies).

## Behaviour

Submit is gated by a computed `CanSubmit` (client selected + order id non-empty + amount parses as a positive integer of kopecks). `callbackUrl`/`returnUrl` are computed by the page itself from `NavigationManager.BaseUri` (`{baseUrl}/payments/callback?tenantId={id}`, `{baseUrl}/admin/payments`) — the same pattern `BookingPage.razor`/`MembershipPurchasePage.razor` use — rather than typed by the host; a host has no reason to know LiqPay's integration URLs (#4781). On success it renders the payer handoff for the rail that actually generated the checkout (#5180). **Two shapes, and the result says which:** LiqPay is a native `POST` to its hosted checkout carrying the generated `Data`/`Signature`, opening in a new tab (the Blazor Server circuit survives the navigation; LiqPay returns the payer to `result_url`), and its hosted page renders card **and Apple Pay / Google Pay** on a supported device via the payload's `paytypes=card,apay,gpay,privat24,liqpay` (#2869). Monobank mints one invoice page per checkout and answers with its address, so the handoff is a plain link — there are no fields to post, and a link is the scriptless equivalent of the form: one user gesture, no auto-navigate, matching `BookingPage`'s treatment of the same pair. It is no longer a raw-data debug surface. (Known IA follow-up: this is still an admin-initiated checkout; a customer-facing entry point to online payment is a separate surface.)

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden | Dedicated `flow-state-panel` (no tenant resolved) |
| no online rail (#5175, widened by #5180) | Dedicated `flow-state-panel`, distinct from *forbidden* — the tenant resolves fine, but has no Connected **online** rail at all. This is now the same generic `PaymentProviderRail.IsOnline()` (Monobank-or-LiqPay) check `BookingPage` gates its own online-pay option with (#5014), and it is only correct because #5180 rewired the submit path onto the provider-agnostic `GenerateOnlineCheckoutCommand`. It was deliberately NARROWER (LiqPay only) between #5175 and #5180, and that narrowness was itself a defect being held in place on purpose: a Monobank-only studio was refused a form it could in fact have used. Names what's missing and links to `/admin/settings?active=payments` rather than showing a form that can only fail after being filled in (page-canon: a product must not offer an action it cannot perform, #5014's precedent on `BookingPage`). `/me/feed`'s «Оплати» cell hides the «Новий чек» trigger that leads here for the same reason (`docs/ui/pages/me/feed/spec.md` §«Оплати»), but this page's own gate is what protects a direct URL visit. |
| validation failure | **Gap** — submit button just stays disabled; no per-field inline errors (contrast `/admin/shop/products/new`, which uses `DataAnnotationsValidator`) |
| mutation success | Inline success message + the handoff for **whichever rail generated the checkout** (#5180), in the shape that rail uses, **and copy that names no rail the checkout did not use** — the CTA is neutral («Сплатити»), and the hint follows the rail, because LiqPay's Apple Pay / Google Pay promise is a property of LiqPay's hosted page and not of paying online. Shapes: a native form POST for LiqPay (opens in a new tab — card + Apple Pay + Google Pay via `paytypes`, #2869), or a plain link for Monobank, whose hosted page is a redirect with no fields to post. Which one is `OnlineCheckoutResult.Provider`'s answer, not the page's guess — the page switches on it rather than null-checking the payload halves. |
| mutation failure | Inline `flow-inline-message-error` (domain error localized, or generic) |

## Discrepancies / backlog

- No `EditForm`/`DataAnnotationsValidator` — unlike the sibling create-forms in `/admin/shop/products/new` and `/admin/crm/new`, invalid input (e.g. non-numeric amount) just leaves the submit button disabled with no explanatory per-field message. A user can't tell *why* the button won't enable.
- Amount is entered and validated as raw kopecks-as-a-string (`Type="number"`), rather than a UAH amount converted via `Money.FromUah` the way `/admin/shop/products/new`'s price field does — an inconsistent money-entry convention between two sibling admin forms.

## Change log

- **#5180 (review, second pass)** — the *no online rail* panel's BODY still read «Підключіть LiqPay». True while the gate was LiqPay-only; false the moment #5180 widened it to `IsOnline()`, because connecting Monobank then satisfies the very gate whose text sends the studio to configure the acquirer that refused their merchant activation on 2026-09-03. Now names no rail, with its own assertion. **The pattern across all three review findings on this PR: widening a gate silently invalidates every string written when the gate was narrow** — the copy is part of the behaviour, and a rail-neutral surface has to be neutral in its words as well as its links.
- **#5180 (review)** — the CTA read «Сплатити через LiqPay» and the hint promised LiqPay's wallet methods, both rendered unconditionally. Correct while LiqPay was the only rail this page could use; the moment the page could hand off to Monobank, the one studio the change exists for would have been shown the wrong acquirer's name on a button leading somewhere else. CTA is now neutral (matching `BookingPage`'s `Booking.PayNow`, which names no rail on the same pair) and the hint branches. **Caught in review, not by the tests** — they asserted `a[href]` and `form[action]`, which a wrong label passes; the copy now has its own assertion, with the LiqPay branch as its control.
- **#5180** — the submit path was rewired onto the provider-agnostic `GenerateOnlineCheckoutCommand` (#5047), the same one `BookingPage`/`MembershipPurchasePage` already use, and the *no online rail* gate widened to match. Before this the page called `GenerateLiqPayCheckoutHandler` directly and was typed to `LiqPayCheckoutResult`, so it never read the connected rail at all: a Monobank-only studio was either refused by the narrow gate or, had the gate been widened alone, would have filled the whole form and failed on submit. **The gate and the submit path had to move together** — widening one without the other converts a refusal into a dead end one click later, which is why #5175 deliberately left the narrow gate in place and filed this instead.
- **#5175** — added the *no online rail* required state: the page rendered the full form unconditionally for a tenant with only in-person payment configured, which could only fail after «Згенерувати» with a domain error — the same class of defect #5014 fixed on `BookingPage`'s client-facing entry point.
- **#4781** — removed the mandatory Callback URL / Return URL fields, which required a host to know LiqPay's integration URLs to submit the form at all. The page now computes both itself from `NavigationManager.BaseUri`, matching `BookingPage.razor`/`MembershipPurchasePage.razor`.
- **#4758** — removed two fields the owner reported as internal/confusing on a form a studio admin fills by hand: the `10000 = 100.00 грн` kopecks-conversion helper text under the amount field, and the description field entirely. LiqPay's checkout still receives a description (it renders on the payer-facing hosted page) — the page now builds one itself from the order id (`Замовлення {orderId}`) instead of asking the admin to type it.
