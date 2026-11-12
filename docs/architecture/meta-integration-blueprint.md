# Meta Integration Blueprint

Trace IDs: TRC-META-INTEGRATIONS-001

> **Being superseded:** [`meta-integration-v2.md`](meta-integration-v2.md) (TRC-META-INTEGRATIONS-002) rebuilds this for the person-first product. Once its PR is approved by the owner, v2 wins where the two disagree.
Related: #339

## Purpose

Define the Meta (Facebook/Instagram) integration capability: identity linking, Pages/Instagram/Messenger, lead ingestion, marketing use, tenant-scoped settings, and the consent/revocation/audit/retry/observability requirements. The generic integration ownership/token model is authoritative in `docs/architecture/domain/integration-ownership-blueprint.md` and `docs/architecture/integration-guidelines.md`; this blueprint specializes them for Meta. Ad/Pixel **measurement** (Conversions API, attribution) is owned by `docs/architecture/seo-analytics-attribution.md` (#340) and only referenced here.

## Capability Scope

| Meta service | FlowOS use | Scope posture |
|---|---|---|
| Meta login | Account sign-in/link | `email`, `public_profile` only (already configured in `AddSocialProviders`) |
| Facebook Pages | Connect a studio Page (info, posting, reviews surfacing) | Page-management scope, requested when enabled |
| Instagram Business | Connect IG Business for profile/marketing | IG Business scope via linked Page |
| Messenger | Inbound/outbound messaging as a future channel | Messaging scope; default messaging stays in-app/Telegram |
| Lead forms | Ingest Meta Lead Ads into CRM | Leads-retrieval scope; explicit per-connection consent |
| Pixel / Conversions API | Ad measurement | Owned by `seo-analytics-attribution.md` (#340), consent-gated |

- **Incremental, minimal scopes:** request a permission only when the feature that needs it is enabled (data minimization, `privacy-and-compliance.md`); sign-in never bundles Page/Lead scopes.

## Tenant-Scoped Settings & Token Storage

- Connections are tenant-owned (per `integration-ownership-blueprint.md`); access/page tokens are stored encrypted at rest, scoped by `TenantId`, never logged or returned to the client.
- Long-lived/page tokens are used server-side only and refreshed before expiry; configured under Studio settings → Integrations (`docs/ui/blueprints/settings-ux.md`), StudioOwner/Admin only.

## Consent & Revocation

- The connect flow shows an explicit FlowOS-side consent step naming the data accessed and why, before the Meta redirect (consent UX owned by `docs/ui/blueprints/privacy-consent-legal-ux.md`).
- Revoking stops future access, revokes the token with Meta where supported, and disposes stored tokens; one-tap from settings.
- Lead ingestion makes clear that ingested personal data enters the studio's CRM under its privacy obligations.

## Audit, Retry & Observability

- Connect/refresh/revoke and significant API calls and webhook deliveries are auditable (actor, tenant, scope, outcome), per `integration-guidelines.md`.
- Meta webhooks (lead notifications, messaging) are signature-validated and reconciled to auditable state; outbound calls use bounded retry with backoff.
- Per-tenant integration health (token validity, lead-sync status, error rates) is observable; failures surface a clear reconnect path, never a silent stall.

## Entitlement Gating

- Meta integration availability is entitlement-gated per plan (`docs/ui/blueprints/packaging-pricing-entitlement-ux.md` / `feature-flags.md`); a locked plan shows the connect control in the locked/add-on state, not hidden.

## Failure & Edge Behavior

- Expired/revoked tokens move the connection to "needs reconnect" with data preserved; dependent features (lead sync, posting) pause rather than lose data.
- Rate-limit/permission-revocation errors back off and retry; persistent failure raises an observable alert and prompts reconnect.

## Decided: Quota Model, Webhook Verification, Lead Normalisation (DEC-064 – DEC-066)

### Quota model — DEC-064 (Decided)

FlowOS uses a **single shared Meta App** for all studios and practitioners. Meta's Graph API rate limits are scoped per access token (page access token or user access token), so natural per-tenant isolation applies at the token level without requiring each studio to register and pass Meta App Review.

App-level limits are monitored centrally. Per-tenant throttle responses (HTTP 429) transition the relevant `StudioIntegration` or `PractitionerIntegration` to `Degraded` with observable alerts and bounded retry-with-backoff. `StudioIntegration` holds an optional `AppId` field — the switchover to per-studio apps requires no schema migration if the shared model proves insufficient at scale.

### Webhook verification — DEC-065 (Decided)

Every inbound Meta webhook POST is verified before processing:

1. Read the raw request body before JSON deserialization.
2. Compute HMAC-SHA256 of the raw body keyed by the encrypted platform app secret.
3. Compare the result with `X-Hub-Signature-256` header value using a timing-safe comparison.
4. Reject with HTTP 403 and audit the delivery if the signature is absent or does not match.

Subscription challenge (GET from Meta): validate `hub.verify_token` against the platform-stored token, then echo `hub.challenge`. The endpoint path contains no per-tenant secret. Tenant dispatch happens after verification via `leadgen_id` → `form_id` → `TenantId` lookup.

### Lead normalisation — DEC-066 (Decided)

Meta Lead Ads deliver `field_data: [{name, values}]` arrays mixing Meta standard field names and arbitrary custom question labels. The normaliser (an anti-corruption layer in the CRM application layer) applies:

| Meta field name | CRM field |
|---|---|
| `full_name` | `ContactName` |
| `email` | `Email` |
| `phone_number` | `PhoneNumber` |
| `city` / `zip_code` | Address sub-fields |
| All others | `Metadata` bag (`Dictionary<string,string>`) |

A `MetaLeadSource` value object captures `LeadId`, `FormId`, `AdId`, and `CampaignId` as provenance. Dedup: matching `Email` links the lead to the existing CRM contact (no duplicate); phone-only match creates a link candidate for manual review.

## Follow-Up Implementation Tasks

- Implement incremental Meta permission requests per enabled feature.
- Implement encrypted, tenant-scoped token store with refresh and revoke.
- Build Page/Instagram connection, Lead Ads ingestion into CRM, and Messenger channel behind feature flags.
- Add connect/revoke UX + needs-reconnect state and per-tenant integration health/observability.

## References

- `docs/architecture/domain/integration-ownership-blueprint.md`
- `docs/architecture/integration-guidelines.md`
- `docs/architecture/seo-analytics-attribution.md` (Pixel/Conversions API measurement)
- `docs/architecture/saas-readiness.md`
- `docs/architecture/security.md`
- `docs/ui/blueprints/privacy-consent-legal-ux.md`
- `docs/ui/blueprints/settings-ux.md`
- `docs/ui/blueprints/packaging-pricing-entitlement-ux.md`
