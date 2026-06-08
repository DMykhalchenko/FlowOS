# Meta Integration Blueprint

Trace IDs: TRC-META-INTEGRATIONS-001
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
- Long-lived/page tokens are used server-side only and refreshed before expiry; configured under Studio settings → Integrations (`docs/ui/settings-ux.md`), StudioOwner/Admin only.

## Consent & Revocation

- The connect flow shows an explicit FlowOS-side consent step naming the data accessed and why, before the Meta redirect (consent UX owned by `docs/ui/privacy-consent-legal-ux.md`).
- Revoking stops future access, revokes the token with Meta where supported, and disposes stored tokens; one-tap from settings.
- Lead ingestion makes clear that ingested personal data enters the studio's CRM under its privacy obligations.

## Audit, Retry & Observability

- Connect/refresh/revoke and significant API calls and webhook deliveries are auditable (actor, tenant, scope, outcome), per `integration-guidelines.md`.
- Meta webhooks (lead notifications, messaging) are signature-validated and reconciled to auditable state; outbound calls use bounded retry with backoff.
- Per-tenant integration health (token validity, lead-sync status, error rates) is observable; failures surface a clear reconnect path, never a silent stall.

## Entitlement Gating

- Meta integration availability is entitlement-gated per plan (`docs/ui/packaging-pricing-entitlement-ux.md` / `feature-flags.md`); a locked plan shows the connect control in the locked/add-on state, not hidden.

## Failure & Edge Behavior

- Expired/revoked tokens move the connection to "needs reconnect" with data preserved; dependent features (lead sync, posting) pause rather than lose data.
- Rate-limit/permission-revocation errors back off and retry; persistent failure raises an observable alert and prompts reconnect.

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
- `docs/ui/privacy-consent-legal-ux.md`
- `docs/ui/settings-ux.md`
- `docs/ui/packaging-pricing-entitlement-ux.md`
