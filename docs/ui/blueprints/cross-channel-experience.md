# Cross-Channel Experience

Trace IDs: TRC-CROSS-CHANNEL-UX-001
Related: #323

---

## ⚠ Reconciliation — 2026-08-10 (#3660)

**The §Deep-Link Patterns table names three routes, and two of them do not exist.** Measured 2026-08-10 against `@page` directives in `src/Web`:

| This blueprint said | What shipped |
|---|---|
| `/sign-in?returnUrl=…` | `/account/sign-in?returnUrl=…` (`RedirectToSignIn.razor`) — the pattern is right, the path is not |
| `/t/{tenantSlug}/…` | **`/s/{Slug}/…`** — and it is the *public/marketing* surface only (`/s/{Slug}`, `/s/{Slug}/classes`, `/s/{Slug}/book/{SlotId}`). The authenticated surface is **not** tenant-slugged: `/me/*`, `/admin/*`, `/practitioner/*` resolve tenant from server-side context |
| `/account/telegram-link` | **No such route.** Linking starts in notification settings (`/me/settings`, `NotificationsSettingsBody`), which issues a short-lived link code carried as the bot's `/start` payload |

Two behaviours below also describe decisions that were not taken:

- **In-chat tenant selection was not built.** «Ask the user to choose tenant context», `/tenant`, and the multi-tenant rows of §Identity Continuity / §Tenant Context Continuity have no shipped counterpart; tenant is resolved server-side from the webhook's bot binding. See the reconciliation banner in `telegram-experience.md`.
- **Telegram is not a notification-and-handoff shell.** Booking and cancellation execute natively in-channel through `TelegramBookingAdapter`; a **Telegram Mini App** also shipped (`TelegramMiniAppEndpoints`) and is not modelled here at all.

**What survives:** everything in this document that is a *rule* rather than a *route* — deep links carry intent and not authorization, payloads are opaque and expire, server-side revalidation before every mutation, the re-authentication list, and the authorization-UX rules. Those are the contract and are unchanged.

## Purpose

Define how FlowOS users move between Web UI and Telegram while preserving identity, tenant context, authorization, and a consistent product experience.

This document defines interaction behavior only. It does not implement authentication, Telegram runtime, deep-link signing, or notification delivery.

## Channel Responsibilities

| Channel | Primary responsibility | Not responsible for |
|---|---|---|
| Public Web | Tenant-branded discovery, SEO-visible content, public schedule browsing, booking entry points. | Long-running chat workflows or private account actions before authentication. |
| Client Web | Account profile, bookings, memberships, payments, rewards, orders, notifications, linked accounts. | Sending push-style reminders where Telegram is available and opted in. |
| Tenant Admin Web | Studio operations, CRM, schedule, classes, attendance, payments, products, orders, analytics, settings, integrations. | High-risk admin changes through Telegram. |
| Platform Admin Web | Cross-tenant support, tenant status, platform billing support, audited administrative actions. | Any Telegram shortcut that bypasses platform-scope audit. |
| Telegram Bot | Short reminders, confirmations, lightweight lookup, notification-to-action entry points, account-linking entry. | Complex configuration, payment management, role changes, tenant settings, privileged admin operations. |

## Channel Selection Guidelines

- Use Web UI when the workflow requires forms, comparison, tables, file/media management, payment details, audit visibility, or privileged authorization.
- Use Telegram when the workflow is short, time-sensitive, conversational, and safe to complete with one or two explicit confirmations.
- Use Telegram as an entry point to Web UI when the user must authenticate, review sensitive data, choose between multiple tenants, or complete a multi-step flow.
- Do not duplicate complex Web screens as Telegram conversations.
- Do not expose tenant-owned data in Telegram until tenant context and user binding are both resolved.
- Use the same product terms, status names, and user-facing error meanings across both channels.

## Identity Continuity

Telegram identity is not a FlowOS account by itself. A Telegram user can act on tenant-owned FlowOS data only after the Telegram identity is linked to a FlowOS user or client record for the active tenant.

| State | UX behavior |
|---|---|
| Telegram user is unknown | Show a tenant-branded linking prompt and open Web account linking. |
| Telegram user is linked to one tenant user | Continue in that tenant context if the requested action is authorized. |
| Telegram user is linked to multiple tenant users | Ask the user to choose tenant context before showing data or actions. |
| FlowOS session is expired | Route to Web sign-in with return URL; Telegram message remains a safe notification shell. |
| Link is revoked | Stop tenant-owned interactions and route to account-linking recovery. |

Identity continuity rules:
- Account linking starts from a tenant-resolved URL or bot command.
- Linking requires Web authentication before binding Telegram identity to FlowOS identity.
- Link confirmation must name the tenant and account display identity in user-safe language.
- Unlinking is available from Web account settings and invalidates future Telegram tenant actions.
- Telegram display names and handles are not trusted identifiers for authorization decisions.

## Tenant Context Continuity

Tenant context is resolved before cross-channel action execution.

| Source | Tenant-context rule |
|---|---|
| Public Web to booking | Tenant is derived from tenant site, route, or selected studio before booking state is created. |
| Client/Admin Web | Active tenant is shown in the shell; tenant switch clears tenant-scoped client cache. |
| Telegram webhook | Tenant is resolved from webhook path token or tenant integration mapping before update dispatch. |
| Telegram deep link | Link payload identifies intended tenant context but server validation decides whether it is usable. |
| Notification action | Notification stores tenant context and action intent; execution revalidates actor, tenant, and permission. |

Continuity rules:
- Tenant-owned data must never be displayed without an active tenant context.
- Cross-channel links must not rely only on client-provided tenant identifiers.
- Suspended, disabled, or unavailable tenants show recovery guidance and do not expose private data.
- Multi-tenant users must confirm or select tenant context before completing Telegram-originated actions.
- Platform-scope routes never inherit tenant context from Telegram.

## Cross-Channel Navigation Flows

| Flow | Expected behavior |
|---|---|
| Telegram reminder to Web booking details | Message shows safe summary, button opens tenant-scoped Web route, Web revalidates auth and permission before details. |
| Telegram booking confirmation | Message shows class/session summary and explicit confirm/cancel buttons; command handler revalidates booking state and tenant before mutation. |
| Telegram payment reminder | Message may show amount/status if permitted; payment action opens Web payment route for authentication and provider handling. |
| Web account settings to Telegram link | Web generates a short-lived linking action; Telegram confirms link only after tenant and authenticated user are bound. |
| Web admin notification preview to Telegram | Admin configures template and audience in Web; Telegram receives localized outbound message through notification pipeline. |
| Telegram unknown or expired action | Bot explains the action is no longer available and offers a Web link to the relevant safe entry point. |

## Deep-Link Patterns

Deep links connect channels but do not grant access.

| Link type | Pattern | Rules |
|---|---|---|
| Web return URL | `/sign-in?returnUrl=...` | Return URL must be local or allowlisted and restored only after authentication. |
| Tenant Web route | `/t/{tenantSlug}/...` or tenant-selected app route | Route resolves tenant from server-side tenant registry, not display slug alone. |
| Telegram start link | `t.me/{bot}?start={payload}` | Payload is opaque, short-lived, and server-validated. |
| Notification action link | Web route or Telegram callback payload | Action intent is revalidated against current state before mutation. |
| Account-link route | `/account/telegram-link` | Requires authenticated Web session and explicit user confirmation. |

Deep-link rules:
- Payloads are opaque references, not raw IDs with business meaning.
- Payloads expire and are single-purpose where practical.
- Links carry action intent, not final authorization.
- Failed links route to a safe recovery page or bot message.
- Sensitive data is not encoded in URLs, callback data, or Telegram messages.

## Authentication and Re-Authentication UX

| Scenario | UX behavior |
|---|---|
| Anonymous Web user opens Telegram-originated protected route | Redirect to sign-in with return URL. |
| Authenticated Web user opens action for another tenant | Show tenant selection or access denied, depending on membership. |
| Telegram user starts an account action without link | Offer account-link flow; do not show private data. |
| Sensitive action requires fresh auth | Web asks for re-authentication before the action is executed. |
| Session expires during cross-channel flow | Preserve safe intent, ask user to sign in again, then revalidate current state. |

Re-authentication is required for:
- account linking or unlinking
- role, permission, or security setting changes
- payment/refund operations
- integration credential or bot configuration changes
- platform support actions

## Authorization UX

- Web navigation and Telegram buttons are based on server-provided authorization state.
- Hidden Telegram buttons are not security; command handlers still enforce policies.
- A user-friendly forbidden message is shown when a previously available action is no longer permitted.
- Privileged actions explain missing permission, tenant state, or ownership scope without exposing internal policy names.
- Platform-role actions are Web-only unless a later security review explicitly allows a narrow Telegram notification entry point.

## Session Expiration and Recovery

| Failure | Recovery behavior |
|---|---|
| Web session expired | Sign-in prompt with safe return URL. |
| Telegram binding missing | Account-link prompt. |
| Tenant disabled or integration disabled | Tenant unavailable message and no private data. |
| Action payload expired | Explain expiration and link to current safe entry point. |
| Permission changed | Access denied message with support/contact option where appropriate. |
| Domain state changed | Show current state and available next actions instead of replaying stale action. |

## Notification-To-Action Rules

- Notification copy is short, tenant-branded, localized, and non-spammy.
- Action buttons use verbs that match the resulting command, such as `Confirm`, `Cancel`, `Pay`, `View`, or `Reschedule`.
- Destructive or financial actions require explicit confirmation and server-side revalidation.
- Notifications include only the minimum safe summary needed to identify the action.
- Repeated reminders respect tenant notification settings and user preferences.
- A notification action must be idempotent or fail with a clear already-completed state.

## Follow-Up Implementation Tasks

- Implement Telegram account-linking Web page and confirmation flow.
- Implement opaque, expiring cross-channel action payloads.
- Implement tenant-aware deep-link resolver and safe return URL validation.
- Implement notification action routing from Telegram callbacks to application commands.
- Implement multi-tenant account selection for Telegram-originated flows.
- Implement cross-channel expired-action and access-denied recovery messages.
- Add security review tests for tenant context, binding, payload expiry, and authorization enforcement.

## References

- `docs/ui/contracts/authentication-authorization.md` - Web authentication, authorization, route guard, and tenant-context UX.
- `docs/architecture/security.md` - security model and sensitive operation categories.
- `docs/architecture/authorization-model.md` - platform, tenant, and ownership scopes.
- `docs/architecture/tenant-strategy.md` - tenant isolation and tenant context rules.
- `docs/architecture/telegram-bot-runtime.md` - Telegram runtime, tenant resolution, and integration boundaries.
