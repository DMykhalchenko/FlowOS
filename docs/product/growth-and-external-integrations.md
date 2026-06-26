# Growth and External Integrations Blueprint

Trace ID: TRC-PRODUCT-GROWTH-001


Trace Scope: TRC-GROWTH-001, TRC-INTEGRATIONS-001, TRC-SEO-001
Related: #329

## Purpose

Define the FlowOS growth foundation across public discovery, landing conversion, search visibility, analytics, attribution, public booking entry points, and external provider integrations.

This document is a product and architecture blueprint. It does not implement provider integrations, analytics pipelines, OAuth flows, public booking pages, or tracking scripts.

## Core Principles

- Public growth surfaces must lead to a measurable conversion path.
- Tenant public content is tenant-owned and tenant-branded.
- External providers are adapters, not core domain owners.
- Provider settings, credentials, consent, and capability flags are tenant-scoped.
- Provider scopes are minimal and tied to documented business needs.
- Disconnect, revoke, and degraded-provider states are first-class UX and audit flows.
- Provider failures must not corrupt FlowOS booking, payment, CRM, notification, or gamification state.
- Public analytics must support conversion review without weakening privacy or tenant isolation.

## Growth Funnel Architecture

| Stage | User intent | FlowOS surface | Primary conversion |
|---|---|---|---|
| Discover | Find FlowOS or a tenant studio through search, social, referral, or AI answer surfaces. | Public website, tenant public site, indexed public pages. | Landing page visit or tenant site visit. |
| Understand | Evaluate product/studio value and trust. | Landing sections, feature pages, FAQ, trust/privacy pages. | CTA click or booking intent. |
| Convert | Request access, sign up, join waitlist, book class, or contact studio. | Conversion form, public booking flow, contact route. | Form submitted, booking started, booking completed. |
| Onboard | Complete account/tenant setup or client account setup. | Web account flow, tenant admin onboarding, Telegram linking where relevant. | Account activated or tenant configured. |
| Retain | Continue using FlowOS/studio services. | Notifications, Telegram, gamification, memberships, analytics-informed outreach. | Repeat booking, membership renewal, re-engagement. |

Funnel rules:
- Each public CTA has a defined destination and event.
- No CTA dead-ends; unavailable flows show a recovery or request-access option.
- UTM and referral context are preserved through sign-up or request-access submission.
- Tenant public pages never leak private schedule, client, payment, or membership data.
- Public booking entry points create tenant-scoped intent before any private account state is shown.

## Public Website and Landing Dependency

The landing page structure is defined in `docs/ui/landing-page-blueprint.md`.

Growth additions:
- Landing CTAs must map to conversion events in this document.
- Public website copy should support SEO and GEO answer-readiness.
- Request-access and future sign-up forms must capture source, medium, campaign, referrer, and landing section where available.
- Product positioning must stay consistent with `docs/product/branding.md` and `docs/ui/design-system.md`.

## SEO and Discovery Baseline

Search requirements:
- unique title and meta description per public page
- semantic HTML with one H1 and logical headings
- canonical URL for duplicate or campaign variants
- XML sitemap and robots policy
- Open Graph and social preview metadata
- structured data for `Organization`, `SoftwareApplication`, `FAQPage`, and tenant-specific public entities where applicable
- crawlable public content without auth or script-only rendering

GEO readiness:
- concise answer-oriented sections for product, pricing/access, security, FAQ, integrations, and booking
- factual copy aligned with repository source-of-truth documents
- machine-readable FAQ and policy pages
- no hidden keyword stuffing or obfuscated text

Local discovery for tenant public sites:
- tenant name, address, phone, city/region, schedule context, and public contact route where configured
- NAP consistency across public website, Google Business Profile, and social profiles
- tenant-managed public content reviewed for privacy and publication status

## Analytics and Attribution Baseline

Analytics categories:

| Category | Examples | Tenant scope |
|---|---|---|
| Public product analytics | landing view, CTA click, request-access form submit | Platform/product scope |
| Tenant public analytics | tenant page view, class view, booking started | Tenant-scoped |
| Conversion analytics | form started/submitted, booking completed, sign-up completed | Tenant or platform depending on surface |
| Integration health analytics | provider connected, token refresh failed, webhook dead-lettered | Tenant-scoped plus platform health aggregate |
| Retention analytics | repeat booking, membership renewal, notification engagement | Tenant-scoped |

Baseline events:
- `page_viewed`
- `cta_clicked`
- `form_started`
- `form_submitted`
- `booking_started`
- `booking_completed`
- `account_created`
- `tenant_signup_started`
- `tenant_signup_completed`
- `integration_connected`
- `integration_disconnected`
- `integration_degraded`
- `provider_webhook_processed`
- `provider_webhook_dead_lettered`

Attribution rules:
- Preserve `utm_source`, `utm_medium`, `utm_campaign`, `utm_content`, `utm_term`, referrer, landing path, and first-touch timestamp where available.
- Do not store raw provider secrets, OAuth tokens, payment credentials, or sensitive message payloads in analytics events.
- Prefer cookieless or privacy-respecting analytics modes for public pages.
- Consent-gated analytics must honor user and regional consent requirements.
- Tenant-facing analytics are tenant-scoped by default; platform aggregates require platform role authorization.

## Google Integration Blueprint

Candidate capabilities:
- Google Business Profile public discovery sync
- Google Calendar schedule export/sync
- Google Analytics or Tag Manager event forwarding where tenant opts in
- Google Search Console verification and sitemap submission support
- Google OAuth sign-in where approved by security policy

Business uses:
- Improve tenant local discovery.
- Reduce duplicate schedule management.
- Support tenant-controlled marketing analytics.
- Support public search visibility operations.

Security and consent rules:
- Request only the scopes required for enabled capabilities.
- Store OAuth credentials encrypted and tenant-scoped.
- Show tenant admin exactly which Google account and capabilities are connected.
- Support disconnect and token revocation.
- Mark integration degraded on token refresh failure or quota errors.
- Google provider schema stays in Infrastructure adapter boundaries.

Minimum admin status fields:
- provider name
- connected account display
- enabled capabilities
- last sync time
- last error category
- degraded/healthy status
- revoke action availability

## Meta Integration Blueprint

Candidate capabilities:
- Facebook/Instagram lead capture handoff to CRM
- Meta Pixel or Conversion API event forwarding where consent permits
- Instagram/Facebook public profile links and campaign attribution
- Messenger capability later, only through messaging channel rules

Business uses:
- Attribute ad/social campaigns to request-access, booking, and sign-up outcomes.
- Convert social leads into tenant-scoped CRM leads.
- Support tenant public profile consistency.

Security and consent rules:
- Meta webhooks require signature verification before processing.
- Lead payloads are normalized at adapter boundary before CRM commands.
- Consent source and campaign attribution are captured where provider gives them.
- Tenant admins can disconnect Meta and stop future event forwarding.
- Marketing pixels are disabled until tenant and user consent rules allow them.
- Provider failures never block core booking/payment flows.

## Communication Channel Strategy

Channels:
- Web notification center
- email
- Telegram
- future Meta Messenger/WhatsApp only after capability blueprint and security review

Rules:
- Channel preferences are user and tenant scoped.
- Transactional notifications are separated from marketing notifications.
- Marketing or growth messaging requires consent where applicable.
- Quiet hours and opt-out rules apply to non-critical messages.
- Channel delivery state is not the source of business truth.

Telegram-specific UX is defined in `docs/ui/blueprints/telegram-experience.md`.

## Public Booking and Discovery Entry Points

Entry points:
- product landing CTA
- tenant public site schedule
- class detail page
- instructor profile page
- campaign link
- Google/Meta referral link
- Telegram notification or deep link

Public booking rules:
- Tenant context is resolved before booking state is created.
- Anonymous users may browse public tenant availability where tenant policy allows.
- Private booking, payment, membership, and client profile data require authentication or verified public booking flow rules.
- Campaign attribution is attached to booking intent and carried into completed booking analytics.
- Expired or unavailable booking links show current tenant-safe alternatives.

## Tenant-Scoped Integration Settings

Tenant integration settings include:
- provider
- capability list
- connection status
- credential reference
- connected account display label
- granted scopes
- consent status
- feature/capability flags
- webhook configuration
- sync schedule
- last success/failure
- diagnostics summary

Settings rules:
- Credentials are never shown in admin UI or analytics.
- Capability flags are checked before any provider API call.
- Tenant admins can disable a capability without deleting all provider history.
- Revocation removes active credentials and stops future provider calls.
- Integration audit history remains according to retention policy.

## Consent, Revocation, and Audit

Consent records should capture:
- tenant
- actor
- provider
- capability
- granted scope or preference
- timestamp
- source surface
- policy/version reference where applicable

Revocation rules:
- Disconnect is available from tenant admin integration settings.
- Revocation attempts provider-side token revoke where supported.
- Local credentials are invalidated even if provider revoke fails.
- Future jobs/webhooks for revoked capabilities fail closed.
- Revocation is audited with actor, tenant, provider, capability, outcome, and correlation id.

Audit is required for:
- provider connect/disconnect
- scope changes
- capability enable/disable
- webhook processing failures and dead-letter replay
- analytics export or forwarding configuration changes
- public booking conversion handoff where it mutates tenant-owned data

## Observability and Failure Handling

Provider health metrics:
- connection count by provider/capability
- token refresh success/failure
- webhook processed/dead-lettered counts
- sync duration and error category
- provider quota/rate-limit events
- conversion event forwarding success/failure

Failure rules:
- Auth failures mark provider status degraded and stop retries until refreshed/reconnected.
- Transient errors use bounded retries and dead-letter rules from `docs/architecture/integration-guidelines.md`.
- Provider outage does not block core FlowOS workflows unless the workflow explicitly depends on that provider.
- Tenant admins see user-safe diagnostics and reconnect actions.
- Platform roles see aggregate provider health without exposing tenant credentials.

## Follow-Up Implementation Features

- Define growth funnel event schema and attribution storage.
- Implement public conversion form with UTM/referrer persistence.
- Implement tenant public booking attribution handoff.
- Implement privacy-respecting analytics event pipeline.
- Implement tenant integration settings admin page.
- Implement Google provider capability blueprint and OAuth consent flow.
- Implement Meta provider capability blueprint, webhook verification, and lead normalization.
- Implement provider disconnect/revoke workflow.
- Implement integration health dashboard and degraded-state notifications.
- Add tests for tenant scoping, consent, revocation, webhook idempotency, and attribution privacy.

## References

- `docs/ui/landing-page-blueprint.md` - landing page and conversion content structure.
- `docs/product/search-discovery.md` - SEO/GEO discovery baseline.
- `docs/architecture/integration-guidelines.md` - external provider adapter, webhook, idempotency, retry, and retention rules.
- `docs/architecture/reporting-and-analytics.md` - analytics categories and tenant scoping.
- `docs/architecture/privacy-and-compliance.md` - consent, minimization, and compliance principles.
- `docs/architecture/feature-flags.md` - provider capability flag conventions.
- `docs/architecture/tenant-strategy.md` - tenant settings and tenant integration rules.
- `docs/ui/blueprints/telegram-experience.md` - Telegram channel interaction blueprint.
