# My notifications (`/me/notifications`) — page spec

| field | value |
|---|---|
| **Route** | `/me/notifications` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Notifications/NotificationsPage.razor` |
| **Layout** | MainLayout (root `_Imports.razor`, no override) — despite the `/me/` prefix this is **not** a `StudentMeLayout` page: no `.me-tabs` strip, no facet-specific chrome. It lives in `docs/ui/pages/me/` only because the *URL path* starts with `/me/`, matching every other `docs/ui/pages/**` directory (path-based); `docs/ui/sitemap.md` groups it under "Top-level authenticated — MainLayout" (layout-based) alongside `/calendar` and `/discover` — the two grouping schemes disagree here on purpose, do not "fix" the sitemap placement to match the folder. |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | Bell/inbox — a personal notification list, not a Feed (§ below) and not a Settings ring tab. |
| **Mockup** | `./mockup.html` |
| **Эталон** | N/A |
| **Status** | scaffolded — spec written retroactively (2026-07-11), page already shipped |

## Purpose

The bell icon in `MainLayout.razor`'s top-bar (`<a href="/me/notifications">`, `FlowIcon Name="bell"`) opens the current actor's own notification list — `RecipientRef`-filtered, not the tenant-wide admin queue (`/admin/notifications`, a different page entirely). Shipped via #1964 ("Notifications: personal in-app surface"), whose own acceptance criteria explicitly call for "a non-admin-gated route/page" — a standalone page was the deliberate, ratified shape, not an oversight.

**Why a standalone page and not a Стрічка feed group.** `page-canon.md:77` states the general architectural principle that domain modules (CRM, Bookings, Payments, Memberships, Notifications) are "projection providers into the feed — not standalone table screens." Notifications *is* one of the modules named there — but the principle describes *domain events* (a booking confirmed, a membership expiring) projecting into Стрічка as actionable next-move items; it does not require the *notification-delivery-record inbox itself* to be presented as a feed. A bell → dedicated inbox is the standard, distinct pattern from an activity feed (the inbox is a record of *what was sent to you*, not *what needs your attention now*), and #1964's acceptance criteria ratify it explicitly. Not a discrepancy.

## Component inventory

Entirely bespoke markup (`.mn-*` classes in `NotificationsPage.razor.css`) — does not reuse `FlowFeed`/`FlowCard`/`.fd`/`.fd-item`, `FlowMasterDetail`, or any Settings-ring component. Day-grouped list (`.mn-day-heading` + `.mn-list` of `.mn-card` rows), a "mark all read" pill button in the header (shown only when `Ready` and at least one notification exists), and an unread dot (`.mn-unread-dot`) per unread card. No drill-in — tapping a card does nothing (no `OnOpen`/click handler at all); the list is read-only display plus the single mark-all-read action.

## Behaviour

- Loads via `IPersonalNotificationsClient.GetMyNotificationsAsync(tenantId, actorId, ...)`, resolving `tenantId`/`actorId` from the authenticated user's claims (`FlowClaimTypes.TenantIdSnakeCase`/`TenantIdCamelCase`, `FlowClaimTypes.PlatformActorId`).
- Groups results by local calendar day (`GroupByDay`), newest-first within a day, with `Сьогодні`/`Вчора` labels for the two most recent days and a `d MMMM` date label otherwise.
- "Mark all read" (`MarkAllReadAsync`) calls `IPersonalNotificationsClient.MarkMyNotificationsReadAsync` then reloads the list; disabled while in flight (`_isMarkingRead`).
- Each row's headline (`.mn-template`) is `FormatTemplateKey(n.TemplateKey)` — the raw dot-namespaced template key (e.g. `booking.confirmed`) title-cased and `·`-joined into a readable-ish string ("Booking · Confirmed"), **not** a localized human sentence. See Discrepancies.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain `MyNotifications.Loading` text, `aria-busy`, no skeleton. |
| identity/tenant missing | `State = Error` (claims couldn't be resolved) — same visual as a query failure, no distinct message. |
| query failure | `.mn-empty-state` with `role="alert"`, `MyNotifications.ErrorTitle` + `MyNotifications.ErrorBody` — **no retry action**, matches the pattern already flagged elsewhere in `/me/*` specs (`/me/bookings`, `/me/history`). |
| empty data | `.mn-empty-state` with `MyNotifications.EmptyTitle` + `MyNotifications.EmptyBody`. |

## Discrepancies / backlog

- **`FormatTemplateKey` is a placeholder, not a real localized message.** Every notification renders its raw `TemplateKey` mechanically title-cased (`booking.confirmed` → "Booking · Confirmed") instead of a proper human-readable, localized notification sentence (e.g. "Ваше заняття підтверджено"). This is the only content a user actually reads on this page, so it's the highest-value gap here — worth a dedicated follow-up once more than one or two template keys exist in practice (today: `booking.confirmed`, per `RequestNotification`'s first concrete trigger, #2361).
- **No error-state retry action** — same gap already documented on `/me/bookings`/`/me/history`; not re-derived in depth here.
- **No drill-in** — a notification row is inert (no navigation to the thing it's about, e.g. tapping a booking-confirmed row doesn't open that booking). May be intentional for a first cut; worth confirming against future notification types before treating as settled.
- **Entirely bespoke markup**, not reusing any existing list/card pattern (`FlowFeed`, `.me-card`, or the Settings ring's row style) — not necessarily wrong (this is a different kind of surface, see Purpose), but means any future list-pattern refresh (e.g. `component-canon.md` list-row conventions) won't automatically reach this page.
