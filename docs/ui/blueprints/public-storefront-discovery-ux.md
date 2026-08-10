# Public Storefront and Discovery UX

Trace IDs: TRC-PUBLIC-BOOKING-001
Related: #335

## Purpose

Define the public, unauthenticated storefront that lets customers discover a studio's services and start a booking: the storefront entry, service/class discovery, shareable links, SEO, and anti-spam. The booking flow itself, the public site information architecture, the practitioner page, and the event calendar are already specified; this document composes them and fills the storefront/discovery/sharing/SEO/abuse gaps rather than restating them.

## Composition — What Lives Where

| Concern | Owning spec |
|---|---|
| Booking flow, availability, waitlist, cancellation window | `docs/ui/blueprints/booking-flow-waitlist-availability.md` |
| Public practitioner/profile page + booking entry | `docs/ui/pages/p/[slug]/spec.md` |
| Public site navigation/IA, content pages, instructor listing, slug/URL structure | `docs/ui/pages/admin/content/spec.md` |
| Public event calendar | `docs/ui/blueprints/scheduling-wizard-and-event-calendar-blueprint.md` |
| Tenant branding tokens/limits | `docs/ui/design-policy.md` |
| **Storefront entry, service/class discovery, shareable links, SEO, anti-spam** | **this doc** |

## Storefront Model

- A tenant's public storefront is its bookable home under the tenant public namespace (slug structure owned by content-hub): a branded landing that surfaces who the studio is, what it offers, and a clear path to book.
- It aggregates existing public surfaces — practitioner/profile, content pages, event calendar — into one discoverable entry; it does not introduce a new content type.
- Entirely unauthenticated and tenant-branded; navigation visibility and data are scoped to that tenant only.

## Service & Class Discovery

- Visitors browse the studio's bookable offerings (services, classes, events) with filtering (type, date, instructor, location) and search.
- Each offering shows enough to decide — name, who, when/availability, price/entitlement-free — and a primary "Book" action that routes into the booking flow (`booking-flow-waitlist-availability.md`); full availability/waitlist logic is owned there.
- Empty/no-results and "fully booked → waitlist" states follow the patterns in the booking-flow and component-catalog specs.

## Shareable Booking Links

- Every bookable target (storefront, service, class, instructor, specific slot) has a canonical, shareable URL under the tenant public namespace (content-hub slug rules).
- A shared link deep-links straight to the target's booking entry; if the target is gone/unavailable, the link degrades gracefully to the nearest valid context (e.g. the service or storefront) with an explanation, never a dead error.
- Links carry Open Graph/preview metadata (see SEO) so shares render a branded card.

## Booking Entry, Confirmation, Cancellation

- The storefront only routes into the booking flow; confirmation, cancellation, and rescheduling UX are owned by `booking-flow-waitlist-availability.md`.
- Guest vs account: a visitor may begin booking without an account; account creation/sign-in is requested at the point the flow requires identity, preserving entered input (per the validation/state rules in `docs/ui/contracts/frontend-architecture-and-client-experience.md`).

## Tenant Branding on Public Pages

- Public pages render the tenant's branding (logo, theme, product language) within the design-system limits (`design-policy.md`); branding assets are used for identity, not as functional command icons.
- The platform identity stays subordinate to the studio's brand on its storefront.

## SEO

- Each public page sets a meaningful title and meta description; offerings expose structured data (e.g. service/event schema) so they are eligible for rich results.
- Shareable URLs expose Open Graph/Twitter card metadata for branded link previews.
- A per-tenant sitemap lists public, indexable pages; non-public/authenticated routes are excluded; canonical URLs follow the content-hub slug structure to avoid duplicates.
- Indexing is opt-out-able per tenant (tenant privacy/SEO settings, see `docs/ui/blueprints/settings-ux.md`).

## Anti-Spam & Abuse Protection

- Public booking creation and other anonymous writes are rate-limited per the platform anonymous rate-limit policy (Web `SecurityExtensions` anonymous limiter); abusive volume is throttled, not silently dropped.
- Guest bookings require a lightweight verification (e.g. email/phone confirmation) before they consume capacity, to deter fake holds.
- Bot mitigation (honeypot/challenge) guards public forms without harming accessibility; challenges are keyboard- and screen-reader-operable.
- Repeated cancellations/no-shows from a guest identity are flagged for the studio (policy owned by booking/attendance), not enforced in the UI.

## States & Accessibility

- Loading, empty, fully-booked/waitlist, and error states reuse the booking-flow and `frontend-architecture-and-client-experience.md` patterns.
- Public pages meet the accessibility/responsive baseline (`accessibility-responsive.md`) and work one-handed on mobile.

## Follow-Up Implementation Tasks

- Build the tenant storefront entry that aggregates profile + offerings + calendar under the public namespace.
- Build service/class discovery (browse/filter/search) routing into the existing booking flow.
- Implement canonical shareable links with graceful degradation and Open Graph metadata.
- Add per-page SEO (titles, meta, structured data, sitemap, indexing opt-out).
- Add anonymous-write rate limiting + guest verification + bot mitigation to public booking.

## References

- `docs/ui/blueprints/booking-flow-waitlist-availability.md`
- `docs/ui/pages/p/[slug]/spec.md`
- `docs/ui/pages/admin/content/spec.md`
- `docs/ui/blueprints/scheduling-wizard-and-event-calendar-blueprint.md`
- `docs/ui/design-policy.md`
- `docs/ui/blueprints/settings-ux.md`
- `docs/ui/contracts/frontend-architecture-and-client-experience.md`
- `docs/architecture/search-strategy.md`
