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

Entirely bespoke markup (`.mn-*` classes in `NotificationsPage.razor.css`) — does not reuse `FlowFeed`/`FlowCard`/`.fd`/`.fd-item`, `FlowMasterDetail`, or any Settings-ring component. Day-grouped list (`.mn-day-heading` + `.mn-list` of `.mn-card` rows), a "mark all read" pill button in the header (shown only when `Ready` and at least one notification exists), and an unread dot per unread card. Each card is now a **drill-in** (#2864): the card body is a `.mn-card-open` button that, on tap, marks that one notification read and deep-links to the surface its subject lives on (`NotificationTarget.Resolve` → `/me/feed` («Актуальне») for booking/waitlist since #2903/#2907 folded `/me/bookings` into the feed, `/practitioner/collaborations` for `collaboration.invited`, `/calendar` for schedule digests, else no navigation); an unread card also carries an explicit per-item mark-read control (`.mn-card-mark`, the dot) that marks read WITHOUT navigating, alongside the header "mark all read".

## Behaviour

- Loads via `IPersonalNotificationsClient.GetMyNotificationsAsync(tenantId, actorId, ...)`, resolving `tenantId`/`actorId` from the authenticated user's claims (`FlowClaimTypes.TenantIdSnakeCase`/`TenantIdCamelCase`, `FlowClaimTypes.PlatformActorId`).
- Groups results by local calendar day (`GroupByDay`), newest-first within a day, with `Сьогодні`/`Вчора` labels for the two most recent days and a `d MMMM` date label otherwise.
- "Mark all read" (`MarkAllReadAsync`) calls `IPersonalNotificationsClient.MarkMyNotificationsReadAsync` then reloads the list; disabled while in flight (`_isMarkingRead`).
- **Tap a card** (`OnOpenAsync`, #2864): marks that one notification read via `IPersonalNotificationsClient.MarkOneReadAsync(actorId, notificationId)` (recipient-scoped server-side — a person can only mark read what was addressed to them), updates the local read state (`with { IsRead = true }`, no full refetch), then navigates to `NotificationTarget.Resolve(TemplateKey)` when it is non-null. The header bell's unread count reconciles from the server on its own 30 s poll (`MainLayout`). The explicit per-item control (`MarkReadOnlyAsync`) does the mark without the navigation.
- **Each row states what happened to its DELIVERY, and the channel name is said inside that sentence rather than beside it (#3672).** Until this, the meta row carried the bare channel name — `Telegram` — and nothing else. A reader takes that as *«we sent you this on Telegram»*, and it rendered identically when Telegram was precisely what had failed: a booking confirmation whose delivery was dead (`status=Failed`, retries exhausted, `failure_code=notification.recipient_not_resolved`) looked exactly like one that arrived. Seven such rows sat in one database unnoticed, because the surface carried nothing to notice them with — and this page is the only place a client learns of their booking at all, so it was the one surface telling them something untrue.
  - Four states, from `NotificationDto`: **delivered** (`Sent`), **failed for good**, **failed but retrying**, and **pending** (`Requested`, no dispatcher verdict yet). Pending is said as pending rather than shown as delivered — answering an unknown with a confident one is the whole defect.
  - **`Status == Failed` is NOT the failure test, and that distinction is the load-bearing part.** `MarkFailed` sets `Failed` on *every* failed attempt, retryable or not, so a row reading `Failed` may be a minute from arriving. Telling someone a notification never reached them, when it is about to, replaces one lie with another. The verdict comes from `WillRetry`, which the dispatcher already knew at the moment of failure and — until #3672 — announced only in a domain event and discarded from the row. The per-channel retry ceilings (Telegram 3, Email 5) live in the Web dispatchers and are deliberately **not** restated on this surface: a page that hard-coded them would drift the day either changes.

- Each row's headline (`.mn-template`) is `INotificationLabelResolver.Label(n.TemplateKey)` (#2907) — the **human, localized** label (`booking.confirmed` → «Бронювання підтверджено»), resolved through the SAME `Notifications.Type.*` vocabulary the «Сповіщення» feed cell and the preferences surface use, so one notification is never named two different ways. A raw dotted key never reaches the UI (§8): an unmapped key degrades to the generic «Сповіщення» title. Replaced the former `FormatTemplateKey` raw title-case.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Plain `MyNotifications.Loading` text, `aria-busy`, no skeleton. |
| identity/tenant missing | `State = Error` (claims couldn't be resolved) — same visual as a query failure, no distinct message. |
| query failure | `.mn-empty-state` with `role="alert"`, `MyNotifications.ErrorTitle` + `MyNotifications.ErrorBody` — **no retry action**, matches the pattern already flagged elsewhere in `/me/*` specs (`/me/bookings`, `/me/history`). |
| empty data | `.mn-empty-state` with `MyNotifications.EmptyTitle` + `MyNotifications.EmptyBody`. |

## Discrepancies / backlog

- ~~**`FormatTemplateKey` is a placeholder, not a real localized message.**~~ **RESOLVED (#2907)** — the headline now resolves through `INotificationLabelResolver` (shared with the «Сповіщення» feed cell), producing the human, localized label from the `Notifications.Type.*` vocabulary and never leaking a raw dotted key (§8). A new component test guards the §8 fallback (an unmapped key → generic title, never the raw key).
- **No error-state retry action** — same gap already documented on `/me/bookings`/`/me/history`; not re-derived in depth here.
- ~~**No drill-in** — a notification row is inert.~~ **RESOLVED (#2864)** — cards now tap-to-open (mark read + deep-link) with an explicit per-item mark-read control. One follow-up remains: the deep-link is **surface-level** (`/me/feed` for booking/waitlist since #2907/#2903, `/practitioner/collaborations`, `/calendar`), not the exact record — the notification's `CorrelationKey` is the source aggregate's id (BookingId / WaitlistEntry id / Collaboration id), so an exact `/me/event/{slotId}` link needs a cross-module id resolution deferred to its own task.
- **Entirely bespoke markup**, not reusing any existing list/card pattern (`FlowFeed`, `.me-card`, or the Settings ring's row style) — not necessarily wrong (this is a different kind of surface, see Purpose), but means any future list-pattern refresh (e.g. `component-canon.md` list-row conventions) won't automatically reach this page.
