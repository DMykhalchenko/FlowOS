# My bookings (`/me/bookings`) — page spec

| field | value |
|---|---|
| **Route** | `/me/bookings` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Student/MyBookingsPage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | **Redirect** → `/me/feed` (the ring's «Актуальне») |
| **Board** | `canvas/Booked.html`, `canvas/BookedSheet.html`, `canvas/ActualSoon.html`, `canvas/Offline.html`, `canvas/DeskBooked.html`, `canvas/CancelDone.html`, `canvas/ConfirmCancel.html`, `canvas/WalletPass.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | feed-spec §8 · component-canon §6a |
| **Status** | folded into the feed-ring (#2903) |

## Purpose

**Folded (#2903, ratifies #2061 / smith 2026-07-06).** The upcoming-bookings list is no longer a
standalone `.me-tabs` page. A student's own confirmed bookings are **already** the future half of
«Актуальне» (`DefaultActiveFeedStore.ActualAsync` merges the own-commitments source above «зараз»
with tracked open slots), so the data has a home in the ring; a second dedicated list was the
duplicate the fold removes. The route survives **only as a redirect** to `/me/feed` so inbound
links (notifications' `booking`/`waitlist` deep-links, `NotificationTarget.cs`) keep resolving.

The `.me-tabs` layer this page hand-rolled — a third navigation surface (five English destinations)
competing with the dock and the feed-ring on the same screen — is deleted entirely, not re-homed
into a shared strip: the layer goes away, the dock and the ring are the navigation.

## Component inventory

None — the page is a redirect (`OnInitialized` → `Nav.NavigateTo("/me/feed", replace: true)`),
renders no markup. The former `.me-tabs`/`.me-card` vocabulary and this page's `.razor.css` are gone.

## Behaviour

- On init, redirects to `/me/feed` (replace, so it leaves no back-button trap). No auth/tenant
  resolution of its own — the destination handles it.

## Required states (page-canon §8)

Not applicable — a redirect has no states. The bookings themselves render inside «Актуальне», which
carries the feed's own empty/loading/error handling (feed-spec §8).

## Discrepancies / backlog

- None. Superseded IA note (2026-07-02, "genuine standalone list page") is retired by #2903.
