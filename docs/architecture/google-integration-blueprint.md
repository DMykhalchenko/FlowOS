# Google Integration Blueprint

Trace IDs: TRC-GOOGLE-INTEGRATIONS-001
Related: #338

## Purpose

Define the Google integration capability: which Google services FlowOS integrates, the OAuth/scope model, tenant-scoped token storage, and the consent, revocation, audit, retry, and observability requirements. The generic integration ownership/token model is authoritative in `docs/architecture/domain/integration-ownership-blueprint.md` and `docs/architecture/integration-guidelines.md`; this blueprint specializes them for Google. Google **Analytics / Tag Manager / Search Console** are owned by `docs/architecture/seo-analytics-attribution.md` (#340) and are only referenced here.

## Capability Scope

| Google service | FlowOS use | Scope posture |
|---|---|---|
| Google OAuth (sign-in) | Account sign-in/link | `openid email profile` only (already configured in `AddSocialProviders`) |
| Google Calendar | Two-way sync of sessions/availability | Calendar scope, requested only when the feature is enabled |
| Gmail (send) | Transactional/notification email delivery via tenant Google account (optional) | Restricted send scope; default delivery stays platform email |
| Google Contacts | Optional client import | Read-only contacts; explicit per-import consent |
| Google Business Profile | Publish studio info / reviews surfacing | Business Profile scope |
| Analytics / GTM / Search Console | Growth measurement | Owned by `seo-analytics-attribution.md` (#340) |

- **Incremental, minimal scopes:** request a scope only when the user enables the feature that needs it (data minimization, `privacy-and-compliance.md`); never bundle unrelated scopes at sign-in.

## Tenant-Scoped Settings & Token Storage

- Integration connections are tenant-owned (per `integration-ownership-blueprint.md`); tokens are stored encrypted at rest, scoped by `TenantId`, never logged or returned to the client.
- Refresh tokens are used server-side only; access tokens are short-lived and refreshed transparently.
- A studio configures Google integrations under Studio settings → Integrations (`docs/ui/blueprints/settings-ux.md`), StudioOwner/Admin only.

## Consent & Revocation

- The connect flow shows an explicit, FlowOS-side consent step naming the data accessed and why, before the Google redirect (consent UX owned by `docs/ui/blueprints/privacy-consent-legal-ux.md`).
- Revoking from settings stops future access, revokes the token with Google where supported, and disposes the stored token; revocation is one-tap.

## Audit, Retry & Observability

- Every connect/refresh/revoke and significant API call records an auditable entry (actor, tenant, scope, outcome) consistent with `integration-guidelines.md`.
- Outbound calls use bounded retry with backoff; webhooks/callbacks are validated and reconciled to auditable state (per `saas-readiness.md`).
- Integration health (token validity, last sync, error rates) is observable per tenant for support; failures surface a clear reconnect path in the UI, never a silent stall.

## Entitlement Gating

- Google integration availability is entitlement-gated per plan (`docs/ui/blueprints/packaging-pricing-entitlement-ux.md` / `feature-flags.md`); a locked plan shows the connect control in the locked/add-on state, not hidden.

## Failure & Edge Behavior

- Expired/revoked tokens move the connection to a "needs reconnect" state with full data preserved; dependent features degrade gracefully (e.g. calendar sync pauses, not data loss).
- Rate-limit/quota errors from Google back off and retry; persistent failure raises an observable alert.

## Follow-Up Implementation Tasks

- Implement incremental OAuth scope requests per enabled feature.
- Implement encrypted, tenant-scoped token store with transparent refresh and revoke.
- Build Calendar two-way sync, optional Gmail send, and Contacts import behind their feature flags.
- Add connect/revoke UX + needs-reconnect state and per-tenant integration health/observability.

## References

- `docs/architecture/domain/integration-ownership-blueprint.md`
- `docs/architecture/integration-guidelines.md`
- `docs/architecture/seo-analytics-attribution.md` (Analytics/GTM/Search Console)
- `docs/architecture/saas-readiness.md`
- `docs/architecture/security.md`
- `docs/ui/blueprints/privacy-consent-legal-ux.md`
- `docs/ui/blueprints/settings-ux.md`
- `docs/ui/blueprints/packaging-pricing-entitlement-ux.md`
