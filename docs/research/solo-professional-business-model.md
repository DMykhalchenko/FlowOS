# Research: Solo Professional & Venue-Rental Business Model

Trace IDs: TRC-SOLO-PROFESSIONAL-001
Related: #374

## Objective

Evaluate whether FlowOS should support a dedicated operating model for single-person businesses — independent trainers, coaches, instructors, tutors, consultants, therapists — who may rent facilities and operate without owning a studio, and assess the impact on domain, scheduling, booking, billing, public booking, loyalty, notifications, and tenant architecture.

## Business-Model Analysis

- The market beyond multi-staff studios is large: personal trainers, yoga/dance/martial-arts instructors, tutors, consultants, therapists, and venue-independent specialists.
- These users typically have **no rooms or staff to manage**; their scarce resource is **their own time**, and their venue is often **rented by the hour** or the client's location.
- **Product-fit is strong and already partly built:** FlowOS is *practitioner-first* by design (`docs/architecture/domain/practitioner-first-blueprint.md`) — `PractitionerProfile` is platform-owned (`IPlatformOwned`) and portable across studios, with a TrustLedger and StudioCollaboration model. A Solo Professional is the degenerate case of that model: a practitioner who is also their own tenant.

## Research Questions — Findings

| Question | Finding |
|---|---|
| Dedicated "Solo Professional" profile required? | **Yes, as a tenant *profile/template*, not a separate architecture.** A solo tenant = one owner-practitioner, rooms optional. |
| Can the current tenant model support it without extra complexity? | **Yes.** A solo tenant is a normal tenant with one StudioOwner who is also the sole practitioner; no new tenancy axis needed. |
| Support venue-rental workflows? | **Yes, lightweight:** model venue as an optional, possibly external/rented resource and (optionally) a cost, not a managed room with hoteling. |
| Trainer availability as the primary scheduling resource? | **Yes for solo:** the practitioner's availability is the bookable resource; room/space becomes optional rather than central. |
| Studio vs Solo workflow differences? | See matrix below — mostly *simplification* (fewer roles, no room management), not divergence. |
| Onboarding differences? | A "Solo" industry template (#345): skip staff/rooms, set up services + personal availability + public page fast. |
| Billing/pricing differences? | A Solo plan tier (lower limits, single-seat) within the existing packaging model (#332). |
| Public-booking differences? | The personal storefront/booking page (#335) keyed to the practitioner rather than a multi-instructor studio. |
| Loyalty/engagement opportunities? | Same loyalty model (#354) scoped to one practitioner's clients. |

## Studio vs Solo Professional — Workflow Comparison

| Dimension | Studio | Solo Professional |
|---|---|---|
| Roles | Owner, Admin, Receptionist, Instructors | Owner = sole practitioner (others optional) |
| Primary scheduling resource | Rooms/classes + instructors | The practitioner's availability |
| Venue | Owned rooms, hoteling | Optional / rented-by-hour / client location |
| Onboarding | Full setup (staff, rooms, schedule) | Fast: services + availability + public page |
| Public booking | Multi-instructor studio storefront | Personal practitioner storefront |
| Billing | Studio plan | Solo plan tier |
| Loyalty/reporting | Across staff & services | Scoped to one practitioner |

The Solo workflow is a **subset/simplification** of the Studio workflow — strong reuse, low divergence.

## Domain Impact Analysis

- **No new bounded context required.** Reuse Tenant + the practitioner-first context. A solo tenant binds its StudioOwner to a `PractitionerProfile`.
- **Scheduling:** make the bookable resource configurable — practitioner-availability-first for solo, room/class-first for studios. The scheduling/booking blueprint already centers practitioner schedules (`scheduling-booking-blueprint.md`), so the gap is small.
- **Venue-rental:** an optional resource/cost concept; avoid full facility/hoteling management for solo (scope guard — don't over-build).
- **Public booking / loyalty / notifications:** reuse #335 / #354 / #334 unchanged, keyed to the single practitioner.
- **Billing:** a Solo plan tier in packaging (#332/#343) — no billing-architecture change.

## Recommendations

- **Tenant model:** support Solo Professional as a **tenant profile + industry template** on the existing tenant architecture; do not introduce a separate tenancy model.
- **Packaging:** add a **Solo plan tier** (single-seat, lower limits) within the existing entitlement model.
- **Scheduling:** make the primary bookable resource configurable (practitioner availability vs room) so solo and studio share one engine.
- **Venue-rental:** implement only a lightweight optional venue/resource concept; defer full venue management.

## Roadmap Recommendation

- **Phase 1 (low cost, high fit):** Solo onboarding template (#345) + Solo plan tier + practitioner-availability-first scheduling toggle + personal storefront. Mostly configuration over existing capabilities.
- **Phase 2 (if validated):** lightweight venue-rental resource/cost, and any solo-specific reporting.
- **Decision:** proceed — the practitioner-first foundation makes Solo support high-fit and low-architecture-risk; validate demand with Phase 1 before deeper investment. File Phase-1 features off this research.

## References

- `docs/architecture/domain/practitioner-first-blueprint.md`
- `docs/architecture/tenant-strategy.md`
- `docs/ui/blueprints/scheduling-wizard-and-event-calendar-blueprint.md`
- `docs/ui/_drafts/industry-templates-presets.md`
- `docs/ui/blueprints/packaging-pricing-entitlement-ux.md`
- `docs/ui/blueprints/public-storefront-discovery-ux.md`
- `docs/ui/blueprints/loyalty-rewards-experience.md`
