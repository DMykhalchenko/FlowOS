# UI Documentation Map

Trace IDs: TRC-UI-BLUEPRINT-001
Related: #320

## Purpose

This folder defines the Web UI blueprint for FlowOS before frontend screen implementation.

The UI documentation is implementation-facing. Product and architecture sources remain authoritative for product intent, tenant rules, authorization, and domain behavior.

## Documentation Ownership

| Area | Source |
|---|---|
| Personas and journeys | `docs/product/personas-and-workflow-journeys.md` |
| Product IA and route groups | `docs/product/information-architecture.md` |
| Brand and visual assets | `docs/product/branding.md` |
| Design tokens and product language | `docs/ui/design-system.md` |
| Page behavior blueprint | `docs/ui/page-specifications.md` |
| Booking flow, waitlist, and availability UX | `docs/ui/booking-flow-waitlist-availability.md` |
| Scheduling wizard and public event calendar UX | `docs/ui/scheduling-wizard-and-event-calendar-blueprint.md` |
| Admin/practitioner calendar and hoteling UX | `docs/ui/calendar-hoteling-spec.md` |
| Content hub, instructor pages, and tenant public site UX | `docs/ui/content-hub-ux-blueprint.md` |
| Content engagement (feed, instructor blogs, articles, distribution) | `docs/ui/content-engagement-experience.md` |
| Knowledge progression and learning paths | `docs/ui/knowledge-progression-experience.md` |
| Public storefront, discovery, and shareable booking links | `docs/ui/public-storefront-discovery-ux.md` |
| Feedback, reviews, and satisfaction | `docs/ui/feedback-reviews-experience.md` |
| Onboarding, setup wizard, and first-run UX | `docs/ui/onboarding-first-run-blueprint.md` |
| Industry templates, presets, and starter profiles | `docs/ui/industry-templates-presets.md` |
| Reusable component catalog | `docs/ui/component-catalog.md` |
| Settings and configuration (account + studio) | `docs/ui/settings-ux.md` |
| Platform administration & operations console | `docs/ui/platform-admin-console-ux.md` |
| Auth and authorization UX | `docs/ui/authentication-authorization.md` |
| Privacy, consent, and legal UX | `docs/ui/privacy-consent-legal-ux.md` |
| Cross-channel Web/Telegram UX | `docs/ui/cross-channel-experience.md` |
| Telegram conversational UX | `docs/ui/telegram-experience.md` |
| Notifications and communication preferences | `docs/ui/notifications-ux.md` |
| Billing and subscription (studio→platform) | `docs/ui/billing-subscription-ux.md` |
| Reporting and business intelligence experience | `docs/ui/reporting-bi-experience.md` |
| Data access and UI state patterns | `docs/ui/data-access-patterns.md` |
| Frontend architecture, interaction patterns, validation, motion, and client state | `docs/ui/frontend-architecture-and-client-experience.md` |
| Mobile workspace navigation (icon rail + drawer) | `docs/ui/mobile-navigation.md` |
| Mobile and PWA experience | `docs/ui/mobile-pwa-experience.md` |
| Packaging, pricing, plans, and entitlement UX | `docs/ui/packaging-pricing-entitlement-ux.md` |
| Gamification, rewards, and engagement framework | `docs/ui/gamification-framework.md` |
| Loyalty, ranks, and rewards | `docs/ui/loyalty-rewards-experience.md` |
| Accessibility and responsive baseline | `docs/ui/accessibility-responsive.md` |

## Blueprint Rules

- UI pages call application/API contracts; they do not contain business rules.
- Tenant-owned UI data is scoped by active tenant context and must not be cached globally.
- Navigation visibility is not authorization; direct routes still require server-side policy checks.
- Public website components are custom and tenant-branded.
- Admin/client areas use FlowOS-wrapped Radzen components where appropriate.
- Documentation must list route, purpose, primary actions, states, data dependencies, permissions, and follow-up implementation tasks for future screens.

## Follow-Up Implementation Slices

- Build app shell and tenant-aware layout.
- Build auth pages and route guards.
- Build Telegram account-linking and cross-channel action recovery.
- Build Telegram commands, message templates, confirmations, and notification preferences.
- Build the tenant onboarding setup wizard, first-run experience, and sample-data flow.
- Build role-specific dashboard entry points.
- Build paginated list page templates.
- Build command forms and validation summary patterns.
- Build admin screens for tenant management and audit.
- Build client booking, membership, payment, and notification pages.
