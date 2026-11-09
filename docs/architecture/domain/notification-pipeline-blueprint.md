# Notification Event Pipeline and Delivery Orchestration Backend Blueprint

Trace ID: TRC-NOTIFICATION-PIPELINE-001
Parent epic: #370, feature #373

## Purpose

Define the notification backend as an event-driven capability that consumes domain events and delivers messages across Web, Email, Telegram, Mobile Push, and future channels.

Notifications are a consequence of business facts. The Notifications context must never become a source of truth for business state.

---

## Ubiquitous Language

| Term | Definition |
|------|-----------|
| Notification | A business-triggered intent to communicate a fact to one or more recipients. |
| Message | A channel-specific rendered payload ready for delivery. |
| Template | A reusable content pattern with named placeholders for a specific notification type and locale. |
| Channel | A delivery medium (Email, Telegram, Push, SMS). |
| Recipient | A target identity resolved to one or more channel-specific contact endpoints. |
| DeliveryAttempt | A single send attempt for a message to a channel endpoint, with outcome. |
| NotificationPreference | A recipient's opt-in/opt-out state per notification type and channel. |
| TenantChannelConfig | Tenant-level channel availability and credentials. |
| Quiet Hours | A tenant-level or recipient-level time window during which non-urgent notifications are deferred. |
| Idempotency Key | A business-scoped key that prevents duplicate notification delivery for the same event. |

---

## 1. Bounded Contexts

| Context | Role |
|---------|------|
| Notifications | Owns notification lifecycle: creation, template rendering, delivery orchestration, retry, audit. |
| Integrations | Owns channel adapters (Telegram bot, Email provider, Push provider). Channel adapters are not domain owners. |

All other contexts (Booking, Scheduling, Memberships, Gamification, etc.) are producers of domain events that Notifications consumes. They must not call the Notifications context directly.

---

## 2. Architecture Rules

- Notifications are triggered exclusively by domain events. No direct command-based notification creation from application services in other contexts.
- Template rendering is separate from business decisions. The business event carries data; the template decides presentation.
- Localization is applied at notification composition time, not in domain logic.
- Each notification is deduplicated by `(TenantId, EventType, EntityId, RecipientId, TemplateKey)` as the idempotency key.
- Delivery outcomes are tracked per attempt. Failures drive retry logic.
- Delivery state does not feed back to the originating context. `BookingCreated` does not depend on notification delivery success.

---

## 3. Business Workflows

### 3.1 Notification Created from Domain Event

Trigger: Domain event published (e.g. `BookingCreated`, `WaitlistPromoted`).

Actors: System (event consumer).

Preconditions:
- Notification subscription exists for the event type.
- Recipient resolution is possible.

Happy path:
1. Event is received by Notifications context.
2. Notification record is created with `Pending` state.
3. Recipients are resolved (client, admin, instructor — per subscription config).
4. Recipient channel preferences are evaluated.
5. Tenant channel configuration is checked.
6. Quiet-hours policy is checked; delivery deferred if applicable.
7. Template is selected and rendered per locale.
8. Message is enqueued per channel per recipient.
9. `NotificationCreated` event is raised internally.

Failure cases:
- `notification.no_subscription` — no subscription matches event type.
- `notification.recipient_not_resolved` — recipient identity cannot be resolved to a contact.
- `notification.channel_not_configured` — tenant has not configured the required channel.
- `notification.template_not_found` — no template for event type and locale.

State changes:
- `Notification: (none) -> Pending`

---

### 3.2 Message Delivery

Trigger: Message is dequeued for delivery.

Happy path:
1. DeliveryAttempt is created.
2. Channel adapter sends the message.
3. Delivery outcome is recorded.
4. Notification moves to `Delivered` if all channel messages succeed.

Alternative paths:
- Transient failure: retry with bounded exponential backoff (max 3 attempts by default; configurable per tenant).
- Permanent failure: notification moves to `Failed`; failure is logged and audited.

Failure cases:
- `notification.delivery_failed_transient` — temporary channel error; retry scheduled.
- `notification.delivery_failed_permanent` — channel rejected delivery; no further retries.
- `notification.idempotency_duplicate` — delivery attempted for already-delivered notification key.

State changes:
- `Notification: Pending -> Delivering -> Delivered | Failed`
- `DeliveryAttempt: (none) -> Succeeded | Failed`

---

### 3.3 Notification Preference Update

Trigger: Client updates channel opt-in/opt-out in profile.

Actors: Client.

Happy path:
1. Preference record is created or updated.
2. `NotificationPreferenceUpdated` event is raised.
3. Future notifications for that type/channel combination respect the new preference.

Failure cases:
- `notification.preference_update_denied` — tenant does not allow disabling a mandatory notification type.

---

## 4. Aggregate Roots

### Notification (Notifications context)

Invariants:
- Idempotency key is unique per tenant.
- Delivery cannot be attempted after permanent failure without explicit requeue.

Key behaviors:
- `Create(tenantId, eventType, recipientId, templateKey, data)`
- `MarkDelivering()`
- `MarkDelivered()`
- `MarkFailed(reason)`
- `ScheduleRetry(attemptNumber, nextAttemptAt)`

### NotificationPreference (Notifications context)

Invariants:
- Mandatory notification types cannot be opted out unless tenant policy explicitly allows.

Key behaviors:
- `SetPreference(notificationType, channel, isEnabled)`

---

## 5. Event Subscriptions

The following domain events from other contexts trigger notification creation:

| Domain Event | Source Context | Default Notification Types |
|-------------|---------------|---------------------------|
| `BookingCreated` | Booking | Booking confirmation to client. |
| `BookingCancelled` | Booking | Cancellation notice to client. |
| `WaitlistPromoted` | Booking | Waitlist promotion notice to client. |
| `ScheduleSlotCancelled` | Scheduling | Class cancellation notice to affected clients. |
| `AttendanceMarked` | Attendance | Class recap / follow-up (optional, tenant-configurable). |
| `MembershipExpiringIn3Days` | Memberships | Pre-expiry reminder to client. |
| `PaymentSucceeded` | Payments | Payment receipt to client. |
| `PaymentFailed` | Payments | Payment failure alert to client. |
| `RewardGranted` | Gamification | Reward notification to client. |
| `AchievementUnlocked` | Gamification | Achievement notification to client. |

This list is extensible. New subscriptions are registered in the Notifications context without modifying source contexts.

---

## 6. Commands

| Command | Description |
|---------|-------------|
| `SetNotificationPreferenceCommand` | Update a recipient's opt-in/opt-out state. |
| `RequeueFailedNotificationCommand` | Manually requeue a permanently failed notification (admin). |
| `UpdateTenantChannelConfigCommand` | Update tenant-level channel credentials and availability. |
| `UpdateNotificationTemplateCommand` | Update a template for a notification type and locale (admin). |

---

## 7. Queries

| Query | Description |
|-------|-------------|
| `GetNotificationCenterQuery` | Recent notifications for a recipient (notification center read model). |
| `GetDeliveryAuditQuery` | Delivery attempts and outcomes for a notification (admin/support). |
| `GetNotificationPreferencesQuery` | Current preferences for a recipient. |
| `GetTenantChannelConfigQuery` | Channel configuration for a tenant (admin). |

---

## 8. Typed Errors

| Key | Meaning |
|-----|---------|
| `notification.no_subscription` | No subscription registered for this event type. |
| `notification.recipient_not_resolved` | Recipient identity cannot be mapped to a contact endpoint. |
| `notification.channel_not_configured` | Tenant has not configured this channel. |
| `notification.template_not_found` | No template exists for event type and locale. |
| `notification.delivery_failed_transient` | Temporary delivery error; retry scheduled. |
| `notification.delivery_failed_permanent` | Permanent delivery failure; no further retries. |
| `notification.idempotency_duplicate` | Notification already delivered for this idempotency key. |
| `notification.preference_update_denied` | Mandatory notification type cannot be disabled by this tenant policy. |

---

## 9. Tenant Rules

- Every `Notification`, `NotificationPreference`, and `TenantChannelConfig` is tenant-owned with `TenantId`.
- Notification queries are always tenant-scoped.
- Tenant channel configuration is isolated: tenant A's Telegram bot cannot send on behalf of tenant B.
- Quiet-hours policy is tenant-configurable; recipient preference overrides tenant default.
- Tenant defaults (`TenantNotificationDefaults`, keyed by `TenantId`) set the baseline a recipient inherits when they have no preference of their own (#2863). The inheritance is: recipient's explicit preference → tenant default → taxonomy default. The taxonomy rules are non-overridable at the tenant layer — Transactional stays always-on and Marketing stays opt-in — so the one axis a studio controls is whether Operational is on by default. Default channels (#2895) and default quiet-hours (#2896) are the remaining axes.
- Audit logs are tenant-scoped and access-controlled.

---

## 10. Retry and Idempotency Rules

- Maximum retry attempts: 3 (default; configurable per tenant).
- Retry delay: exponential backoff starting at 30 seconds.
- Idempotency key: `SHA256(TenantId + EventType + EntityId + RecipientId + TemplateKey)`.
- Duplicate delivery is detected at enqueue time using the idempotency key.
- After 3 failed attempts, notification moves to `Failed` state; no automatic further retries.
- Admin can manually requeue via `RequeueFailedNotificationCommand`.

---

## 11. Channel Adapters

Channel adapters live in the Integrations context. They implement a `INotificationChannelAdapter` contract owned by Notifications.

| Channel | Adapter Location | Notes |
|---------|-----------------|-------|
| Email | Integrations.Email | SMTP or transactional provider (SendGrid, Mailgun). |
| Telegram | Integrations.Telegram | Bot API. Tenant-specific bot token. |
| Push | Integrations.Push | FCM/APNs. Future. |
| SMS/Viber | Integrations.SMS | Future. |

Adapters must:
- Accept a rendered `Message` value object.
- Return a delivery outcome (success/failure with reason).
- Not contain business logic.
- Be replaceable without changing the Notifications domain.

---

## 11a. Required Content Contract (#5599)

Every Transactional notification **body** (never the subject line, which stays generic and static — see
below) must be able to answer three questions without the recipient leaving the message: **what happened**
(the concrete thing — class name, amount, request — never a generic restatement of the subject), **what to
do next** (a deep link to the exact screen that completes or reviews it, stored as
`NotificationParameterKeys.TargetRoute` and resolved by `NotificationTarget`), and, where delivery could
plausibly be doubted, **where it landed** (the literal address for a channel that has one, e.g. email; the
channel's own name otherwise, e.g. Telegram). These are template *parameters*, resolved at request time from
the aggregate the event names — never invented in the static fallback text.

The **subject line is out of scope for this contract, deliberately**: every existing template
(`booking.host_notified`, `booking.confirmed`, …) keeps one static, parameter-free `Email.<key>.Subject`
resx entry with no `.Subject.Templated` counterpart — substituting a placeholder into it would either leak
`{ClassName}` verbatim when the parameter is missing (the raw-placeholder failure this whole contract
exists to prevent) or require a second complete degrade path alongside the Body's. A generic subject
("Your booking is confirmed") opened by a Templated body naming the specifics is the accepted shape, not a
gap to close.

Degrade rule (already the code's shape, stated here for completeness): a template with declared
`RequiredParameters` (`EmailTemplateResolver`) renders its `.Body.Templated` resx entry only when every
parameter is present; any missing parameter degrades the whole body to the parameter-free `.Body` entry —
never a partially-filled string, never a raw `{Placeholder}` reaching a reader. A template with no declared
required parameters is exempt from this contract only when its subject is already self-evident from
context (e.g. a plain read receipt with nothing to link to). `TargetRoute` is never substituted into body
text — it is consumed directly by `NotificationTarget.Resolve` — so it never appears in
`RequiredParameters`.

**«Де» of a class (D52-P8, owner 09.11 22:09).** `Where` is the one text for every channel — `ClassWhereLine`: for an in-person class
«hall · the space's address · its «Уточнення»» («Зал 1 · вул. Сагайдачного, 12, Київ · 2 поверх»; a part that is empty is not added), for a class with
no hall «онлайн». It is carried by `booking.confirmed` (required there, as above) and by the reminder before the class (`booking.reminder.upcoming`, 24 h and
2 h) — where it is **not** a required parameter: the email has a second templated variant (`Email.booking.reminder.upcoming.Body.TemplatedWhere`) used only when the
request carries `Where`, so a class whose place did not resolve is still reminded of exactly as before. The Telegram texts of both carry it the same way (`telegram.booking.confirmed`,
`telegram.booking.reminder.upcoming` — the latter did not exist before and a reminder requested on Telegram was refused as «No Telegram template registered»). `booking.participant_cancelled`
keeps the hall name only: nobody goes to a cancelled class.

---

## 12. Read Models and Projections

| Read Model | Source | Purpose |
|-----------|--------|---------|
| `NotificationCenterReadModel` | `Notification` | Recent notifications for a recipient in the Web/Mobile notification center. |
| `DeliveryAuditReadModel` | `DeliveryAttempt` | Admin/support delivery trace. |
| `NotificationPreferenceSummaryReadModel` | `NotificationPreference` | Client-facing preference display. |

---

## 13. Audit Requirements

Audit records must be produced for:
- Notification created (event source, tenant, recipient, template, timestamp).
- Each delivery attempt (channel, outcome, error if any, timestamp).
- Preference changes (actor, old/new value, timestamp).
- Manual requeue operations (actor, reason, timestamp).

Audit trail is append-only and tenant-scoped.

---

## 14. Persistence Impact

- `Notifications` table: `Id`, `TenantId`, `EventType`, `EntityId`, `RecipientId`, `TemplateKey`, `State`, `IdempotencyKey`, `CreatedAt`, `DeliveredAt?`, `FailedAt?`.
- `DeliveryAttempts` table: `Id`, `NotificationId`, `TenantId`, `Channel`, `Outcome`, `ErrorReason?`, `AttemptedAt`, `NextRetryAt?`.
- `NotificationPreferences` table: `Id`, `TenantId`, `RecipientId`, `NotificationType`, `Channel`, `IsEnabled`.
- `TenantChannelConfigs` table: `Id`, `TenantId`, `Channel`, `ConfigJson`, `IsEnabled`.
- `NotificationCenterProjection`: denormalized, recipient-partitioned, tenant-scoped.

---

## 15. Test Focus

- Idempotency: same event delivered twice produces one notification, one delivery attempt.
- Retry: transient failure triggers retry; permanent failure moves to `Failed` after max attempts.
- Tenant isolation: notification queries and delivery operations are scoped to the requesting tenant.
- Preference enforcement: opted-out recipient does not receive notifications for that type/channel.
- Mandatory notification enforcement: mandatory types cannot be silenced by preference update.
- Template resolution: missing template for locale falls back gracefully or fails with typed error.
- Quiet hours: delivery is deferred when quiet-hours policy is active.

---

## References

- [Notification Architecture Overview](../notification-architecture.md)
- [Domain Design Process](../domain-design-process.md)
- [Bounded Contexts](../../domain/bounded-contexts.md)
- [UX Backend Readiness Checklist](../ux-backend-readiness-checklist.md)
- [Scheduling Booking Blueprint](scheduling-booking-blueprint.md)
