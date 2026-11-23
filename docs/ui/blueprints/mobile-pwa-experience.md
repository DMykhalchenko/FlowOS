# Mobile and PWA Experience

Trace IDs: TRC-MOBILE-PWA-001
Related: #349

## Purpose

Define the mobile and Progressive Web App experience: how FlowOS behaves on small screens, installs as a PWA, and degrades on poor networks. Mobile navigation, responsive baseline, cross-channel handoff, and notifications are owned by their specs; this document composes them and fills the PWA-specific gaps (install, manifest, offline, push readiness).

## Composition

| Concern | Owning spec |
|---|---|
| Mobile workspace navigation (icon rail + drawer) | `docs/ui/contracts/mobile-navigation.md` |
| Responsive breakpoints, mobile behavior, visual stability | `docs/ui/contracts/accessibility-responsive.md` |
| Telegram ↔ Web handoff | `docs/ui/blueprints/cross-channel-experience.md`, `docs/ui/blueprints/telegram-experience.md` |
| Notifications (incl. push surface) | `docs/ui/blueprints/notifications-ux.md` |
| Auth flow | `docs/ui/contracts/authentication-authorization.md` |
| Booking/schedule flows | `docs/ui/blueprints/booking-flow-waitlist-availability.md`, `docs/ui/blueprints/scheduling-wizard-and-event-calendar-blueprint.md` |
| **PWA install, manifest, icons, offline, push readiness, mobile-specific behavior** | **this doc** |

## Mobile Layout & Navigation

- The authenticated shell uses the icon rail + drawer below 760px (`mobile-navigation.md`); content is single-column with no page-level horizontal scroll (#642).
- Public/booking surfaces follow the responsive baseline and work one-handed; primary actions sit within thumb reach.

## PWA Install Experience

- FlowOS is installable as a PWA; an unobtrusive, dismissible install prompt is offered after a meaningful engagement signal (not on first paint), never blocking content.
- Installed, it launches standalone (no browser chrome) to the workspace or last route; a studio-branded splash/icon is shown.

## App Manifest Requirements

- A web app manifest declares name/short_name, start_url (workspace), scope, display `standalone`, theme/background colors from the washi tokens (`design-policy.md`), and orientation `any`.
- Manifest is served same-origin (CSP-compatible); no externally-hosted manifest assets.
- Because orientation is `any`, the shell must survive rotation both ways (#6391): the viewport meta declares `viewport-fit=cover`, `html` pins `text-size-adjust: 100%` so WebKit does not inflate text in landscape, and `body` / `.flow-shell` pad `env(safe-area-inset-left|right)` so landscape content clears the notch. Held by `IosRotationShellGuardTests`; the rotation itself is verified on a device.

## Icon Requirements

- Maskable + standard icons at the required PWA sizes (192/512 and maskable variants), plus an Apple touch icon, derived from the FlowOS seal/brand. App/launcher icons are brand assets — distinct from in-UI functional glyphs (which come from `FlowIcon`, per `design-policy.md`).

## Offline & Degraded-Network Behavior

- A service worker caches the app shell and static assets so the shell loads offline; data requests degrade gracefully — cached reads where safe, clear "you're offline" state for writes (no silent data loss).
- The shell cache belongs to one asset version and answers only for that version: a request pinned to a different `?v=` goes to the network, so after a deploy the outgoing worker cannot hand the new build's markup the previous build's CSS/JS (#6244).
- Tenant-owned data is never served cross-tenant from cache; the cache is scoped/cleared on tenant switch and sign-out (consistent with `data-access-patterns.md`).
- **Cache Storage holds no user data, ever** (#3839). The one exception on the device is the opt-in snapshot of the person's own schedule of ADR-0031: an IndexedDB database written by the page (not the worker), off by default per device, keyed by actor, at most seven days and never past the session bound, deleted at sign-out, at a different actor, at a space switch and when switched off; it holds no money, no other people's data and no access links, and the band says «збережене» only while a fresh snapshot exists. Until its implementation ships (`Release.Pwa.OfflineSnapshot`) the band does not say it.
- Mutations attempted offline are blocked with a retry-when-online affordance, not optimistically confirmed (payments/bookings must reconcile from server state).

## Push Notification Readiness

- The PWA is structured to support web push as a future channel within the notification model (`notifications-ux.md`): permission is requested contextually (after the user opts into a push-eligible category), never on load.
- Push respects the same consent, quiet-hours, and critical-bypass rules as other channels; declining push never drops required transactional delivery on remaining channels.

## Mobile Authentication

- Sign-in/registration are already responsive (`authentication-authorization.md`); on mobile, inputs use correct input types/autocomplete, and the installed PWA keeps the session across minimize and relaunch: every door issues a persistent cookie, 30 days sliding (DEC-174, `SessionLifetime`). A session cookie would not do — the OS reclaims the PWA's webview on minimize and takes it with it.

## Mobile Booking & Schedule

- Booking and schedule flows render in the mobile layout with the same states; multi-step flows (wizard) adapt to one-column with sticky primary actions, per the scheduling/booking specs.

## Telegram ↔ Mobile-Web Handoff

- Deep links from Telegram open the corresponding mobile-Web route (or the installed PWA) and resume context; the handoff and identity binding are owned by `cross-channel-experience.md` / `telegram-experience.md`.

## Follow-Up Implementation Tasks

- [x] Add the web app manifest + maskable/touch icons and standalone launch (#3838).
- [x] Add a service worker for app-shell caching + offline/degraded states with tenant-scoped cache
  invalidation (#3839). Tenant-scoping is structural: the worker only ever caches a fixed,
  tenant-agnostic static-asset allowlist (`service-worker.js`) — no page navigation, no API/data GET,
  and no non-GET request is ever cached, so there is no tenant data in the cache to leak. Sign-out
  still purges every cache as defense-in-depth.
- [x] Add the contextual, dismissible install prompt (#3840). Shown only after a named engagement
  signal (≥2 in-app navigations this circuit, never a timer) and a captured `beforeinstallprompt`
  event; dismissal is a 14-day floor via `localStorage`, permanent once `appinstalled` fires. Canon:
  `docs/ui/components/InstallPrompt/spec.md`, component-canon §13.
- [x] Prepare web-push wiring behind the notification consent/quiet-hours model (#3841).

## References

- `docs/ui/contracts/mobile-navigation.md`
- `docs/ui/contracts/accessibility-responsive.md`
- `docs/ui/blueprints/notifications-ux.md`
- `docs/ui/blueprints/cross-channel-experience.md`
- `docs/ui/contracts/data-access-patterns.md`
- `docs/ui/design-policy.md`
- `docs/ui/contracts/frontend-architecture-and-client-experience.md`
