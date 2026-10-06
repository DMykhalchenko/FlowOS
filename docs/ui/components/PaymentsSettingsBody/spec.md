# PaymentsSettingsBody — spec

| field | value |
|---|---|
| **Type** | `PaymentsSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/PaymentsSettingsBody.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a (editing surface — settings, no dock) · §6a (`AssistRow`) · §1.3 (line-rows) · §4 (status line) |
| **Page canon** | [`../../pages/settings/spec.md`](../../pages/settings/spec.md) — the «Платіжна система» section of «Білінг» (`teacher-billing` / `space-billing`); page-canon §76 (acquiring context, distinct from platform subscription) |
| **Host** | [`../BillingSettingsBody/spec.md`](../BillingSettingsBody/spec.md) — renders this body as the «Платіжна система» accordion section (#6953) |
| **Related** | [`../SubscriptionSettingsBody/spec.md`](../SubscriptionSettingsBody/spec.md) (the «Підписка» section — platform billing, the OTHER payment context) · [ADR-0019](../../../adr/0019-payment-connection-belongs-to-a-subject-not-a-tenant.md) (connection belongs to a subject) · [ADR-0020](../../../adr/0020-platform-billing-selects-its-acquirer-by-configuration.md) |
| **Primitives** | status/message lines (§4) · line-rows (§1.3) · `AssistRow` (§6a, the Pro-unlock row) |
| **Issue** | spec written #6953 (this component had no component spec until the merge — F2 of the #6953 UX audit); component itself predates it |
| **Status** | **live.** Spec created by #6953 to close the canon gap the merge audit found (page canon described this surface's contents while the component layer was silent). This documents the component **as built**; it is not a redesign. |

## Purpose

The **acquiring** surface — where a subject configures how it *receives* money: the payment providers it
connects, payout destinations, and (studio-only) the fiscal receipt email and the booking payment-timing
/ trial policies. This is page-canon §76's acquiring context, distinct from the platform **subscription**
([`../SubscriptionSettingsBody/spec.md`](../SubscriptionSettingsBody/spec.md)) it now shares the «Білінг»
category with as a sibling accordion section (#6953).

## Persona split — `TenantId? Tenant`

The single discriminator. **null = independent teacher / practitioner subject; set = studio / host
subject.** `Subject` resolves Studio(tenant) vs Practitioner(actor); `_isPro` is read per-subject and
defaults FALSE (safe = locked). `UpgradeHref`: null → `/pricing`, set → `/admin/settings/billing/plans`.

**Three groups are studio-only** (`@if (Tenant is not null)`) and are entirely absent for an independent
teacher:

1. **Billing receipt email (фіскал)** — intro, `FlowLineField` (`billing-contact-email`), **Save**. For a
   practitioner the receipt address is the account's own email (`BillingReceiptEmailResolver`), so no
   separate field.
2. **«Час оплати» (payment-timing policy)** — `OptionPicker` (Off · Optional · Required),
   **auto-saves on change** (no explicit Save). *(Interim location — see below.)*
3. **«Пробне заняття» (trial policy)** — `OptionPicker` (Off · Free · Discounted); Discounted reveals a
   price `FlowLineField` (UAH); **Save**, disabled while busy or price invalid. *(Interim location — see
   below.)*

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

They are deliberately different and the merged «Білінг» category must keep both as-is — do not
"harmonize" one onto the other.

## Error codes (`MapError`)

`pro_required` · `already_connected` · `not_connected` · `credential_required` ·
`liqpay_credential_invalid` · `monobank_terminal_{credential_invalid, token_rejected,
verification_unavailable, none_registered, multiple_registered}` · `payout_destination_invalid` ·
`provider_disconnect_blocked_pending_payments` · generic fallback.

## «час оплати» / «пробне» are here only in the interim (#6953 → #6957)

The ratified end-state (`docs/ui/pages/settings/spec.md` row H11) moves the **payment-timing** and
**trial** groups into a «Заняття» (`space-bookings`) category — which does not exist yet (#6957). Per the
spec's interim discipline they stay in this body until #6957 splits them out, so the #6953 merge loses
nothing. See [`../BillingSettingsBody/spec.md`](../BillingSettingsBody/spec.md) → «час оплати / пробне
(interim)» for the handoff. The fiscal receipt-email group stays in «Білінг» permanently.

## Discrepancies / backlog

- **#6957 / #6978** — the час оплати / пробне move; see above.
- **No mockup** — documented as-built; a mockup for the acquiring surface remains open work, decoupled
  from this spec's creation (the same posture `SecuritySettingsBody` records for its own missing mockup).
