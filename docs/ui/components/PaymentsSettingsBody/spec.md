# PaymentsSettingsBody — spec

| field | value |
|---|---|
| **Type** | `PaymentsSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/PaymentsSettingsBody.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §4a (editing surface — settings, no dock) · §6a (`AssistRow`) · §1.3 (line-rows) · §4 (status line) |
| **Page canon** | [`../../pages/settings/spec.md`](../../pages/settings/spec.md) — the «Налаштування платежів» category (`teacher-payments` / `space-payments`, #7064); page-canon §76 (acquiring context, distinct from platform subscription) |
| **Host** | rendered directly by `SettingsPage` as its own category (#7064). It was the «Платіжна система» accordion section of the merged «Білінг» body (#6953, `BillingSettingsBody`) until the owner split them. |
| **Related** | [`../SubscriptionSettingsBody/spec.md`](../SubscriptionSettingsBody/spec.md) (the «Підписка» section — platform billing, the OTHER payment context) · [ADR-0019](../../../adr/0019-payment-connection-belongs-to-a-subject-not-a-tenant.md) (connection belongs to a subject) · [ADR-0020](../../../adr/0020-platform-billing-selects-its-acquirer-by-configuration.md) |
| **Board** | `canvas/PayProviders.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Primitives** | status/message lines (§4) · line-rows (§1.3) · `AssistRow` (§6a, the Pro-unlock row) · `FlowAccordion` (§4a, the paid zone) |
| **Issue** | spec written #6953 (this component had no component spec until the merge — F2 of the #6953 UX audit); component itself predates it |
| **Status** | **live.** Spec created by #6953 to close the canon gap the merge audit found. #7064 restructures it into a free block + a paid accordion and applies §5b (see *Structure*); the credential, payout and error behaviour below is unchanged. |

## Purpose

The **acquiring** surface — where a subject configures how it *receives* money: the payment providers it
connects, payout destinations, and (studio-only) the fiscal receipt email. The booking payment-timing and
trial policies left for «Заняття» in #6957 (`SpaceBookingSettingsBody`). This is page-canon §76's acquiring context, distinct from the platform **subscription**
([`../SubscriptionSettingsBody/spec.md`](../SubscriptionSettingsBody/spec.md)) it no longer shares a
category with (#7064 — they were sibling accordion sections of «Білінг» between #6953 and #7064).

## Persona split — `TenantId? Tenant`

The single discriminator. **null = independent teacher / practitioner subject; set = studio / host
subject.** `Subject` resolves Studio(tenant) vs Practitioner(actor); `_isPro` is read per-subject and
defaults FALSE (safe = locked). `UpgradeHref`: null → `/practitioner/settings/billing/plans` (the teacher's own plans page, #11976), set → `/admin/settings/billing/plans`.

**One group is studio-only** (`@if (Tenant is not null)`) and is entirely absent for an independent
teacher:

1. **Billing receipt email (фіскал)** — intro, `FlowLineField` (`billing-contact-email`), **Save**. For a
   practitioner the receipt address is the account's own email (`BillingReceiptEmailResolver`), so no
   separate field.

The **payment-timing** («Час оплати») and **trial** («Пробне заняття») groups were studio-only too, and left
this body in #6957 — see below.

The provider rails below render for **both** personas; only the subject differs.

## Structure — a free block and a paid accordion (#7064)

Two zones, in this order, and the order is the product's own pricing line:

1. **Free block** — on screen, never gated, never collapsible: **«Фіскальні чеки»** (studio only) and the
   **in-person terminals** (PrivatBank, monobank). A card handed over at the desk is the free plan's defining
   capability (#4337), so nothing about it sits behind a toggle or a lock.
2. **Paid accordion «Онлайн-оплати»** — one `FlowAccordion`, **default open**: collapsing it by default would
   hide the one place a free studio learns online payment exists (the same discoverability argument the retired
   «Білінг» body made, #6953). Inside it, exactly what the online-rails section held: the connected providers in
   full, then the single «Розблокувати Pro» `AssistRow` while any online provider is not connected and the
   subject is not on Pro. The accordion's label **replaces** the group heading — a heading under an accordion
   label of the same words is the repeated label §5b rule 1 forbids.

   **With `Release.Platform.ProLimits` on (D52-X66, D52-X66a, #12216 layer 2c; boards `PayProvidersLimit`,
   `PayProvidersLimit80`, `PayProvidersLimitReached`)** connecting an online provider is free, so the lock and the
   one-way-door warning are gone and every online provider can be connected. Pro lifts a limit, it does not open a
   rail. For a subject without Pro:
   - the accordion's aside reads the month's online payments, «N з 20 цього місяця · без Pro»;
   - from 80 % of the limit, one amber card «Використано N з 20 онлайн-оплат цього місяця» with a bar, what happens
     after the limit and until which day, «Спробувати Pro безкоштовно» and «Тариф ›»;
   - at the limit, the card «Ліміт онлайн-оплат цього місяця вичерпано» says until which day students pay on site,
     that already published classes with prepayment keep taking payment, and that new ones need Pro;
     «Спробувати Pro безкоштовно» is its filled key. The 80 % card says the same about published classes (D52-X66d (3));
   - payments that went through past the limit — a payer with no way to pay on site is never refused (D52-X66b (2)) —
     are counted: the aside stops at the limit and says by how many, «20 з 20 · понад ліміт: 3 · без Pro»
     (board `PayProvidersLimitReached`). At exactly the limit, with nothing past it, the aside keeps «N з 20 цього місяця»;
     the board draws no such state, so that is the reading of it, not a drawn one.

   A teacher's NEW class that can only be paid online (`PaymentTiming.Prepay`, a class she owns herself) is not created once
   the limit is reached: `INewPrepayClassGate` (answered by Payments, asked by the create, series and edit-to-prepay
   handlers of Scheduling) refuses it with `platform.quota_exceeded.prepay_class`; a published prepay class is saved as it is.
   A studio's class takes the studio's own policy, which the gate does not read. The wizard shows the refusal as an ordinary
   save error: a locked «Передоплата» segment with the explanation and «Спробувати Pro» has no board yet.

   Both keys of both cards lead to the plan page (`UpgradeHref`): the trial starts only by the choice made there
   (D52-X66b item 1). A subject with Pro sees no counter and no card. The day is the first of the next month in the
   owner's zone (`OnlinePaymentQuotaReading.ResetsOn`).

**§5b applied.** The small-text blocks go: the receipt-email intro, the online-rails intro and the per-provider
«connect intro» paragraphs (`BillingEmailIntro`, `OnlineIntro`, `ConnectIntro*`) are removed — the control is its
own explanation (rule 2). Not removed, on purpose: `ProLockedDisconnectFinal`. It is not a help caption — it is
the one-way-door warning (#4337) that has to be read **before** the click, and the spec's «two destructive
patterns» rule keeps it. What is lost with the connect intros is the pointer to where a provider's token lives;
that belongs in the provider's own docs, not as a paragraph on every disconnected rail (flagged for the owner).

**Open question (not decided here):** the issue text lists «підписувач» (the signer) in the free block. The signer
identity and the КЕП signing requests are the platform-subscription's documents and live in
[`SubscriptionSettingsBody`](../SubscriptionSettingsBody/spec.md) (page-canon §76 keeps acquiring and platform billing
apart), so this slice leaves them there. Moving them is a separate, owner-confirmed decision.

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

**LiqPay test mode (#10997, board `PayProvidersTestMode`):** a connected LiqPay shows «Тестовий режим —
платежі не проводяться» under the provider's name, and nothing in live mode. Test mode means: the stored
public key starts with `sandbox_`, or LiqPay has answered with the status `sandbox` for this connection (a
cabinet switched to test mode keeps its ordinary keys); a later `success`, a key change or a disconnect
clears the latter.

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

- Mockup exists since #7064 (`mockup.html`). It shows the three states that change shape: studio on the free plan, studio on Pro with one online provider connected, independent teacher (no fiscal group).
