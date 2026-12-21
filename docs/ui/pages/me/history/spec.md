# My history (`/me/history`) — page spec

| field | value |
|---|---|
| **Route** | `/me/history` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Student/MyHistoryPage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | **Redirect** → `/me/feed` (the ring's «Актуальне» scroll-back) |
| **Board** | `canvas/Learning.html`, `canvas/Achievements.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | feed-spec §8 · component-canon §6a |
| **Status** | folded into the feed-ring (#2903) |

## Purpose

**Folded (#2903, ratifies #2061 / smith 2026-07-06).** Past bookings are **already** «Актуальне»'s
scroll-back: `DefaultActiveFeedStore.ActualAsync` includes the student's own past confirmed
commitments below «зараз» (its own comment names this "the real past week below «зараз» — the
scroll-back that is «Історія»"). The standalone `.me-tabs` history list duplicated that half of the
ring, so it is removed; the route survives **only as a redirect** to `/me/feed` to preserve inbound
links.

## Component inventory

None — the page is a redirect (`OnInitialized` → `Nav.NavigateTo("/me/feed", replace: true)`),
renders no markup. The former `.me-tabs`/`.me-card` vocabulary and this page's `.razor.css` are gone.

## Behaviour

- On init, redirects to `/me/feed` (replace). Scroll-back to attended/cancelled classes happens
  inside «Актуальне» below the «зараз» axis.

## Required states (page-canon §8)

Not applicable — a redirect has no states. Past rows render inside «Актуальне» (feed-spec §8).

## Discrepancies / backlog

- None. Superseded IA note (2026-07-02, "standalone list page") is retired by #2903. The binary
  attended/cancelled status collapse noted before now lives with «Актуальне»'s row projection.
