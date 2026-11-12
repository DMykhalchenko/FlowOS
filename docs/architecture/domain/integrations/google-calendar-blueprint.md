# Google Calendar Integration Blueprint

Trace IDs: TRC-GOOGLE-CALENDAR-001

> **Being superseded:** [`google-integration-v2.md`](../../google-integration-v2.md) (TRC-GOOGLE-INTEGRATIONS-002) rebuilds this around import and the person's own calendar. Once its PR is approved by the owner, v2 wins where the two disagree.
Parent epic: #453
Related: TRC-INTEGRATIONS-OWNERSHIP-001, TRC-PRACTITIONER-FIRST-001

---

## Purpose

Define the scenario-level blueprint for Google Calendar integration covering two
distinct ownership patterns. This blueprint specialises the adapter boundary rules
from `integration-guidelines.md` and the ownership model from
`integration-ownership-blueprint.md` for the Google Calendar provider.

Implementation Feature issues must not begin until this blueprint is stable.

---

## Patterns in scope

| Pattern | Actor | Ownership scope | Connection persists |
|---|---|---|---|
| A — Studio shared calendar | Studio admin | Tenant-scoped (`TenantId`) | In the studio |
| B — Practitioner personal calendar | Practitioner | Platform-scoped (`PlatformActorId`) | Across all studios |

These two patterns use the same external API (Google Calendar v3) but are
architecturally distinct aggregates with separate credentials, sync jobs, and
data scopes. They must never share tokens or read each other's event data.

---

## OAuth Scopes

Scopes are requested incrementally — only when the actor enables the feature
that requires them, never bundled at sign-in.

| Pattern | Scope | Justification | What is never requested |
|---|---|---|---|
| A — Studio calendar | `https://www.googleapis.com/auth/calendar` (read/write) | Write required: FlowOS creates/updates/deletes studio session events on the shared calendar | User's personal events; contacts; Drive |
| B — Practitioner calendar | `https://www.googleapis.com/auth/calendar.events` (read/write on events) | Write required: publish practitioner sessions; read required: detect busy blocks for conflict detection | Calendar list management; sharing settings; other users' events |

`calendar.events` is preferred over the full `calendar` scope for Pattern B
because it limits access to event data only, not calendar metadata or settings.

---

## Pattern A — Studio shared calendar

### Business use cases

| Actor | Use case |
|---|---|
| Studio admin | Connect a shared Google Calendar so studio sessions appear there |
| Studio admin | Disconnect or reconnect the calendar |
| Practitioner | View their studio sessions in the shared calendar (read-only, via Google) |
| Student | No direct interaction; sessions may appear publicly if studio configures sharing |

### Sequence: schedule slot created → calendar event created

Shipped as of #4397's tree (#4407–#4412): the outbox — not a direct handler call — is what
connects Scheduling to Integrations; `ScheduleCreatedGoogleCalendarSyncHandler` is an
`IOutboxEventHandler` living in `src/Web/FlowOS.Web/Integrations/`, dispatched by the drain
worker after the creating transaction has committed.

```mermaid
sequenceDiagram
    actor StudioAdmin
    participant SchedulingCtx as Scheduling Context
    participant Outbox as Outbox Drain Worker
    participant IntegrationsCtx as Integrations Context
    participant GoogleCalendar as Google Calendar API

    note over SchedulingCtx: ScheduleSlot created (Title, StartUtc, EndUtc, Location)
    SchedulingCtx-->>Outbox: ScheduleCreated event (drained post-commit)
    Outbox->>IntegrationsCtx: ScheduleCreatedGoogleCalendarSyncHandler
    IntegrationsCtx->>IntegrationsCtx: look up TenantIntegration [IsEnabled, Status=Active|Degraded, provider=Google, capability=CalendarSync]
    IntegrationsCtx->>IntegrationsCtx: SyncSessionToCalendarCommand — find/create TenantCalendarSyncRecord [Pending]
    IntegrationsCtx->>GoogleCalendar: events.insert (title, start, end, location)
    GoogleCalendar-->>IntegrationsCtx: event.id
    IntegrationsCtx->>IntegrationsCtx: TenantCalendarSyncRecord.MarkSynced(googleEventId) [Synced]
```

No connection ("no-op, not an error" — most tenants have no calendar sync configured) and a
provider failure ("`TenantCalendarSyncRecord.MarkFailed`, record left `Failed`") both return
without throwing back into the outbox drain; the handler never fails the session-creation flow
that already committed.

### Sequence: schedule slot cancelled → calendar event deleted

```mermaid
sequenceDiagram
    participant SchedulingCtx as Scheduling Context
    participant Outbox as Outbox Drain Worker
    participant IntegrationsCtx as Integrations Context
    participant GoogleCalendar as Google Calendar API

    SchedulingCtx-->>Outbox: ClassCancelled(tenantId, slotId) event (drained post-commit)
    Outbox->>IntegrationsCtx: ClassCancelledGoogleCalendarSyncHandler
    IntegrationsCtx->>IntegrationsCtx: find TenantCalendarSyncRecord; resolve stored GoogleEventId
    IntegrationsCtx->>GoogleCalendar: events.delete(googleEventId)
    GoogleCalendar-->>IntegrationsCtx: 204 No Content (404/410 also treated as success)
    IntegrationsCtx->>IntegrationsCtx: TenantCalendarSyncRecord.MarkDeleted() [Deleted]
```

No `TenantCalendarSyncRecord` for the slot (never synced) is a no-op — nothing to remove.

### Invariants (Pattern A)

- Studio calendar tokens are scoped to `TenantId`; never shared with practitioners.
- Session data written to Google Calendar is limited to: title, start time, end time,
  location, public description. Booking details (student names, payment) are never written.
- If the `TenantIntegration` is `Degraded`, schedule-slot creation still succeeds
  in FlowOS; the calendar sync is retried asynchronously (`IsEnabled` stays `true`
  throughout `Degraded`).
- Deleting the `TenantIntegration` revokes the token with Google and removes all
  stored `GoogleEventId` references (via the tenant's `TenantCalendarSyncRecord`s);
  it does not delete events from Google Calendar (those remain under the studio's
  control).

---

## Pattern B — Practitioner personal calendar

### Business use cases

| Actor | Use case |
|---|---|
| Practitioner | Connect their personal Google Calendar to FlowOS |
| Practitioner | Have FlowOS sessions automatically appear in their personal calendar |
| Practitioner | Have personal calendar busy blocks reflected as FlowOS unavailability |
| Practitioner | Disconnect the integration at any time (data preserved in FlowOS) |
| Studio admin | No access to practitioner's calendar connection or personal events |
| Student | No interaction with practitioner's personal calendar data |

### Sequence: schedule slot created → practitioner calendar event created

Not yet implemented — `PractitionerIntegration` does not exist in code (see
`integration-ownership-blueprint.md`'s Pattern B section). The event name below is
updated to the Scheduling module's actual event (`ScheduleCreated`, shipped for
Pattern A by #4409) so this plan stays consistent with the rest of the module once
Pattern B is built; everything else in this sequence remains a design intent, not a
shipped model.

```mermaid
sequenceDiagram
    actor Practitioner
    participant FlowOS as FlowOS Platform
    participant SchedulingCtx as Scheduling Context
    participant PractitionerIntegrationCtx as PractitionerIntegration Context
    participant GoogleCalendar as Google Calendar API

    note over SchedulingCtx: ScheduleSlot created (practitioner assigned)
    SchedulingCtx-->>FlowOS: ScheduleCreated(practitionerId, session)
    FlowOS->>PractitionerIntegrationCtx: HandleScheduleCreated(practitionerId, session)
    PractitionerIntegrationCtx->>PractitionerIntegrationCtx: look up PractitionerIntegration\n[Connected, provider=GoogleCalendar]
    PractitionerIntegrationCtx->>GoogleCalendar: events.insert (title, start, end)
    GoogleCalendar-->>PractitionerIntegrationCtx: event.id
    PractitionerIntegrationCtx->>PractitionerIntegrationCtx: store GoogleEventId on session projection (by practitionerId)
    PractitionerIntegrationCtx-->>FlowOS: PractitionerCalendarSyncCompleted

    Note over PractitionerIntegrationCtx: Cross-studio: if practitioner has\nsessions in multiple studios, all appear\nin their single personal calendar.
```

### Sequence: Google Calendar block → FlowOS availability updated

```mermaid
sequenceDiagram
    participant GoogleCalendar as Google Calendar API
    participant PractitionerIntegrationCtx as PractitionerIntegration Context
    participant SchedulingCtx as Scheduling Context

    note over PractitionerIntegrationCtx: Periodic pull sync (or push via webhook if enabled)
    PractitionerIntegrationCtx->>GoogleCalendar: events.list (timeMin=now, timeMax=now+30d, showDeleted=false)
    GoogleCalendar-->>PractitionerIntegrationCtx: list of events (including personal blocks)
    PractitionerIntegrationCtx->>PractitionerIntegrationCtx: identify blocks not created by FlowOS\n(filter by source ≠ "flowos")
    PractitionerIntegrationCtx->>SchedulingCtx: UpdateAvailabilityBlocks(practitionerId, blocks)
    SchedulingCtx->>SchedulingCtx: mark time ranges as Unavailable in AvailabilityAggregate

    Note over PractitionerIntegrationCtx,SchedulingCtx: Personal event titles/descriptions\nare NEVER stored. Only start/end\ntimes are passed as availability blocks.
```

### Conflict detection invariant

When a practitioner's Google Calendar has a busy block that overlaps with a
FlowOS session that is `Published` or `Pending`:

- FlowOS surfaces a conflict indicator to the practitioner in their schedule view.
- The session is **not** automatically cancelled; the practitioner must resolve manually.
- The studio admin sees only that the practitioner is unavailable; they do not see
  the reason (personal calendar busy block) or any details of the personal event.

### Cross-studio aggregation

A practitioner participating in multiple studios has a single `PractitionerIntegration`
record per provider (one for Google Calendar). Sessions from all active
`StudioCollaborations` are aggregated into that single calendar connection.
There is no per-studio credential; the practitioner owns the connection at the
platform level.

### Privacy invariants (Pattern B)

- Personal event titles, descriptions, attendees, and locations from Google Calendar
  are **never read, stored, or transmitted** within FlowOS. Only start/end datetime
  ranges are used.
- FlowOS events written to the practitioner's calendar are tagged with
  `source: "flowos"` to distinguish them from personal events during pull sync.
- No studio has any visibility into the existence or content of the practitioner's
  personal calendar connection.
- If the practitioner disconnects, all FlowOS-created Google Calendar events are
  left in place (under the practitioner's control); the stored tokens are deleted
  immediately from FlowOS.
- GDPR erasure of a practitioner account triggers immediate token revocation and
  deletion; Google is called to revoke the refresh token.

---

## Connection lifecycle state diagram

Applies to both Pattern A (`TenantIntegration`, shipped) and Pattern B
(`PractitionerIntegration`, not yet implemented).

```mermaid
stateDiagram-v2
    [*] --> Disconnected : initial state

    Disconnected --> Connecting : InitiateOAuth
    Connecting --> Connected : OAuthCallbackReceived (tokens stored encrypted)
    Connecting --> Failed : OAuthCallbackFailed (user denied / error)
    Connected --> Syncing : SyncTriggered
    Syncing --> Connected : SyncCompleted
    Syncing --> Degraded : SyncFailed (quota / network / token expired)
    Degraded --> Syncing : RetrySyncTriggered (backoff)
    Degraded --> Disconnected : RevokeAccess
    Connected --> Disconnected : RevokeAccess (user action / GDPR erasure)
    Failed --> Disconnected : Dismiss

    note right of Degraded
        Provider failure must not corrupt
        FlowOS session or booking state.
        Degraded = calendar sync paused;
        FlowOS is authoritative.
    end note

    note right of Connected
        Token refresh is transparent.
        Token expiry does not immediately
        move to Degraded — refresh is
        attempted first.
    end note
```

---

## Consent and revocation model

### Connect flow

1. Actor initiates connection from Settings → Integrations.
2. FlowOS shows an explicit consent step naming: which calendar scopes are requested
   and why, what data FlowOS will write to Google Calendar, what data FlowOS will
   read from Google Calendar, and how to revoke access.
3. Actor is redirected to Google OAuth consent screen.
4. On callback success, tokens are stored encrypted, scoped to the actor's identity.

### Revoke flow

1. Actor clicks "Disconnect" in Settings → Integrations.
2. FlowOS immediately:
   - Calls Google OAuth revocation endpoint for the refresh token.
   - Deletes the stored credential from the database.
   - Cancels any pending sync jobs.
   - Moves connection to `Disconnected` state.
3. FlowOS-created events in Google Calendar remain (actor controls their calendar);
   FlowOS does not delete them on revoke (only on explicit "remove FlowOS events" action, future).

---

## Error and degraded-state handling

| Failure | Behaviour | Actor visibility |
|---|---|---|
| Google API 401 (token expired) | Attempt silent refresh; on failure → `Degraded` | Settings badge: "Calendar sync paused — reconnect" |
| Google API 403 (quota exceeded) | Exponential backoff; retry after TTL | No immediate UI alert; surfaces if persistent |
| Google API 404 (event not found on delete) | Log warning; clear stored GoogleEventId; no retry | None |
| Google API 503 / network error | Bounded retry (3 attempts, exponential backoff); then `Degraded` | Settings badge if `Degraded` persists > 1h |
| OAuth callback failed (user denied) | Move to `Failed`; show inline error | "Connection failed — try again" |
| Conflict detected (pattern B) | Surface conflict indicator in practitioner schedule | Practitioner sees conflict; studio sees "unavailable" |

FlowOS session and booking state is **always authoritative** and unaffected by
calendar sync state. Calendar sync failure is an observability concern, not a
data-integrity concern.

---

## Adapter boundary rules

Per `integration-guidelines.md`:

- All Google Calendar API calls are made from the infrastructure layer adapter only.
  Domain and application layers are agnostic to the external provider.
- Events originating from Google Calendar are normalised at the adapter boundary before
  passing to the domain. The domain never processes raw Google API objects.
- Retry, backoff, and quota management are concerns of the adapter, not the domain.
- Credentials are held only in the infrastructure layer; no credential material enters
  a domain event or command.
- A provider refusal carries its HTTP status as a **field**, not as text inside a message
  (`GoogleCalendarApiException`, #4570). The 401 row of the error table above is a branch a caller
  has to take, and a caller that can only read the message text has to parse another module's error
  vocabulary to take it. The type derives from `InvalidOperationException`, so a caller that does not
  care about the status keeps catching what it always caught.
- The silent refresh that row calls for is attempted **once** per call, in the Web layer
  (`PractitionerGoogleCalendarCall`), which is the only place allowed to compose Integrations' adapter
  with Practitioner's stored credential. A 401 that survives the refresh is recorded, never refreshed
  again — the retry is one call, not a loop.

---

## References

- `docs/architecture/domain/integration-ownership-blueprint.md` — ownership model and bounded contexts
- `docs/architecture/integration-guidelines.md` — adapter boundary rules, retry strategy
- `docs/architecture/google-integration-blueprint.md` — broader Google capability scope (OAuth sign-in, Gmail, Contacts)
- `docs/architecture/domain/practitioner-first-blueprint.md` — practitioner-first domain model
- `docs/architecture/security.md` — encrypted credential storage
