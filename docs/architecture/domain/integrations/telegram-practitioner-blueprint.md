# Telegram Practitioner Channel Blueprint

Trace IDs: TRC-TELEGRAM-PRACTITIONER-001
Parent epic: #453
Related: TRC-INTEGRATIONS-OWNERSHIP-001, TRC-PRACTITIONER-FIRST-001, DEC-063, ADR-0005

---

## Purpose

Define the scenario-level blueprint for the practitioner-owned Telegram channel/group
integration. This blueprint covers the platform-scoped pattern: a practitioner connects
their personal Telegram channel or group to their `PractitionerProfile` and receives
session announcements and booking confirmations via the FlowOS platform bot.

This is distinct from the tenant-scoped studio Telegram bot defined in ADR-0005 and
decided in DEC-063. The two patterns are architecturally separate and must not share
bot instances or credentials.

Implementation Feature issues must not begin until this blueprint is stable.

---

## Actor and scope

| Pattern | Actor | Ownership scope | Connection persists |
|---|---|---|---|
| Practitioner channel | Practitioner | Platform-scoped (`PlatformActorId`) | Across all studios |

The practitioner's Telegram connection is a `PractitionerIntegration` record in
`PlatformDbContext`. It carries `PlatformActorId`, never `TenantId`. It persists when
the practitioner joins or leaves a studio — the channel belongs to the practitioner,
not to any studio they work in.

---

## Identity model

DEC-063 established two separate Telegram bot instances:

| Bot | Scope | Who operates it | Use case |
|---|---|---|---|
| **Platform bot** | Platform-scoped (`PlatformActorId`) | FlowOS (single instance) | Practitioner DMs, practitioner channel announcements, cross-studio alerts |
| **Tenant bots** | Tenant-scoped (`TenantId`) | Per studio (ADR-0005) | Studio broadcast to clients; per-studio `BotToken`; webhook path `/telegram/webhook/{tenantToken}` |

This blueprint covers only the **platform bot** scenario. The two bot types must never
share `BotToken`, webhook endpoints, or message routing logic.

A practitioner may independently be both:
- A subscriber of a studio's tenant bot (as a client of that studio's communications), and
- An operator of their personal channel via the platform bot (as a practitioner).

These are separate identities from Telegram's perspective.

---

## Business use cases

| Actor | Use case |
|---|---|
| Practitioner | Connect their Telegram channel/group to receive session announcements via the platform bot |
| Practitioner | Receive a session announcement in their channel when a session is published |
| Practitioner | Receive a booking confirmation DM when a student books their session |
| Practitioner | Disconnect the Telegram integration at any time |
| Studio admin | No access to the practitioner's Telegram connection or channel |
| Student | No direct interaction with the practitioner's Telegram channel via FlowOS (they may follow the channel independently) |

---

## Sequence: session published → Telegram channel announcement

```mermaid
sequenceDiagram
    actor Practitioner
    participant FlowOS as FlowOS Platform
    participant SchedulingCtx as Scheduling Context
    participant PractitionerIntegrationCtx as PractitionerIntegration Context
    participant PlatformBot as FlowOS Platform Bot (Telegram API)
    participant TelegramChannel as Practitioner Telegram Channel

    note over SchedulingCtx: Session published (practitioner assigned)
    SchedulingCtx-->>FlowOS: SessionPublished(practitionerId, session)
    FlowOS->>PractitionerIntegrationCtx: HandleSessionPublished(practitionerId, session)
    PractitionerIntegrationCtx->>PractitionerIntegrationCtx: look up PractitionerIntegration\n[Connected, provider=Telegram]
    PractitionerIntegrationCtx->>PractitionerIntegrationCtx: resolve channelId from integration record
    PractitionerIntegrationCtx->>PlatformBot: sendMessage(chatId=channelId, text=announcement)
    PlatformBot->>TelegramChannel: deliver announcement message
    TelegramChannel-->>PlatformBot: message_id
    PlatformBot-->>PractitionerIntegrationCtx: ok, message_id
    PractitionerIntegrationCtx-->>FlowOS: PractitionerTelegramAnnouncementSent

    Note over PractitionerIntegrationCtx: Cross-studio: sessions from all of the\npractitioner's active StudioCollaborations\nare announced to the same channel.
```

---

## Sequence: booking confirmed → practitioner DM

```mermaid
sequenceDiagram
    participant BookingCtx as Booking Context
    participant FlowOS as FlowOS Platform
    participant PractitionerIntegrationCtx as PractitionerIntegration Context
    participant PlatformBot as FlowOS Platform Bot (Telegram API)
    participant PractitionerDM as Practitioner Telegram DM

    note over BookingCtx: Booking confirmed (student registered)
    BookingCtx-->>FlowOS: BookingConfirmed(practitionerId, sessionId, studentName)
    FlowOS->>PractitionerIntegrationCtx: HandleBookingConfirmed(practitionerId, booking)
    PractitionerIntegrationCtx->>PractitionerIntegrationCtx: look up PractitionerIntegration\n[Connected, provider=Telegram]
    PractitionerIntegrationCtx->>PractitionerIntegrationCtx: resolve practitionerTelegramUserId\nfrom integration record
    PractitionerIntegrationCtx->>PlatformBot: sendMessage(chatId=practitionerUserId, text=notification)
    PlatformBot->>PractitionerDM: deliver DM to practitioner
    PractitionerDM-->>PlatformBot: message_id
    PlatformBot-->>PractitionerIntegrationCtx: ok
    PractitionerIntegrationCtx-->>FlowOS: PractitionerTelegramDMSent

    Note over PractitionerIntegrationCtx: Student name only (no contact details,\nno payment data) included in the DM.\nStudent's Telegram identity is never\nshared with the practitioner.
```

---

## Cross-studio aggregation

A practitioner working in multiple studios has a single `PractitionerIntegration` record
for the Telegram provider. Session announcements and booking notifications from all active
`StudioCollaborations` are delivered to that single channel connection. There is no
per-studio channel credential; the practitioner owns the connection at the platform level.

The announcement message includes the studio name so the practitioner can distinguish
which studio the session belongs to.

---

## Connect flow

The practitioner connects their Telegram channel via the platform bot using Telegram's
standard bot-to-channel mechanism:

1. Practitioner navigates to Settings → Integrations → Telegram Channel.
2. FlowOS displays a "Connect via Telegram" button and a one-time verification code
   (time-limited, 10-minute TTL).
3. Practitioner adds the FlowOS platform bot as an administrator of their channel/group
   in Telegram, then sends the verification code to the bot via DM.
4. The platform bot receives the code, validates it against the pending connection for the
   practitioner's `PlatformActorId`, and records `channelId` and `practitionerUserId` in
   the `PractitionerIntegration` record.
5. Integration status moves to `Connected`.

The verification code is used once and expires after 10 minutes. Replaying a used or
expired code is rejected.

---

## Connection lifecycle state diagram

```mermaid
stateDiagram-v2
    [*] --> Disconnected : initial state

    Disconnected --> Connecting : InitiateConnect (code issued)
    Connecting --> Connected : VerificationCodeAccepted (channelId stored)
    Connecting --> Failed : CodeExpiredOrInvalid
    Connected --> Active : first message sent successfully
    Active --> Degraded : MessageDeliveryFailed (bot removed from channel / banned)
    Degraded --> Active : ReconnectVerified (bot re-added)
    Degraded --> Disconnected : RevokeAccess
    Connected --> Disconnected : RevokeAccess (user action / GDPR erasure)
    Failed --> Disconnected : Dismiss

    note right of Degraded
        Bot removed from channel or\nTelegram API error — delivery paused.
        FlowOS session and booking state\nunaffected; notifications queued\nor dropped per retry policy.
    end note

    note right of Active
        Active = Connected + at least one\nsuccessful message delivered.
        Status reverts to Degraded on\npersistent delivery failure.
    end note
```

---

## Privacy invariants

- The student's Telegram identity (username, user ID, phone number) is **never** shared
  with the practitioner via FlowOS. Only the student's display name (as stored in the
  booking) appears in the practitioner's DM notification.
- Booking participant details (student contact, payment amount, booking notes) are **never**
  included in channel announcements. Announcements contain only: session title, date/time,
  location, and a link to the session page.
- No studio has any visibility into the existence or content of the practitioner's
  Telegram integration.
- The practitioner's `channelId` and `practitionerUserId` are stored encrypted at rest,
  scoped to `PlatformActorId`. No tenant context can read them.
- GDPR erasure of a practitioner account: `PractitionerIntegration` record is deleted,
  no further messages are sent. The bot is not proactively removed from the channel
  (the practitioner or channel admin must remove it manually).

---

## Consent and revocation model

### Connect flow (summary)

1. Practitioner initiates from Settings → Integrations → Telegram Channel.
2. FlowOS displays what data will be sent to Telegram (session titles, dates, locations;
   booking notification with student first name only) and what will never be sent
   (student contact details, payment data, personal events).
3. Practitioner completes the verification code flow (see Connect flow above).
4. `PractitionerIntegration` moves to `Connected`.

### Revoke flow

1. Practitioner clicks "Disconnect" in Settings → Integrations.
2. FlowOS immediately:
   - Deletes the stored `channelId` and `practitionerUserId` from the database.
   - Cancels any pending notification jobs.
   - Moves integration to `Disconnected`.
3. FlowOS does **not** remove the platform bot from the practitioner's channel
   automatically — the practitioner must remove it from Telegram. FlowOS surfaces
   a reminder: "Remove the FlowOS bot from your channel in Telegram to stop it
   from appearing there."

---

## Error and degraded-state handling

| Failure | Behaviour | Practitioner visibility |
|---|---|---|
| Telegram API 403 (bot kicked from channel) | Move to `Degraded`; stop sending | Settings badge: "Telegram delivery paused — bot removed from channel" |
| Telegram API 429 (rate limited) | Exponential backoff; retry after `retry_after` field | No immediate alert; surfaces if persistent |
| Telegram API 500 / network error | Bounded retry (3 attempts, exponential backoff); then `Degraded` | Settings badge if `Degraded` persists > 1h |
| Verification code expired | Move to `Failed`; show inline error | "Connection failed — try again" |
| GDPR erasure during pending connection | Abort connection; delete pending code | None (erasure is immediate) |

FlowOS session and booking state is **always authoritative** and unaffected by
Telegram delivery state. Telegram notification failure is an observability concern,
not a data-integrity concern.

---

## Adapter boundary rules

Per `integration-guidelines.md` and ADR-0005:

- All Telegram Bot API calls are made from the infrastructure layer adapter only.
  Domain and application layers are agnostic to the Telegram wire format.
- Message content is composed at the adapter boundary using approved field templates;
  the domain never constructs Telegram message text.
- The platform bot token is a platform-level secret stored in encrypted platform
  configuration; it is never per-tenant and never stored in `TenantDbContext`.
- Retry, backoff, and rate-limit management are concerns of the adapter, not the domain.
- The `channelId` and `practitionerUserId` are stored encrypted; no credential
  material enters a domain event or command.

---

## References

- `docs/architecture/domain/integration-ownership-blueprint.md` — ownership model and bounded contexts
- `docs/architecture/integration-guidelines.md` — adapter boundary rules, retry strategy
- `docs/architecture/domain/practitioner-first-blueprint.md` — practitioner-first domain model
- `docs/architecture/security.md` — encrypted credential storage
- `docs/adr/0005-telegram-channel-adapter-architecture.md` — tenant bot architecture (ADR-0005)
- `docs/domain/decision-log.md` — DEC-063 (platform bot vs tenant bot scope decision)
