# Growth and External Integrations Blueprint

Trace ID: TRC-PRODUCT-GROWTH-001


Trace Scope: TRC-GROWTH-001, TRC-INTEGRATIONS-001, TRC-SEO-001
Related: #329, #1410

> **Status: superseded-in-part (#1410).** This blueprint was written when the **studio was
> the customer**. The practitioner-first pivot changed who the network starts with, and
> therefore what growth *is*: the entry actor is a **practitioner**, not a studio, and the
> thing that must not churn is a **teacher**, not a subscription.
>
> The provider/integration half of this document (Google, Meta, channels, consent, audit,
> observability) is **unaffected** — an OAuth adapter does not care who the customer is.
> What is superseded is the **growth model** in §3–5 and everything downstream that treats
> tenant sign-up as the conversion and repeat booking as retention.
>
> Canon, where they conflict: `target-audience.md` §Acquisition (practitioner-first, local
> density, teacher retention as the single north-star) and `licensing-and-monetization.md`
> §16 (practitioner-first freemium) / §18 (free/Pro boundary — the free "right to gather"
> is what brings hosts in, so a host is not *persuaded*, they are *relieved*).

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

> **Note (superseded-in-part, #1410):** the funnel below is a **tenant funnel** — it ends at a
> studio signing up and calls "repeat booking / membership renewal" retention. Both are
> derivative under the practitioner-first model. The realignment is stated immediately after
> the table; the table is retained because it remains correct **for tenant marketing**, which
> is a real but secondary motion.

| Stage | User intent | FlowOS surface | Primary conversion |
|---|---|---|---|
| Discover | Find FlowOS or a tenant studio through search, social, referral, or AI answer surfaces. | Public website, tenant public site, indexed public pages. | Landing page visit or tenant site visit. |
| Understand | Evaluate product/studio value and trust. | Landing sections, feature pages, FAQ, trust/privacy pages. | CTA click or booking intent. |
| Convert | Request access, sign up, join waitlist, book class, or contact studio. | Conversion form, public booking flow, contact route. | Form submitted, booking started, booking completed. |
| Onboard | Complete account/tenant setup or client account setup. | Web account flow, tenant admin onboarding, Telegram linking where relevant. | Account activated or tenant configured. |
| Retain | Continue using FlowOS/studio services. | Notifications, Telegram, gamification, memberships, analytics-informed outreach. | Repeat booking, membership renewal, re-engagement. |

### The practitioner-first funnel (canonical — #1410)

The stages above are not wrong; the **actor** is. Read the funnel with a practitioner at its
head and it inverts:

| Stage | Who moves | What actually converts |
|---|---|---|
| Discover | A **practitioner** — through a peer, a locale, a person they already teach. Not through wide SEO. | They look at FlowOS at all. |
| Understand | The practitioner, evaluating whether their **relationship with their students survives the platform** (RES-009: the bond cannot be appropriated). | They believe the bond is theirs, not the platform's. |
| Convert | The practitioner starts using the **free kernel** (§16) — profile, public page, client base, Довіра ledger. There is no studio in this step and no payment. | A practitioner is teaching on FlowOS. |
| Onboard | Their **students** follow them, because the relationship already exists. A **host** appears when they need a room — pulled in by the free "right to gather" (§18), not sold to. | Students are booking; a host is provisioned. |
| Retain | Nothing "re-engages" anyone. The teacher keeps teaching. | **The teacher is still here at 12 months.** |

Why this is not a re-labelling: the bond holds a student to a **teacher**, so if the teacher
leaves, the students leave with them. All churn therefore **reduces to teacher churn**
(`target-audience.md` §"Everything reduces to one metric"). Student and host acquisition are
*derivatives*. No inflow of students saves a network whose teachers left — there is nobody
left to come *for*.

Acquisition follows from that, and contradicts the old funnel in three concrete places:

1. **Attract practitioners, not studios.** A studio is what a practitioner eventually *needs*,
   not what the network is sold to.
2. **Locally, up to density — not wide SEO reach.** Concentration in one locale to critical
   mass beats thin national traffic (`target-audience.md` §Coverage map). This is the direct
   contradiction of §5's "wide search visibility" reflex below.
3. **Retention through the bond, not the flow.** The primary anti-churn is structural — built
   into the model — not a campaign, a notification cadence, or a loyalty mechanic.

Funnel rules:
- Each public CTA has a defined destination and event.
- No CTA dead-ends; unavailable flows show a recovery or request-access option.
- UTM and referral context are preserved through sign-up or request-access submission.
- Tenant public pages never leak private schedule, client, payment, or membership data.
- Public booking entry points create tenant-scoped intent before any private account state is shown.
- **A practitioner must be able to complete the whole funnel without a studio** (#1410, §16). A
  path that requires a tenant to exist before a practitioner can teach inverts the model.

## Public Website and Landing Dependency

> **Note (superseded-in-part, #1410):** written for a landing page that sells a **studio
> product**. Under practitioner-first, the landing's job is to convince a **practitioner**
> that the relationship with their students survives the platform — and its primary CTA leads
> to the **free kernel** (§16), not to a tenant sign-up or a sales contact. A landing whose
> best outcome is "a studio requested access" is optimising a derivative.

The landing page structure is defined in `docs/ui/pages/index/spec.md`.

Growth additions:
- Landing CTAs must map to conversion events in this document.
- Public website copy should support SEO and GEO answer-readiness.
- Request-access and future sign-up forms must capture source, medium, campaign, referrer, and landing section where available.
- Product positioning must stay consistent with `docs/product/branding.md` and `docs/ui/design-policy.md`.

## SEO and Discovery Baseline

> **Note (superseded-in-part, #1410):** the *hygiene* below stays — titles, canonicals,
> structured data, crawlability are correct and cost nothing. What is superseded is the
> **strategy** implied by it: **wide search reach is not the acquisition channel.** The
> audience is reached *locally, up to density* (`target-audience.md` §Coverage map), and a
> practitioner is reached through a peer or a person they already teach, not through a
> keyword. Treat this section as a floor for being findable — never as the growth plan. A
> national #1 ranking that produces one practitioner per city is worth less than one full
> locale.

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
| **Practitioner retention (north-star, #1410)** | practitioner still teaching at 30 / 90 / 365 days; sessions conducted; students retained per practitioner | Platform scope — a practitioner exists **without** a tenant (§16) |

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
- `practitioner_activated` — the free kernel is in use; no tenant involved (#1410, §16)
- `practitioner_session_conducted` — the act the north-star is built on
- `practitioner_retained_30d` / `_90d` / `_365d` — teacher retention, the single load-bearing metric
- `integration_connected`
- `integration_disconnected`
- `integration_degraded`
- `provider_webhook_processed`
- `provider_webhook_dead_lettered`

> **Note (#1410):** the "Retention analytics" row above measures *transactional* retention —
> a derivative. **The single load-bearing metric is teacher retention at 12 months**
> (`target-audience.md`). A dashboard that shows healthy repeat-booking while practitioners
> are quietly leaving is showing the symptom and hiding the disease: when a teacher goes,
> their students go with them, and the repeat-booking curve only bends *after* it is too late
> to act on.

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

**Canonical where this document conflicts (#1410):**
- `docs/product/target-audience.md` (TRC-TARGET-AUDIENCE-001) — §Acquisition: practitioner-first, local density, **teacher retention at 12 months as the single north-star**.
- `docs/product/licensing-and-monetization.md` §16 (TRC-PRODUCT-LICENSING-001) — the practitioner-first freemium kernel: what a practitioner gets free, forever, with no studio.
- `docs/product/licensing-and-monetization.md` §18 — the free/Pro boundary: the free "right to gather" is why a host arrives at all, rather than being sold to.

- `docs/ui/pages/index/spec.md` - landing page and conversion content structure.
- `docs/product/search-discovery.md` - SEO/GEO discovery baseline.
- `docs/architecture/integration-guidelines.md` - external provider adapter, webhook, idempotency, retry, and retention rules.
- `docs/architecture/reporting-and-analytics.md` - analytics categories and tenant scoping.
- `docs/architecture/privacy-and-compliance.md` - consent, minimization, and compliance principles.
- `docs/architecture/feature-flags.md` - provider capability flag conventions.
- `docs/architecture/tenant-strategy.md` - tenant settings and tenant integration rules.
- `docs/ui/blueprints/telegram-experience.md` - Telegram channel interaction blueprint.
