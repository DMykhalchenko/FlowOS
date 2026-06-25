# External Integration Ownership Blueprint

Trace ID: TRC-INTEGRATIONS-OWNERSHIP-001
Parent epic: #453
Related: TRC-PRACTITIONER-FIRST-001, TRC-TRUST-ECONOMY-001

---

## Purpose

Define the two-level ownership model for external integrations and document
the architectural boundary that separates platform-scoped (practitioner-owned)
integrations from tenant-scoped (studio-owned) integrations.

This blueprint blocks Feature design for Google Calendar, Meta, and any future
external provider. Every integration must be classified before implementation begins.

---

## The Core Distinction

FlowOS has two classes of actor with distinct identity scopes:

| Actor | Identity scope | Integration scope |
|---|---|---|
| Practitioner | Platform-scoped (`IPlatformOwned`, no TenantId) | Platform-scoped — follows the practitioner across all studios |
| Studio | Tenant-scoped (`ITenantOwned`, TenantId required) | Tenant-scoped — belongs to the studio, not the practitioners in it |

An integration inherits the scope of the actor who authorises it.

A practitioner connecting their personal Google Calendar authorises as a
platform actor — the connection persists when they move to a different studio.

A studio connecting a shared Google Calendar for room scheduling authorises
as a tenant actor — the connection belongs to that studio's operational context.

**These two connections may use the same external provider (Google Calendar API)
but they are architecturally distinct and must never be conflated.**

---

## Integration Ownership Model

```
Platform layer (IPlatformOwned)
├── PractitionerIntegration
│   ├── Google Calendar — personal schedule sync
│   ├── Instagram / Meta — practitioner public profile and content
│   └── (future) Apple Calendar, Outlook personal
│
Tenant layer (ITenantOwned)
├── StudioIntegration
│   ├── Google Calendar — studio room/resource scheduling
│   ├── Meta Lead Ads — studio client acquisition funnel
│   ├── LiqPay / Stripe — payment processing (existing)
│   └── (future) Zapier, CRM connectors, analytics providers
```

---

## Bounded Context: PractitionerIntegration

### Ownership

`PractitionerIntegration` is a platform-scoped aggregate.
It carries `PlatformActorId`, never `TenantId`.
It lives in `PlatformDbContext`, the same persistence boundary as `PractitionerProfile`.

```csharp
public sealed class PractitionerIntegration : IPlatformOwned
{
    public PlatformActorId ActorId { get; }
    public IntegrationProvider Provider { get; }   // GoogleCalendar, InstagramMeta, …
    public IntegrationStatus Status { get; private set; }
    public OAuthCredential Credential { get; private set; }  // encrypted at rest
    // ...
}
```

### Invariants

- OAuth credentials are encrypted at rest; never exposed in domain events.
- If a practitioner is deleted (GDPR erasure), all their platform integrations
  are revoked and credentials deleted.
- A practitioner's integration credentials are never accessible to any studio,
  even one they actively collaborate with.
- Integration status changes are domain events that may trigger re-sync but
  never expose credentials downstream.

### State machine

```mermaid
stateDiagram-v2
    [*] --> Disconnected : (initial state)

    Disconnected --> Connecting : InitiateOAuth
    Connecting --> Connected : OAuthCallbackReceived\n(token stored encrypted)
    Connecting --> Failed : OAuthCallbackFailed\n(user denied / error)
    Connected --> Syncing : SyncTriggered
    Syncing --> Connected : SyncCompleted
    Syncing --> Degraded : SyncFailed\n(provider error)
    Degraded --> Syncing : RetrySyncTriggered
    Degraded --> Disconnected : RevokeAccess
    Connected --> Disconnected : RevokeAccess\n(user or GDPR erasure)
    Failed --> Disconnected : Dismiss

    note right of Degraded
        Provider failure must not corrupt
        FlowOS session or booking state.
        Degraded = best-effort mode.
    end note
```

### Domain events

| Event | Trigger | Consumers |
|---|---|---|
| `PractitionerIntegrationConnected` | OAuth callback success | PublicPage projection (show sync indicator) |
| `PractitionerIntegrationRevoked` | User revoke / GDPR | Sync jobs cancelled, credentials deleted |
| `PractitionerCalendarSyncCompleted` | Sync job | Scheduling read model updated |
| `PractitionerCalendarSyncFailed` | Provider error | Practitioner notified (degraded mode) |

---

## Scenario: Practitioner connects personal Google Calendar

```mermaid
sequenceDiagram
    actor Practitioner
    participant FlowOS as FlowOS Platform
    participant PractitionerContext as Practitioner Context
    participant GoogleOAuth as Google OAuth

    Practitioner->>FlowOS: "Connect Google Calendar"
    FlowOS->>PractitionerContext: InitiateOAuth(actorId, provider=GoogleCalendar)
    PractitionerContext->>PractitionerContext: PractitionerIntegration [Connecting]
    PractitionerContext-->>FlowOS: OAuth redirect URL
    FlowOS-->>Practitioner: redirect to Google consent screen

    Practitioner->>GoogleOAuth: grants calendar read/write scope
    GoogleOAuth-->>FlowOS: OAuth callback (code)
    FlowOS->>PractitionerContext: HandleOAuthCallback(actorId, code)
    PractitionerContext->>GoogleOAuth: exchange code → tokens (encrypted)
    PractitionerContext->>PractitionerContext: PractitionerIntegration [Connected]
    PractitionerContext-->>FlowOS: PractitionerIntegrationConnected

    Note over PractitionerContext: Credential scoped to PlatformActorId.\nNo TenantId. Persists across studios.
```

---

## Bounded Context: StudioIntegration

### Ownership

`StudioIntegration` is tenant-scoped.
It carries `TenantId` and lives in `TenantDbContext`.

```csharp
public sealed class StudioIntegration : ITenantOwned
{
    public TenantId TenantId { get; }
    public IntegrationProvider Provider { get; }
    public IntegrationStatus Status { get; private set; }
    public OAuthCredential Credential { get; private set; }  // encrypted at rest
    // ...
}
```

### Invariants

- OAuth credentials scoped to the studio tenant. If the studio is suspended or
  deleted, all its integrations are revoked.
- Practitioners collaborating with a studio have no access to the studio's
  integration credentials.
- Studio admins can manage studio integrations; practitioners cannot.
- Multiple studios using the same external provider (e.g. both connecting
  Google Calendar) are fully isolated — separate credentials, separate sync jobs.

### State machine

Same state machine as `PractitionerIntegration` above — Disconnected →
Connecting → Connected → Syncing / Degraded → Disconnected.
The difference is context: TenantId scopes all state transitions.

---

## Scenario: Studio connects shared Google Calendar for room scheduling

```mermaid
sequenceDiagram
    actor StudioAdmin
    participant FlowOS as FlowOS Platform
    participant StudioContext as Studio Context\n(tenant-scoped)
    participant GoogleOAuth as Google OAuth

    StudioAdmin->>FlowOS: "Connect Studio Calendar"
    FlowOS->>StudioContext: InitiateOAuth(tenantId, provider=GoogleCalendar)
    StudioContext->>StudioContext: StudioIntegration [Connecting]
    StudioContext-->>FlowOS: OAuth redirect URL
    FlowOS-->>StudioAdmin: redirect to Google consent screen

    StudioAdmin->>GoogleOAuth: grants calendar scope for studio account
    GoogleOAuth-->>FlowOS: OAuth callback (code)
    FlowOS->>StudioContext: HandleOAuthCallback(tenantId, code)
    StudioContext->>GoogleOAuth: exchange code → tokens (encrypted, tenant-scoped)
    StudioContext->>StudioContext: StudioIntegration [Connected]
    StudioContext-->>FlowOS: StudioIntegrationConnected

    Note over StudioContext: Credential scoped to TenantId.\nPractitioners cannot see or use it.
```

---

## Provider Classification Table

Every integration request must be classified before implementation.

| Provider | Actor | Scope | Primary use case |
|---|---|---|---|
| Google Calendar (personal) | Practitioner | Platform | Sync personal availability; avoid double-booking across studios |
| Google Calendar (shared/resource) | Studio | Tenant | Room scheduling, studio-wide resource calendar |
| Instagram / Meta (profile) | Practitioner | Platform | Public profile sync, content cross-posting from FlowOS public page |
| Meta Lead Ads | Studio | Tenant | Studio client acquisition; lead capture into Studio CRM |
| Apple Calendar / iCal | Practitioner | Platform | Personal schedule sync (same pattern as Google Calendar personal) |
| Outlook Calendar (personal) | Practitioner | Platform | Enterprise practitioners; same pattern as Google Calendar personal |
| Outlook Calendar (organisation) | Studio | Tenant | Enterprise studio IT environments |
| LiqPay / Stripe | Studio | Tenant | Payment processing (already implemented) |
| Zapier / Make | Studio | Tenant | Workflow automation for studio ops |
| Telegram (platform bot) | Practitioner | Platform | Personal DMs — booking confirmations as teacher, cross-studio alerts; single FlowOS-operated instance |
| Telegram (tenant bot) | Studio | Tenant | Studio broadcast to clients; per-studio bot token (ADR-0005); DEC-063 |

**Classification rule:** if the integration credential would become useless
when the practitioner leaves a studio, it is tenant-scoped. If it should
follow the practitioner across studios, it is platform-scoped.

---

## Privacy and Data Isolation Rules

### Platform-scoped integrations (Practitioner)

- Credential stored in `PlatformDbContext`, encrypted at rest.
- No tenant, including the practitioner's current studios, can read or use
  the practitioner's credentials.
- On GDPR erasure: credentials deleted immediately, sync jobs cancelled,
  integration status anonymised in audit log.
- Synced data (e.g. calendar events imported from Google) is processed
  in-memory for scheduling decisions; external event details are never
  stored in FlowOS domain state.

### Tenant-scoped integrations (Studio)

- Credential stored in `TenantDbContext`, scoped by `TenantId`.
- No practitioner, even an Active collaborator, has access.
- On tenant deletion: credentials revoked and deleted.
- Tenant isolation is enforced at query level — TenantScopeGuard applies.

---

## Cross-context sync: avoiding conflicts

A practitioner connected to both a personal Google Calendar (platform-scoped)
and a studio using a shared Google Calendar (tenant-scoped) may have overlapping
calendar contexts.

The resolution rule:
- **FlowOS is the authoritative scheduler.** External calendars are projections
  of FlowOS session state, not the other way around.
- Conflicts detected during sync are surfaced to the practitioner as notifications.
  FlowOS never silently modifies an external calendar entry it did not create.
- Studio calendar and practitioner calendar write to separate Google Calendars
  (different calendar IDs). FlowOS does not merge them.

---

## Commands and Queries

### PractitionerIntegration commands

| Command | Actor | Description |
|---|---|---|
| `InitiatePractitionerOAuth` | Practitioner | Start OAuth flow for a provider |
| `HandlePractitionerOAuthCallback` | System (callback handler) | Store token, transition to Connected |
| `RevokePractitionerIntegration` | Practitioner or GDPR erasure | Revoke token, delete credential |
| `TriggerPractitionerCalendarSync` | Scheduled job or practitioner | Initiate sync cycle |

### StudioIntegration commands

| Command | Actor | Description |
|---|---|---|
| `InitiateStudioOAuth` | StudioAdmin | Start OAuth flow for a provider |
| `HandleStudioOAuthCallback` | System (callback handler) | Store token, transition to Connected |
| `RevokeStudioIntegration` | StudioAdmin or tenant deletion | Revoke token, delete credential |
| `TriggerStudioCalendarSync` | Scheduled job or StudioAdmin | Initiate sync cycle |

---

## Open Questions

| Question | When to resolve |
|---|---|
| Minimum OAuth scopes for Google Calendar (read-only vs read-write) | Before Google Calendar feature |
| ~~Telegram: platform-level bot (practitioner DMs) vs tenant-level bot (studio broadcast) — are these the same bot instance?~~ | **Decided — DEC-063.** Separate instances: platform bot (FlowOS-operated, `PlatformActorId`-scoped) + per-studio tenant bots (ADR-0005). |
| ~~Meta Graph API rate limits — shared quota across practitioners or per-practitioner?~~ | **Decided — DEC-064.** Shared FlowOS Meta App; per-token natural isolation; `AppId` field on `StudioIntegration` preserves per-studio switchover path. |
| Sync frequency: practitioner calendar sync interval (near-real-time vs periodic) | Before Google Calendar feature |
| Conflict resolution UX when external calendar event conflicts with FlowOS session | Before Google Calendar feature |

---

## Trace IDs

- `TRC-INTEGRATIONS-OWNERSHIP-001` — this document
- `TRC-PRACTITIONER-FIRST-001` — practitioner context blueprint
- `TRC-INTEGRATIONS-001` — growth and integrations product doc
