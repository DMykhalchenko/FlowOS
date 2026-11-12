# Meta (Facebook / Instagram) Integration Blueprint

Trace IDs: TRC-META-SOCIAL-001

> **Being superseded:** [`meta-integration-v2.md`](../../meta-integration-v2.md) (TRC-META-INTEGRATIONS-002) rebuilds this for the person-first product. Once its PR is approved by the owner, v2 wins where the two disagree.
Parent epic: #453
Related: TRC-INTEGRATIONS-OWNERSHIP-001, TRC-PRACTITIONER-FIRST-001, TRC-META-INTEGRATIONS-001
Decisions: DEC-064, DEC-065, DEC-066

---

## Purpose

Define the scenario-level blueprint for Meta (Facebook / Instagram) integration covering two
distinct ownership patterns. This blueprint specialises the adapter boundary rules from
`integration-guidelines.md` and the ownership model from `integration-ownership-blueprint.md`
for the Meta Graph API provider.

The capability scope and token-storage model are authoritative in
`docs/architecture/meta-integration-blueprint.md` (TRC-META-INTEGRATIONS-001).
This blueprint specialises the scenario flows, Mermaid diagrams, and per-pattern invariants.

Implementation Feature issues must not begin until this blueprint is stable.

---

## Patterns in scope

| Pattern | Actor | Ownership scope | Connection persists |
|---|---|---|---|
| A — Studio Lead Ads | Studio admin | Tenant-scoped (`TenantId`) | In the studio |
| B — Practitioner Instagram Business | Practitioner | Platform-scoped (`PlatformActorId`) | Across all studios |

These two patterns use the same underlying Meta App (DEC-064: shared FlowOS Meta App) but are
architecturally distinct aggregates with separate credentials, separate API scopes, and separate
data destinations. They must never share tokens or cross-pollinate lead data.

---

## OAuth Scopes

Scopes are requested incrementally — only when the actor enables the feature that requires them,
never bundled at sign-in or with each other.

| Pattern | Scopes | Justification | What is never requested |
|---|---|---|---|
| A — Studio Lead Ads | `pages_manage_metadata`, `leads_retrieval` | Page ownership verification + lead form access | User personal data; Pages publish permissions; ad account management |
| B — Practitioner Instagram | `instagram_basic`, `instagram_content_publish`, `leads_retrieval` (for IG-sourced leads) | Profile read + post publishing + lead capture | Studio page access; ad account access; other practitioners' data |

---

## Pattern A — Studio Lead Ads

### Business use cases

| Actor | Use case |
|---|---|
| Studio admin | Connect a Meta Page to FlowOS to receive lead form submissions into the studio CRM |
| Studio admin | Disconnect or revoke the Meta connection |
| FlowOS platform | Receive Meta webhook, verify signature, normalise lead, create CRM lead |
| Practitioner | No access to studio's Meta connection or lead data via this integration |
| Student / lead | Submits a Meta Lead Ad form; data flows into studio CRM automatically |

### Sequence: Lead form submitted → CRM lead created

```mermaid
sequenceDiagram
    actor Lead as Prospective Student
    participant Meta as Meta Lead Ads
    participant FlowOS as FlowOS Platform
    participant WebhookHandler as Webhook Handler
    participant CRMCtx as CRM Context

    Lead->>Meta: submits Lead Ad form
    Meta-->>FlowOS: POST /webhooks/meta (leadgen event, X-Hub-Signature-256 header)
    FlowOS->>WebhookHandler: receive raw body + signature header
    WebhookHandler->>WebhookHandler: verify HMAC-SHA256(body, appSecret) == header value
    note over WebhookHandler: DEC-065 — reject with 403 if mismatch
    WebhookHandler->>Meta: GET /v19.0/{leadgen_id}?fields=field_data (with page access token)
    Meta-->>WebhookHandler: field_data [{name, values}]
    WebhookHandler->>WebhookHandler: normalise field_data → ContactName, Email, PhoneNumber + Metadata bag
    note over WebhookHandler: DEC-066 — canonical map + metadata bag + MetaLeadSource VO
    WebhookHandler->>CRMCtx: CreateLead(tenantId, contact, MetaLeadSource)
    CRMCtx->>CRMCtx: dedup by email — link to existing contact or create new
    CRMCtx-->>FlowOS: LeadCreated(tenantId, leadId)
    FlowOS-->>Meta: HTTP 200 (acknowledge delivery)
```

### Webhook subscription setup

```mermaid
sequenceDiagram
    actor StudioAdmin
    participant FlowOS as FlowOS Platform
    participant StudioIntegrationCtx as StudioIntegration Context
    participant Meta as Meta Graph API

    StudioAdmin->>FlowOS: Settings → Integrations → Connect Meta Page
    FlowOS->>StudioIntegrationCtx: InitiateOAuth(tenantId, provider=MetaLeadAds)
    StudioIntegrationCtx-->>FlowOS: OAuth redirect URL (pages_manage_metadata + leads_retrieval scopes)
    FlowOS-->>StudioAdmin: redirect to Meta consent screen
    StudioAdmin->>Meta: grants scopes for studio page
    Meta-->>FlowOS: OAuth callback (code)
    FlowOS->>StudioIntegrationCtx: HandleOAuthCallback(tenantId, code)
    StudioIntegrationCtx->>Meta: exchange code → page access token (stored encrypted, TenantId-scoped)
    StudioIntegrationCtx->>Meta: POST /v19.0/{page-id}/subscribed_apps (leads field)
    Meta-->>StudioIntegrationCtx: success
    StudioIntegrationCtx->>StudioIntegrationCtx: StudioIntegration [Connected]
    StudioIntegrationCtx-->>FlowOS: StudioIntegrationConnected(tenantId, provider=MetaLeadAds)
```

### Invariants (Pattern A)

- Studio Lead Ads tokens are page access tokens, scoped to `TenantId`; never accessible by practitioners.
- Webhook payload is verified via HMAC-SHA256 before any processing (DEC-065).
- Lead data is fetched via the Graph API after webhook receipt — the webhook contains only the `leadgen_id`,
  not the full payload, reducing spoofing risk.
- Lead normalisation uses the canonical field map + metadata bag (DEC-066); no custom form field is dropped.
- Dedup: if a CRM contact with the same email already exists, the lead is linked to that contact — no duplicate.
- Studio lead data never flows to a practitioner's platform-scoped ClientBase.
- If the webhook delivery cannot be acknowledged within 20 seconds, Meta will retry — the handler is idempotent
  on `leadgen_id`.

---

## Pattern B — Practitioner Instagram Business

### Business use cases

| Actor | Use case |
|---|---|
| Practitioner | Connect their Instagram Business Account to their PractitionerProfile |
| Practitioner | Have new sessions optionally auto-post as Instagram drafts or published posts |
| Practitioner | Surface a 'Book Now' link on Instagram pointing to their PractitionerPublicPage |
| Practitioner | Receive leads from Instagram Lead Ads into their portable ClientBase (not studio CRM) |
| Practitioner | Disconnect the integration at any time |
| Studio admin | No access to practitioner's Instagram connection or Instagram-sourced lead data |
| Student | Discovers practitioner via Instagram; clicks 'Book Now' → PractitionerPublicPage |

### Sequence: session published → Instagram post

```mermaid
sequenceDiagram
    actor Practitioner
    participant FlowOS as FlowOS Platform
    participant SchedulingCtx as Scheduling Context
    participant PractitionerIntegrationCtx as PractitionerIntegration Context
    participant Meta as Meta Graph API (Instagram)

    note over SchedulingCtx: Session published (practitioner assigned)
    SchedulingCtx-->>FlowOS: SessionPublished(practitionerId, session)
    FlowOS->>PractitionerIntegrationCtx: HandleSessionPublished(practitionerId, session)
    PractitionerIntegrationCtx->>PractitionerIntegrationCtx: look up PractitionerIntegration\n[Connected, provider=InstagramMeta]
    PractitionerIntegrationCtx->>PractitionerIntegrationCtx: check practitioner's post-preference\n(AutoPost | DraftOnly | Off)
    alt AutoPost enabled
        PractitionerIntegrationCtx->>Meta: POST /v19.0/{ig-user-id}/media (caption, image_url)
        Meta-->>PractitionerIntegrationCtx: creation_id
        PractitionerIntegrationCtx->>Meta: POST /v19.0/{ig-user-id}/media_publish (creation_id)
        Meta-->>PractitionerIntegrationCtx: media.id
        PractitionerIntegrationCtx->>PractitionerIntegrationCtx: store InstagramPostId on session projection
    else DraftOnly
        PractitionerIntegrationCtx->>Meta: POST /v19.0/{ig-user-id}/media (caption, published=false)
        Meta-->>PractitionerIntegrationCtx: creation_id (draft)
        note over PractitionerIntegrationCtx: Practitioner publishes manually from Instagram app
    end
    PractitionerIntegrationCtx-->>FlowOS: PractitionerInstagramSyncCompleted

    note over PractitionerIntegrationCtx: Cross-studio: all practitioner sessions\nfrom all StudioCollaborations are eligible.
```

### Sequence: Meta lead from Instagram → practitioner ClientBase

```mermaid
sequenceDiagram
    actor Lead as Prospective Student
    participant Meta as Meta (Instagram Lead Form)
    participant FlowOS as FlowOS Platform
    participant WebhookHandler as Webhook Handler
    participant PractitionerIntegrationCtx as PractitionerIntegration Context
    participant ClientBaseCtx as Practitioner ClientBase

    Lead->>Meta: submits Lead form on practitioner's Instagram post
    Meta-->>FlowOS: POST /webhooks/meta (leadgen event for practitioner's IG Business Account)
    FlowOS->>WebhookHandler: verify HMAC-SHA256 signature (DEC-065)
    WebhookHandler->>Meta: GET /v19.0/{leadgen_id}?fields=field_data (practitioner's user access token)
    Meta-->>WebhookHandler: field_data
    WebhookHandler->>WebhookHandler: resolve practitionerId from ig_business_account_id
    WebhookHandler->>WebhookHandler: normalise field_data → canonical contact + MetaLeadSource VO (DEC-066)
    WebhookHandler->>ClientBaseCtx: AddLeadToClientBase(practitionerId, contact, MetaLeadSource)
    ClientBaseCtx->>ClientBaseCtx: dedup by email; link or create contact in practitioner's ClientBase
    ClientBaseCtx-->>FlowOS: LeadAddedToClientBase(practitionerId, contactId)
    FlowOS-->>Meta: HTTP 200
```

### Cross-studio aggregation

A practitioner has a single `PractitionerIntegration` record for `InstagramMeta`. Sessions from all
active `StudioCollaborations` are eligible for Instagram posting. The practitioner is the owner of
the credential at the platform level; no studio can revoke or access it.

### Privacy invariants (Pattern B)

- Practitioner's Instagram Business Account credentials are stored in `PlatformDbContext`,
  scoped to `PlatformActorId`; no studio has any visibility into the connection.
- Instagram-sourced leads flow to the **practitioner's portable ClientBase**, never to any studio's CRM.
- Post captions are constructed from FlowOS session data (title, datetime, public page URL) only —
  no student booking data or personal practitioner data is included.
- If the practitioner disconnects, FlowOS-created Instagram posts remain on Instagram under the
  practitioner's control; FlowOS deletes the stored credential immediately.
- GDPR erasure triggers immediate token revocation and deletion; Meta Graph API token revocation is called.

---

## Connection lifecycle state diagram

Applies to both Pattern A (`StudioIntegration`) and Pattern B (`PractitionerIntegration`).

```mermaid
stateDiagram-v2
    [*] --> Disconnected : initial state

    Disconnected --> Connecting : InitiateOAuth
    Connecting --> Connected : OAuthCallbackReceived (tokens stored encrypted)
    Connecting --> Failed : OAuthCallbackFailed (user denied / error)
    Connected --> Active : first webhook received or first post sent
    Active --> Degraded : API error (401 / 429 / 503) persists after retry
    Connected --> Degraded : API error on health check
    Degraded --> Active : retry succeeded
    Degraded --> Disconnected : RevokeAccess
    Active --> Disconnected : RevokeAccess (user action / GDPR erasure)
    Failed --> Disconnected : Dismiss

    note right of Degraded
        Provider failure must not affect
        FlowOS session or CRM state.
        Degraded = sync/post paused;
        FlowOS data is authoritative.
    end note
```

---

## Consent and revocation model

### Connect flow

1. Actor initiates connection from Settings → Integrations → Connect Meta.
2. FlowOS shows an explicit consent step naming: which Meta scopes are requested and why,
   what data FlowOS will read from Meta (lead form submissions), what data FlowOS will write
   (Instagram posts for Pattern B), and how to revoke access.
3. Actor is redirected to Meta OAuth consent screen (incremental scope request — only the scopes
   needed for the enabled feature are shown).
4. On callback success, tokens are stored encrypted, scoped to the actor's identity (`TenantId` or
   `PlatformActorId`).

### Revoke flow

1. Actor clicks "Disconnect" in Settings → Integrations.
2. FlowOS immediately:
   - Calls Meta Graph API token revocation endpoint.
   - Deletes stored credential from the database.
   - Unsubscribes webhook (Pattern A: DELETE `/v19.0/{page-id}/subscribed_apps`).
   - Cancels any pending sync jobs.
   - Moves connection to `Disconnected`.
3. Instagram posts created by FlowOS remain on Instagram (under the actor's control).

---

## Webhook verification (DEC-065)

Every inbound Meta webhook POST is verified before processing:

1. Read the raw HTTP request body before JSON deserialization.
2. Compute `HMAC-SHA256(rawBody, platformAppSecret)`.
3. Compare (timing-safe) with the value in `X-Hub-Signature-256: sha256=<value>`.
4. Reject with HTTP 403 and audit the delivery if the header is absent or the value does not match.

The platform app secret is stored in encrypted platform configuration — never per-tenant.
Tenant dispatch (routing the lead to the correct studio or practitioner) happens after
verification, via `leadgen_id` → `form_id` → owner lookup.

---

## Lead normalisation (DEC-066)

| Meta `field_data` name | FlowOS CRM / ClientBase field |
|---|---|
| `full_name` | `ContactName` |
| `email` | `Email` |
| `phone_number` | `PhoneNumber` |
| `city` | Address.City |
| `zip_code` | Address.PostalCode |
| All other keys | `Metadata` bag (`Dictionary<string,string>`) |

A `MetaLeadSource` value object captures `LeadId`, `FormId`, `AdId`, and `CampaignId` as
provenance. Nothing is dropped — custom form questions land in `Metadata`.

Dedup: if an existing contact has the same `Email`, the lead is linked to that contact
(no duplicate created). Phone-only match creates a link candidate for manual review.

---

## Error and degraded-state handling

| Failure | Behaviour | Actor visibility |
|---|---|---|
| Meta API 401 (token expired) | Attempt token refresh; on failure → `Degraded` | Settings badge: "Meta connection needs reconnect" |
| Meta API 429 (rate limit) | Exponential backoff per DEC-064; per-token natural isolation means other tenants unaffected | No immediate UI alert; surfaces if persistent |
| Meta API 403 (permission revoked) | Move to `Degraded`; prompt reconnect | Settings badge: "Permission revoked — reconnect required" |
| Meta API 503 / network error | Bounded retry (3 attempts, exponential backoff); then `Degraded` | Settings badge if `Degraded` persists > 1h |
| Webhook signature mismatch | Reject with 403; audit delivery; no processing | None (internal audit only) |
| Webhook `leadgen_id` already processed | Idempotency check; skip; return 200 | None |
| OAuth callback failed | Move to `Failed`; show inline error | "Connection failed — try again" |
| Instagram post publish failed | Log; mark session projection as PostFailed; retry once | Practitioner sees post-status indicator on session card |

FlowOS CRM and booking state is always authoritative and unaffected by Meta sync state.

---

## Adapter boundary rules

Per `integration-guidelines.md`:

- All Meta Graph API calls are made from the infrastructure layer adapter only.
  Domain and application layers are agnostic to the external provider.
- Lead payloads from Meta are normalised at the adapter boundary (DEC-066) before passing to
  the domain. The domain never processes raw Meta API objects or `field_data` arrays.
- Webhook signature verification is enforced in middleware before the handler is invoked.
- Retry, backoff, and rate-limit management are concerns of the adapter, not the domain.
- Credentials are held only in the infrastructure layer; no credential material enters a
  domain event or command.

---

## References

- `docs/architecture/domain/integration-ownership-blueprint.md` — ownership model and bounded contexts (TRC-INTEGRATIONS-OWNERSHIP-001)
- `docs/architecture/meta-integration-blueprint.md` — Meta capability scope, consent, audit (TRC-META-INTEGRATIONS-001)
- `docs/architecture/integration-guidelines.md` — adapter boundary rules, retry strategy
- `docs/architecture/domain/practitioner-first-blueprint.md` — practitioner-first domain model (TRC-PRACTITIONER-FIRST-001)
- `docs/architecture/security.md` — encrypted credential storage
- `docs/domain/decision-log.md` — DEC-064 (quota model), DEC-065 (webhook verification), DEC-066 (lead normalisation)
