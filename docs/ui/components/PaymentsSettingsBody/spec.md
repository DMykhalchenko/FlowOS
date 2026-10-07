# PaymentsSettingsBody — spec

| field | value |
|---|---|
| **Type** | `PaymentsSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/PaymentsSettingsBody.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a (editing surface — settings, no dock) · §6a (`AssistRow`) · §1.3 (line-rows) · §4 (status line) |
| **Page canon** | [`../../pages/settings/spec.md`](../../pages/settings/spec.md) — the «Налаштування платежів» category (`teacher-payments` / `space-payments`, #7064); page-canon §76 (acquiring context, distinct from platform subscription) |
| **Host** | rendered directly by `SettingsPage` as its own category (#7064). It was the «Платіжна система» accordion section of the merged «Білінг» body (#6953, `BillingSettingsBody`) until the owner split them. |
| **Related** | [`../SubscriptionSettingsBody/spec.md`](../SubscriptionSettingsBody/spec.md) (the «Підписка» section — platform billing, the OTHER payment context) · [ADR-0019](../../../adr/0019-payment-connection-belongs-to-a-subject-not-a-tenant.md) (connection belongs to a subject) · [ADR-0020](../../../adr/0020-platform-billing-selects-its-acquirer-by-configuration.md) |
| **Primitives** | status/message lines (§4) · line-rows (§1.3) · `AssistRow` (§6a, the Pro-unlock row) |
| **Issue** | spec written #6953 (this component had no component spec until the merge — F2 of the #6953 UX audit); component itself predates it |
| **Status** | **live.** Spec created by #6953 to close the canon gap the merge audit found (page canon described this surface's contents while the component layer was silent). This documents the component **as built**; it is not a redesign. |

## Purpose

The **acquiring** surface — where a subject configures how it *receives* money: the payment providers it
connects, payout destinations, and (studio-only) the fiscal receipt email. The booking payment-timing and
trial policies left for «Заняття» in #6957 (`SpaceBookingSettingsBody`). This is page-canon §76's acquiring context, distinct from the platform **subscription**
([`../SubscriptionSettingsBody/spec.md`](../SubscriptionSettingsBody/spec.md)) it no longer shares a
category with (#7064 — they were sibling accordion sections of «Білінг» between #6953 and #7064).

## Persona split — `TenantId? Tenant`

The single discriminator. **null = independent teacher / practitioner subject; set = studio / host
subject.** `Subject` resolves Studio(tenant) vs Practitioner(actor); `_isPro` is read per-subject and
defaults FALSE (safe = locked). `UpgradeHref`: null → `/pricing`, set → `/admin/settings/billing/plans`.

**One group is studio-only** (`@if (Tenant is not null)`) and is entirely absent for an independent
teacher:

1. **Billing receipt email (фіскал)** — intro, `FlowLineField` (`billing-contact-email`), **Save**. For a
   practitioner the receipt address is the account's own email (`BillingReceiptEmailResolver`), so no
   separate field.

The **payment-timing** («Час оплати») and **trial** («Пробне заняття») groups were studio-only too, and left
this body in #6957 — see below.

The provider rails below render for **both** personas; only the subject differs.

## Provider rails

Two groups, by channel:

- **In-person terminals** (`!IsOnline`) — **NOT** Pro-gated. One group per provider:
  **PrivatBankTerminal («Термінал»)**, **MonobankTerminal («Термінал by mono»)**. MonobankTerminal shows
  a read-only Terminal-id row (DEC-151; id resolved server-side, #6427).
- **Online** (`IsOnline`) — ONE group behind ONE Pro lock: **Monobank**, **LiqPay**. An
  already-connected online provider renders in full even on Free and its **Disconnect stays enabled**
  (never trap a studio, #4337); the `ProLockedDisconnectFinal` one-way-door note renders in this loop.
  When not Pro and an online provider is not connected, a single **«Розблокувати»** `AssistRow`
  (`Href=UpgradeHref`) stands in for the masked credential fields (absent, not disabled).

Each connected provider row: state line, payout row (masked destination or empty) with add/change editor,
rotate-credential editor, and **Disconnect** (destructive). Not-connected: connect intro + credential
field(s) + **Connect**.

**Credential shapes:** PrivatBankTerminal = clid + signing key (two-part); LiqPay = private key + public
key (secondary `type=text`); MonobankTerminal = single token; Monobank = single. Live-mirror resolution
(`CredentialLive` / `SecondaryLive`) keeps autofill correct (#5568).

## Two destructive patterns — both preserved by the merge

- **Disconnect fires IMMEDIATELY — no confirm dialog** (this body).
- The sibling **subscription cancel** has an inline two-step confirm (`SubscriptionSettingsBody`).

They are deliberately different and the two categories must keep both as-is — do not
"harmonize" one onto the other.

## Error codes (`MapError`)

`pro_required` · `already_connected` · `not_connected` · `credential_required` ·
`liqpay_credential_invalid` · `monobank_terminal_{credential_invalid, token_rejected,
verification_unavailable, none_registered, multiple_registered}` · `payout_destination_invalid` ·
`provider_disconnect_blocked_pending_payments` · generic fallback.

## «час оплати» / «пробне» moved to «Заняття» (#6957)

The payment-timing and trial groups are class policy, not a payment rail, so the ratified tree
(`docs/ui/pages/settings/spec.md` row H11) puts them in «Простір → Заняття» (`space-bookings`). They render
there now — [`../SpaceBookingSettingsBody/spec.md`](../SpaceBookingSettingsBody/spec.md) — with the same
controls, the same clients and the same studio-only gate (no tenant → not rendered). This body keeps the
fiscal receipt-email group, the in-person terminals and the online rails.

## Discrepancies / backlog

- **No mockup** — documented as-built; a mockup for the acquiring surface remains open work, decoupled
  from this spec's creation (the same posture `SecuritySettingsBody` records for its own missing mockup).
