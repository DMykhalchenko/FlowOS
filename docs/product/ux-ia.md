# UX and IA Baseline

Trace ID: TRC-PRODUCT-UX-IA-001

> **⚠️ SUPERSEDED — historical (2026-07-08, #1851).** The IA source this baseline points
> to (`information-architecture.md`) is itself superseded. **Current-truth IA/navigation is
> [`information-architecture-and-navigation.md`](information-architecture-and-navigation.md)
> (TRC-IA-NAV-001)** + the three-layer shell (`docs/ui/page-canon.md`, TRC-SHELL-001). Personas
> remain in `docs/product/personas-human-first.md`. Retained for history; do not derive new
> decisions from this file.

## Core Rule

User personas and workflow journeys are defined in `docs/product/personas-human-first.md`. Information architecture and navigation rules are defined in `docs/product/information-architecture-and-navigation.md` (TRC-IA-NAV-001, current-truth). Future page, navigation, and component decisions must derive from those journeys before optimizing individual screens.

FlowOS public website must be custom and branded.

Do not use generic template-like public pages.

All UI surfaces must support mobile devices and different screen sizes.

All UI surfaces must support both light and dark themes.

Modal windows are prohibited as a primary interaction pattern.

Avoid dropdown-heavy UX; prefer clearer alternatives (segmented controls, radio groups, searchable lists, dedicated selection pages).

Public website UX must support SEO/GEO discoverability requirements.

## Public Website Pages

- Landing
- About
- Classes
- Schedule
- Instructors
- Prices
- Gallery (Photo/Video)
- Contact
- FAQ
- Booking
- Payment Result
- Privacy Policy
- Terms of Service

## Landing Experience Guideline

- landing should use modern visual storytelling patterns, not static template blocks
- parallax and scroll-driven sections are recommended where they improve brand perception
- use motion deliberately (hero reveal, section transitions, depth effects), without UX overload
- prioritize performance, mobile smoothness, and accessibility for all visual effects
- provide graceful fallback for reduced-motion users and low-power devices

## Client Area Pages

- Profile
- Bookings
- Memberships
- Payments
- Rewards
- Achievements
- Orders
- Notifications / Reminders Center

## Admin Area Pages

- Dashboard
- CRM
- Schedule
- Classes
- Instructors
- Memberships
- Attendance
- Payments
- Products
- Orders
- Analytics
- Settings
- Media Gallery Management (Photo/Video)

## Media Gallery Guideline

- public website should support optional photo/video gallery sections
- gallery content must be tenant-managed from admin area
- optimize media for web delivery (responsive sizes, lazy loading, compression)
- provide mobile-friendly playback and accessibility-friendly captions/alt text where applicable

## User Engagement Guideline

- provide reminder and interaction touchpoints in the client experience
- support actionable reminders (for example: confirm booking, renew membership, complete payment)
- keep interaction tone clear, helpful, and non-spammy

## Responsive and Theme Guideline

- design for mobile-first behavior with smooth scaling to tablet and desktop
- support common breakpoints and adaptive layout behavior across screen sizes
- support both light and dark themes with consistent brand identity
- ensure accessible contrast and readable typography in both themes
