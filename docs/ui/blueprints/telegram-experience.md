# Telegram Experience Blueprint

Trace IDs: TRC-TELEGRAM-UX-001
Related: #322

---

## ⚠ Reconciliation — 2026-08-10 (#3660)

The command surface, the template keys, and the linking route below are **not what shipped**. Read this before treating any table as a contract. Measured 2026-08-10 against `ITelegramUpdateHandler` registrations in `TelegramInfrastructureExtensions`, `TelegramTemplateKeys`, and `@page` directives in `src/Web`.

- **Commands.** Shipped: `/start` (with an opaque link payload), `/schedule` — «Мій розклад на сьогодні», the blueprint's `/today` under another name — and `/bookings`. **`/help`, `/tenant` and `/settings` do not exist**, and neither does the primary-menu list below.
- **Booking is native and in-channel, not a Web handoff.** `TelegramCreateBookingHandler` and `TelegramCancelBookingHandler` answer inline-button callbacks (`booking:create:…` / `booking:cancel:…`) and call `CreateBookingCommand` / `CancelBookingCommand` directly (`TelegramBookingAdapter`). §Allowed and Web-Only Actions is broadly right in spirit; the surrounding assumption that Telegram is a thin shell in front of a Web wizard is not.
- **A Telegram Mini App shipped and is absent from this document entirely** — `TelegramMiniAppEndpoints`, `TelegramMiniAppAuthService`, `TelegramJwtService`. It is a third interaction pattern beyond the three in §Interaction Model.
- **There is no in-chat tenant selection.** `/tenant`, the multi-tenant selection prompt, and «Selected tenant is confirmed in chat» were not built; tenant is resolved server-side from the webhook's bot binding. The multi-tenant rows in §Tenant Context describe a decision that has not been made, not a shipped behaviour.
- **The linking flow does not go through a Web account-link route.** `/account/telegram-link` does not exist. Linking starts in **notification settings** (`/me/settings`, `NotificationsSettingsBody`), which issues a short-lived link code carried as the `/start` payload; the binding is activated when the bot resolves it to a client (#2570).
- **The Message Template Contract table is invented, not observed.** The shipped keys are `telegram.command.start.{onboarding_prompt,welcome_back,revoked,linked}`, `telegram.schedule.{upcoming_slots,no_slots}`, `telegram.booking.{confirmed,host_notified,class_full,already_booked,cancelled,cancellation_closed,upcoming_list,no_upcoming,failed}`, `telegram.waitlist.promoted`, `telegram.error.{binding_required,account_not_linked}`. None of `telegram.tenant.selected`, `telegram.error.unknown_command`, `telegram.action.*` or `telegram.notification.generic` exist. Read `TelegramTemplateKeys` — it carries the reason each key exists.

**What survives:** §Interaction Model's confirmation discipline, the authorization rules (Telegram grants no additional access; handle/display name is never an authorization identity), the audit requirements, and the message-safety rules. Those are policy and are still the contract.

## Purpose

Define Telegram as a first-class FlowOS user-facing product surface for short operational workflows, notifications, confirmations, and Web UI handoff.

This blueprint defines UX contracts only. It does not implement Telegram integration, account binding, command handlers, message delivery, or audit persistence.

## Interaction Model

Telegram interactions use three patterns:

| Pattern | Use when | Examples |
|---|---|---|
| Command | User starts or requests a lightweight view. | `/start`, `/help`, `/today`, `/bookings`, `/tenant` |
| Menu or inline button | User chooses from known next actions. | Confirm booking, cancel booking, open Web UI, select tenant. |
| Notification action | FlowOS sends an event-driven prompt with optional action. | Booking reminder, schedule change, payment reminder, admin alert. |

Interaction rules:
- Every private data interaction requires resolved tenant context and linked FlowOS identity.
- Telegram actions use FlowOS application commands and queries where possible.
- Telegram messages are never the source of truth for booking, payment, schedule, membership, or notification state.
- Long, sensitive, or multi-step workflows hand off to Web UI.
- Callback actions revalidate current state, permission, tenant status, and payload expiry before executing.

## Supported Roles

| Role | Telegram UX scope |
|---|---|
| Client | View own upcoming bookings, receive reminders, confirm/cancel where allowed, open Web UI for payments and account details. |
| Instructor | View own teaching schedule, receive schedule changes, open Web UI for attendance and class management. |
| Receptionist | Receive operational alerts where configured, open Web UI for booking/client/payment work. |
| StudioAdmin | Receive tenant/admin alerts, open Web UI for settings, integrations, payments, and reports. |
| StudioOwner | Receive business-critical alerts, open Web UI for high-risk or financial actions. |
| Platform roles | No direct tenant operations through Telegram; Web UI only for platform support and audit-sensitive work. |

Telegram does not grant additional access. Role and ownership scope are enforced by the same authorization model as Web/API clients.

## Onboarding and Account Linking

### `/start`

| State | Response |
|---|---|
| Tenant resolved, user unlinked | Welcome user, name tenant, offer `Link account`. |
| Tenant resolved, user linked | Show active tenant and primary menu. |
| Tenant not resolved | Ask user to open tenant-specific invite/link from Web UI or studio contact. |
| Tenant suspended or Telegram disabled | Show tenant unavailable message; do not expose private data. |

### Linking Flow

1. User opens `/start` or tenant-provided Telegram link.
2. Bot resolves tenant and shows a safe linking prompt.
3. User opens Web account-link route.
4. Web authenticates the FlowOS user.
5. Web displays tenant, account display identity, and Telegram display identity.
6. User confirms linking.
7. Telegram receives success message and shows the tenant menu.

Linking rules:
- Linking requires Web authentication.
- Linking confirmation names tenant and account identity.
- Telegram handle/display name is not used as authorization identity.
- Revoked or stale links return to the linking prompt.
- Unlinking is available from Web account settings.

## Tenant Context

| User state | Telegram behavior |
|---|---|
| One linked tenant | Use it as active tenant and show tenant name in relevant messages. |
| Multiple linked tenants | Require tenant selection before commands that show or mutate tenant-owned data. |
| No linked tenants | Offer linking flow only. |
| Active tenant disabled | Show unavailable message and suppress private data. |
| Tenant integration disabled | Show Telegram unavailable message and stop actions for that tenant. |

Tenant selection UX:
- `/tenant` shows linked tenants by display name.
- Selected tenant is confirmed in chat.
- Tenant selection expires or resets when binding changes.
- Messages that can be forwarded include minimal data and avoid sensitive identifiers.

## Command and Menu Structure

Baseline commands:

| Command | Purpose | Auth required | Tenant required |
|---|---|---|---|
| `/start` | Start onboarding, linking, or tenant menu. | No | Preferred |
| `/help` | Show available commands and support handoff. | No | No |
| `/tenant` | Select or confirm active tenant. | Yes | Multi-tenant users |
| `/today` | Show today's user-relevant schedule. | Yes | Yes |
| `/bookings` | Show own upcoming bookings. | Yes | Yes |
| `/settings` | Open Web UI notification preferences. | Yes | Yes |

Primary menu:
- `Today`
- `Upcoming bookings`
- `Notifications`
- `Select tenant`
- `Open Web UI`
- `Help`

Command rules:
- Unknown commands receive a localized unknown-command message.
- Disabled commands are hidden from menu and rejected server-side.
- Command output is short and action-oriented.
- Lists show only the next few items and link to Web UI for full views.
- Tenant-specific command availability can vary by enabled integration capability.

## Message Template Contract

Template keys follow the shared FlowOS localization resource model.

| State | Template key | Required content |
|---|---|---|
| Welcome | `telegram.command.start.welcome` | Tenant name when resolved, link/account action. |
| Linked success | `telegram.account.link.success` | Tenant name, account display identity, next action. |
| Tenant selected | `telegram.tenant.selected` | Active tenant display name. |
| Unknown command | `telegram.error.unknown_command` | Safe explanation and `/help` hint. |
| Unauthorized | `telegram.error.unauthorized` | Account linking or sign-in handoff. |
| Forbidden | `telegram.error.forbidden` | User-safe permission explanation. |
| Tenant unavailable | `telegram.error.tenant_unavailable` | Tenant unavailable state, no private data. |
| Payload expired | `telegram.error.action_expired` | Expiration explanation and safe next link. |
| Validation error | `telegram.error.validation` | Short reason and available next action. |
| Retryable failure | `telegram.error.retryable` | Retry hint without promising state change. |
| Success | `telegram.action.success` | Completed action and current state. |
| Confirmation | `telegram.action.confirmation` | Action summary, confirm/cancel buttons. |
| Notification | `telegram.notification.generic` | Minimal summary and action buttons where allowed. |

Message rules:
- Use the same product terms as Web UI.
- Keep messages short enough for mobile chat scanning.
- Localize text and inline button labels through shared localization.
- Never include secrets, raw token values, internal permission names, or provider credentials.
- Avoid raw technical IDs in user-facing messages unless they are user-recognizable references.

## Allowed and Web-Only Actions

| Action | Telegram behavior |
|---|---|
| View own upcoming bookings | Allowed after binding, tenant, and ownership checks. |
| View today's own schedule | Allowed for client/instructor roles after authorization. |
| Confirm booking attendance/reminder | Allowed where current booking state permits. |
| Cancel booking | Allowed only when cancellation policy permits and confirmation is accepted. |
| Pay invoice/order | Web UI handoff. A booking the studio's payment-timing policy routes online is answered with the provider's hosted-checkout link in the booking reply itself (#6336, INV-PAY-022); the payment happens on the provider's page, never in chat. |
| Manage payment methods/refunds | Web UI only. |
| Change roles/permissions | Web UI only. |
| Configure tenant settings/integrations | Web UI only. |
| Platform support action | Web UI only. |
| View admin dashboards/reports | Web UI handoff. |

State-changing Telegram actions require confirmation unless the action is explicitly low-risk and reversible.

## Confirmation Patterns

Confirmation messages include:
- tenant display name
- user-safe action summary
- affected booking/session/payment reference where safe
- `Confirm` and `Cancel` buttons
- expiration behavior

Confirmation rules:
- Confirmation payload expires.
- Confirming calls the current application command, not cached message state.
- If state changed, show current state and available next actions.
- Destructive, financial, security, integration, and role-management actions are Web-only or require Web re-authentication.

## Notification Preferences

Telegram notifications are opt-in per tenant and user.

| Preference | Rule |
|---|---|
| Opt-in | User must link account and enable Telegram notifications for the tenant. |
| Opt-out | User can disable Telegram notifications from Web settings or Telegram settings command handoff. |
| Quiet hours | Tenant/user quiet-hours rules suppress or defer non-critical notifications. |
| Critical alerts | Business-critical alerts may bypass quiet hours only if tenant policy allows it. |
| Channel fallback | If Telegram is unavailable, FlowOS may use other configured notification channels. |
| Delivery state | Delivery/read state is informational and not domain truth. |

Notification categories:
- booking reminders
- booking changes
- schedule changes
- membership/payment reminders
- client notification center prompts
- tenant/admin alerts where explicitly enabled

## Authorization and Error States

| State | Telegram response |
|---|---|
| Unauthorized/unlinked | Offer account linking and Web sign-in handoff. |
| Forbidden | Explain access is not available for current role or ownership scope. |
| Expired link/action | Explain expiration and offer current safe entry point. |
| Tenant suspended | Show tenant unavailable message, no private data. |
| Integration disabled | Explain Telegram is disabled for this tenant. |
| Unknown command | Show help and current available commands. |
| Domain validation failure | Show user-safe reason and next available action. |

Errors must not expose internal permission names, raw exception messages, token data, or cross-tenant details.

## Audit Requirements

Audit is required for user-triggered Telegram actions that mutate state or affect notification preferences.

Audit entries include:
- actor FlowOS user/client identifier
- Telegram identity binding reference
- tenant identifier
- command or callback action
- target resource reference where applicable
- before/after state for mutable actions where available
- correlation id and Telegram update id
- outcome and failure reason category

Audit rules:
- Telegram update id supports idempotency and traceability.
- Audit is stored in FlowOS audit infrastructure, not Telegram message history.
- Privileged actions that require Web UI must use Web audit requirements.

## Follow-Up Implementation Tasks

- Implement Telegram UX template catalog and localization keys.
- Implement `/start`, `/help`, `/tenant`, `/today`, `/bookings`, and `/settings` command handlers.
- Implement account-linking UX with Web confirmation.
- Implement tenant selection and multi-tenant active context handling.
- Implement confirmation payload generation, expiry, and callback validation.
- Implement Telegram notification preference opt-in/opt-out and quiet-hours handling.
- Implement audit capture for Telegram-triggered actions.
- Add security and tenant-isolation tests for command handling and callback execution.

## References

- `docs/ui/blueprints/cross-channel-experience.md` - Web/Telegram channel handoff, deep links, identity continuity, and recovery behavior.
- `docs/ui/contracts/authentication-authorization.md` - Web authentication and route guard UX.
- `docs/ui/design-policy.md` - product language and message standards.
- `docs/architecture/telegram-bot-runtime.md` - Telegram runtime and application boundary rules.
- `docs/architecture/authorization-model.md` - roles, scopes, permissions, and audit-sensitive actions.
- `docs/architecture/tenant-strategy.md` - tenant context and isolation rules.
