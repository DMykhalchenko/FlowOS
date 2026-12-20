# My membership (`/me/membership`) — page spec

| field | value |
|---|---|
| **Route** | `/me/membership` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Student/MyMembershipPage.razor` |
| **Layout** | StudentMeLayout (`Student/_Imports.razor`) |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Archetype** | **Redirect** → `/me/profile` (membership is a fact-row on the profile) |
| **Board** | `canvas/Memberships.html`, `canvas/BuyPlan.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | page-canon §5a · component-canon §6a (AssistRow, `Static`) |
| **Status** | folded onto the profile (#2903) |

## Purpose

**Folded (#2903, ratifies #2061 / smith 2026-07-06).** Unlike bookings/history, a membership is a
**single nullable object with no time axis** — a 0-1-row feed cell would lie about the axis (the
same rule that keeps Товари/Сторінки off the ring). So it does **not** dissolve into «Актуальне»; it
**moves** onto the student profile as a static **fact-row**, and `/me/membership` survives **only as
a redirect** to `/me/profile` to preserve inbound links.

## Component inventory

None on this route — it is a redirect (`OnInitialized` → `Nav.NavigateTo("/me/profile", replace:
true)`). The membership itself renders on `/me/profile` as one `AssistRow` per active studio
membership with `Static="true"` (component-canon §6a — the fact row: it states something true and
offers nothing to press, because there is nothing to change from that row):

- **Populated:** `Абонемент · N візитів · до D MMM` (studio name as the context eyebrow). A student
  can hold one membership per studio (the read is cross-tenant), so 1..n fact-rows. No Web
  client serves that read today: `IStudentMembershipClient` was deleted (#8682) because nothing called it, so wiring
  this row is new work.
- **Empty:** a single navigable `AssistRow` (not `Static`) linking to `/discover` — «Абонемента ще
  немає · Знайти студію». It is a real row with a home, never a lone hint stranded under the hero.

The `.me-tabs`/`.me-card--membership` vocabulary and this page's `.razor.css` are deleted.

## Behaviour

- On init, redirects to `/me/profile` (replace). The profile fetches the active memberships
  (`GetActiveMembershipsAsync`) and renders the fact-row(s) / empty affordance.

## Required states (page-canon §8)

Not applicable to the redirect. The profile owns the membership fact-row's populated/empty states.

## Discrepancies / backlog

- None. Superseded IA note (2026-07-02, "standalone `.me-tabs` page") is retired by #2903.
