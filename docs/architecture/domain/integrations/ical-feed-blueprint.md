# iCal Public Feed Blueprint

Trace IDs: TRC-ICAL-FEED-001
Parent epic: #453
Related: TRC-INTEGRATIONS-OWNERSHIP-001, TRC-PRACTITIONER-FIRST-001

---

## Purpose

Define the scenario-level blueprint for the public iCal/CalDAV calendar subscription feed.
This is a lightweight, OAuth-free integration that allows students and visitors to subscribe
to a practitioner's or studio's published session schedule using any standard calendar
client (Apple Calendar, Google Calendar, Outlook, Thunderbird, etc.).

Unlike OAuth-based integrations, the iCal feed is a read-only public endpoint. There are
no tokens to manage, no revocation flows, and no external provider dependency beyond the
calendar client polling the FlowOS endpoint. This blueprint specialises the adapter
boundary rules from `integration-guidelines.md` for the iCal feed capability.

Implementation Feature issues must not begin until this blueprint is stable.

---

## Feed ownership

Two feed types exist, scoped to distinct actor identities:

| Feed type | Actor | Ownership scope | URL key |
|---|---|---|---|
| Practitioner feed | Practitioner | Platform-scoped (`PlatformActorId`) | Stable opaque token tied to `PlatformActorId` |
| Studio feed | Studio | Tenant-scoped (`TenantId`) | Stable opaque token tied to `TenantId` |

Both feeds serve only `Published` sessions. The practitioner feed aggregates sessions
across all active `StudioCollaborations` — it is not scoped to a single studio.

The feed URL contains a stable, opaque, non-guessable token (not the raw actor ID).
Rotating the token invalidates existing subscriptions; this is exposed as a "Regenerate
feed URL" action in Settings.

---

## Privacy invariants

What the feed **always includes** (for each published session):

| Field | Source |
|---|---|
| Session title | Session aggregate |
| Start datetime (UTC) | Session aggregate |
| End datetime (UTC) | Session aggregate |
| Location (public address or "Online") | Session aggregate |
| Unique stable event UID (`flowos-<sessionId>@flowos.local`) | Generated |
| Last-modified timestamp | Session aggregate |

What the feed **never includes**:

| Data | Reason |
|---|---|
| Student names or booking participants | Personal data; not relevant to schedule consumers |
| Number of bookings or remaining capacity | Commercial sensitivity; not a calendar concern |
| Practitioner's personal events | Private; only FlowOS-published sessions appear |
| Payment amounts or pricing | Commercial data; not a calendar concern |
| Internal session IDs in readable form | Opaque UID only |
| Contact details (email, phone) of any actor | Privacy; use the public page for contact |
| Draft or cancelled sessions | Only `Published` state sessions appear |

---

## Sequence: student subscribes and receives session updates

```mermaid
sequenceDiagram
    actor Student as Student / Visitor
    participant CalClient as Calendar Client
    participant FlowOS as FlowOS Platform
    participant FeedCtx as Feed Generation Context
    participant SchedulingCtx as Scheduling Context

    Student->>FlowOS: visits practitioner public page
    FlowOS-->>Student: page includes "Subscribe to calendar" button + iCal URL
    Student->>CalClient: pastes iCal URL into calendar app (one-time setup)
    CalClient->>FlowOS: GET /feeds/ical/{token}.ics
    FlowOS->>FeedCtx: GenerateFeed(token)
    FeedCtx->>FeedCtx: resolve actor from token (PlatformActorId or TenantId)
    FeedCtx->>SchedulingCtx: GetPublishedSessions(actorId, from=now-7d, to=now+90d)
    SchedulingCtx-->>FeedCtx: list of Published sessions
    FeedCtx->>FeedCtx: filter by IncludeInPublicFeed = true
    FeedCtx->>FeedCtx: render VCALENDAR + VEVENT blocks (public fields only)
    FeedCtx-->>FlowOS: iCal document
    FlowOS-->>CalClient: 200 OK, Content-Type: text/calendar; charset=utf-8

    Note over CalClient,FlowOS: Calendar client polls on its own schedule\n(typically every 1–24h). FlowOS sets\nX-Published-TTL: PT1H as a hint.

    loop Periodic poll (client-driven)
        CalClient->>FlowOS: GET /feeds/ical/{token}.ics
        FlowOS->>FeedCtx: GenerateFeed(token)
        FeedCtx->>SchedulingCtx: GetPublishedSessions(...)
        SchedulingCtx-->>FeedCtx: updated session list
        FeedCtx-->>CalClient: updated iCal document
        CalClient->>CalClient: add / update / remove events by UID
    end
```

---

## Feed generation logic

### URL structure

```
GET /feeds/ical/{feedToken}.ics
```

- `feedToken` is a stable, opaque, cryptographically random token (≥32 bytes, URL-safe base64).
- The token is stored in the database mapped to the actor identity and feed type.
- The `.ics` extension is required by some calendar clients for MIME-type inference.
- The endpoint is unauthenticated (no `Authorization` header required or accepted).

### VCALENDAR fields

| iCal field | Value |
|---|---|
| `VERSION` | `2.0` |
| `PRODID` | `-//FlowOS//FlowOS Calendar Feed//EN` |
| `CALSCALE` | `GREGORIAN` |
| `METHOD` | `PUBLISH` |
| `X-WR-CALNAME` | Practitioner display name or studio name |
| `X-WR-TIMEZONE` | UTC (all datetimes in UTC) |
| `X-PUBLISHED-TTL` | `PT1H` (hint to calendar clients to poll no more than hourly) |
| `REFRESH-INTERVAL;VALUE=DURATION` | `PT1H` |

### VEVENT fields (per session)

| iCal field | Value |
|---|---|
| `UID` | `flowos-{sessionId}@flowos.local` |
| `DTSTART` | Session start in UTC, formatted as `YYYYMMDDTHHMMSSZ` |
| `DTEND` | Session end in UTC |
| `SUMMARY` | Session title |
| `LOCATION` | Public address or `Online` |
| `DESCRIPTION` | Session public description (if set), otherwise empty |
| `STATUS` | `CONFIRMED` |
| `LAST-MODIFIED` | Session last-modified timestamp |
| `SEQUENCE` | Monotonically increasing integer; incremented on each session update |

### Session window

The feed returns sessions in the window `[now − 7 days, now + 90 days]`. Cancelled
sessions that were previously in the feed are omitted; calendar clients reconcile
deletions by UID absence.

### `IncludeInPublicFeed` flag

Each session has an `IncludeInPublicFeed` boolean (default `true` for all sessions
under a practitioner or studio that has an active feed). Practitioners and studio
admins can exclude individual sessions (e.g. private workshops) by setting this flag
to `false`. The flag is set on the session aggregate; the feed generation layer filters
on it without surfacing the reason for exclusion.

---

## Feed lifecycle

### Enabling the feed

1. Practitioner or studio admin navigates to Settings → Integrations → Public Calendar Feed.
2. FlowOS generates a `feedToken` and stores it mapped to the actor identity.
3. The Settings page displays the iCal URL and a "Subscribe to calendar" button.
4. No external OAuth or webhook registration is required.

### Disabling or regenerating the feed

1. Actor clicks "Disable feed" or "Regenerate URL" in Settings.
2. **Disable:** FlowOS soft-deletes the token; all subsequent requests to the old URL
   return 404. Existing calendar client subscriptions silently stop updating.
3. **Regenerate:** FlowOS issues a new token; the old token is invalidated immediately.
   Subscribers using the old URL receive 404 and must re-subscribe with the new URL.
   FlowOS surfaces a warning: "Existing subscribers will need the new URL."

---

## Error and degraded-state handling

| Failure | Behaviour | Subscriber visibility |
|---|---|---|
| Unknown or expired token | 404 Not Found | Calendar client shows subscription error or silently stops updating |
| Session store temporarily unavailable | 503 Service Unavailable; calendar client retries on next poll | No immediate impact; client retries |
| Feed too large (> 500 sessions in window) | Truncate to nearest 500, newest first; log warning | No direct visibility; rare in practice |
| Session updated between feed polls | Next poll reflects updated `SEQUENCE` and `LAST-MODIFIED`; client reconciles | Slight lag (up to poll interval) |

There are no tokens to expire, no credentials to revoke, and no degraded-state
lifecycle — the feed endpoint is stateless from the provider's perspective.

---

## Adapter boundary rules

Per `integration-guidelines.md`:

- The iCal feed endpoint is implemented in the infrastructure/web layer only. The
  domain and application layers are agnostic to the iCal wire format.
- The feed generator normalises domain session data into iCal fields at the adapter
  boundary. No raw domain aggregate state is serialised directly into the feed.
- Privacy filtering (field exclusion) is applied in the feed generation layer, not
  in the domain query. The domain returns full session data; the adapter strips
  everything except the approved public fields listed in this blueprint.
- The `feedToken` is an infrastructure concern. The domain knows only actor identity;
  token mapping is managed by the infrastructure layer.

  **Update (#4404):** raw byte generation stays an infrastructure concern (`FeedTokenGenerator`), but the
  token's *lifecycle* — opacity/length as a constructible invariant, rotation invalidating the prior value
  atomically, disablement — is domain-owned (`PractitionerFeedToken`, `TenantFeedToken`; INV-INT-007..009
  in `docs/domain/invariants.md`). The paragraph above describes only the raw-generation half correctly.

---

## References

- `docs/architecture/domain/integration-ownership-blueprint.md` — ownership model (practitioner vs studio scope)
- `docs/architecture/integration-guidelines.md` — adapter boundary rules
- `docs/architecture/domain/practitioner-first-blueprint.md` — practitioner-first domain model
- `docs/architecture/security.md` — token generation and storage
- `docs/architecture/privacy-and-compliance.md` — data minimisation requirements
