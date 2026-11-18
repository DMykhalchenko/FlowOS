# Google Integration Blueprint

Trace IDs: TRC-GOOGLE-INTEGRATIONS-001, TRC-GOOGLE-MAPS-001 (this doc's Maps capability section; TRC-GOOGLE-MAPS-002–005 cover the four Maps Features, see table below)

> **Being superseded:** [`google-integration-v2.md`](google-integration-v2.md) (TRC-GOOGLE-INTEGRATIONS-002) rebuilds this around import and the person's own calendar. Once its PR is approved by the owner, v2 wins where the two disagree.
Related: #338, #3516

## Purpose

Define the Google integration capability: which Google services FlowOS integrates, the OAuth/scope model, tenant-scoped token storage, and the consent, revocation, audit, retry, and observability requirements. The generic integration ownership/token model is authoritative in `docs/architecture/domain/integration-ownership-blueprint.md` and `docs/architecture/integration-guidelines.md`; this blueprint specializes them for Google. Google **Analytics / Tag Manager / Search Console** are owned by `docs/architecture/seo-analytics-attribution.md` (#340) and are only referenced here.

## Capability Scope

| Google service | FlowOS use | Scope posture |
|---|---|---|
| Google OAuth (sign-in) | Account sign-in/link | `openid email profile` only (already configured in `AddSocialProviders`) |
| Google Calendar | Two-way sync of sessions/availability | Calendar scope, requested only when the feature is enabled |
| Gmail (send) | Transactional/notification email delivery via tenant Google account (optional) | Restricted send scope; default delivery stays platform email |
| Google Contacts | Optional client import | Read-only contacts; explicit per-import consent |
| Google Business Profile | Publish studio info / reviews surfacing; **a booking link on the studio's profile** (Place Actions API `locations.placeActionLinks`, `APPOINTMENT` / `ONLINE_APPOINTMENT`, provider `MERCHANT`) — researched in #7231, **not built**: needs Google's Basic API Access approval for FlowOS's Cloud project and a studio profile verified and active for 60+ days; writes only the link, never an address | Business Profile scope. See `docs/operations/booking-button-on-maps-research-2026-11.md` |
| Analytics / GTM / Search Console | Growth measurement | Owned by `seo-analytics-attribution.md` (#340) |
| Google Maps Platform (Maps JS/Embed, Places Autocomplete, Geocoding, Directions) | Embedded studio map, address autocomplete + lat/lng capture, near-me discovery, get-directions CTA (Epic #3516) | **Platform-owned API key, not per-tenant OAuth** — see *Maps Platform Key Posture* below |

- **Incremental, minimal scopes:** request a scope only when the user enables the feature that needs it (data minimization, `privacy-and-compliance.md`); never bundle unrelated scopes at sign-in.

## Maps Platform Key Posture

**Owner ruling (Danylo, 2026-08-02, task #3517):** Google Maps Platform calls use a single platform-owned API key, billed and rate-limited to FlowOS — **not** a per-tenant OAuth/consent flow.

**Rationale:** every other row in the Capability Scope table above is a per-tenant OAuth connection because the underlying Google resource (a calendar, a mailbox, a contacts list, a Business Profile) is *owned by* a specific Google account that a practitioner or studio must individually authorize. Google Maps Platform has no such per-account resource to authorize — Maps JS/Embed, Places Autocomplete, Geocoding, and Directions are stateless API calls billed against a Google Cloud project, identified by an API key, with no per-caller consent step. Requiring every studio to connect its own Google Cloud project and API key for a feature every studio needs (showing its own address on a map) would add setup friction with no corresponding benefit — unlike Calendar sync, where the studio's own calendar data is the whole point of the per-tenant OAuth model documented in `domain/integration-ownership-blueprint.md`.

**Key placement and restriction, per call:**

| API | Restriction type (Google Cloud Console) | Execution boundary |
|---|---|---|
| Maps JS API / Maps Embed API | HTTP referrer restriction (FlowOS domains only) | Client-side — browser key, safe to ship to the client under referrer restriction |
| Places Autocomplete (JS widget) | HTTP referrer restriction (FlowOS domains only) | Client-side — same browser key as Maps JS API |
| Geocoding API | IP restriction (FlowOS server egress IP/range) | Server-side only — the Geocoding REST API does not support HTTP referrer restriction, so it must never be called with a browser-exposed key |
| Directions API | IP restriction (FlowOS server egress IP/range) | Server-side only — same constraint as Geocoding; the client-side Get-directions deep link (opening Google Maps in a new tab) needs no API key at all |

The platform key is held in server-side configuration/secrets (same secret-management posture as other platform credentials, per `docs/architecture/security.md`), never committed or logged. Only the browser-restricted key variant (Maps JS/Embed + Places Autocomplete) is ever shipped to the client; the server-restricted variant used for Geocoding and Directions is never exposed to the client.

**Superseded for Geocoding specifically (DEC-074, 2026-08-02, same day as the ruling above):** a Google Maps key was judged not worth its cost. #3529/#3537 shipped **Photon** (komoot's public instance, keyless) as the default geocoder, server-side, behind `Geo:SuggestionProvider` (`docs/domain/decision-log.md` ~line 2269; `privacy-and-compliance.md` names komoot as a third-party data recipient). `TRC-GOOGLE-MAPS-004` (#3521, near-me/local search) implements against Photon, not the Google Geocoding API this section otherwise describes — the row above still names the row's *original* scope, not what shipped. Google Geocoding remains a config-only opt-in (`Geo:SuggestionProvider=google`) if ever needed; the IP-restriction/server-side posture above would still apply to it.

**Entitlement gating (owner ruling, 2026-08-02):** Maps features are **not** entitlement-gated in M5 — they ship as included baseline capability on every plan, consistent with `docs/ui/blueprints/packaging-pricing-entitlement-ux.md`. Revisit gating if Maps Platform billing cost becomes a material driver in a later milestone.

**Trace IDs for the four Maps Features (children of Epic #3516):**

| Trace ID | Feature | Issue |
|---|---|---|
| `TRC-GOOGLE-MAPS-002` | Embedded map on the public studio page (`/s/[Slug]`) | #3518 |
| `TRC-GOOGLE-MAPS-003` | Address autocomplete in Studio Settings (Places Autocomplete, persists lat/lng on Tenant) | #3519 |
| `TRC-GOOGLE-MAPS-004` | Geocoding for near-me / local search | #3521 |
| `TRC-GOOGLE-MAPS-005` | Directions to the studio (Directions API / deep link) | #3522 |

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
- A **rejected client secret** (`invalid_client` from the token endpoint) is a stand-configuration failure, not a per-tenant one: it breaks the same OAuth client for every user at once, and it is invisible until an exchange is attempted, because a rotated or deleted secret is well-formed and still authorizes the redirect. Sign-in and Link Google return the person to the door they came from with a stated error rather than a 500 (#5421, `SocialAuthRemoteFailure`); the remedy is always to re-mint the secret in the Google console and redeploy the stand — never a code change. Prod ran with a rejected secret from 2026-09-02 to 2026-09-09 with no surface saying so: both clients' secrets were rotated in the console that evening and never propagated, and because sign-in and calendar sync share one OAuth client, one rotation took out both.

## Follow-Up Implementation Tasks

- Implement incremental OAuth scope requests per enabled feature.
- Implement encrypted, tenant-scoped token store with transparent refresh and revoke.
- Build Calendar two-way sync, optional Gmail send, and Contacts import behind their feature flags.
- Add connect/revoke UX + needs-reconnect state and per-tenant integration health/observability.
- #3517 — extend this blueprint with the Maps capability row and resolve the platform-key vs OAuth posture (done by this task; see *Maps Platform Key Posture* above).

## References

- `docs/architecture/domain/integration-ownership-blueprint.md`
- `docs/architecture/integration-guidelines.md`
- `docs/architecture/seo-analytics-attribution.md` (Analytics/GTM/Search Console)
- `docs/architecture/saas-readiness.md`
- `docs/architecture/security.md`
- `docs/ui/blueprints/privacy-consent-legal-ux.md`
- `docs/ui/blueprints/settings-ux.md`
- `docs/ui/blueprints/packaging-pricing-entitlement-ux.md`
