# Membership plans (`/admin/memberships/plans`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/memberships/plans` — **a redirect, not a screen**. The plan forms (`/admin/memberships/plans/new`, `/admin/memberships/plans/{PlanId:guid}/edit`) are their own route — a create/edit surface is a form, and a form is not folded (page-canon §6). |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Memberships/MembershipPlansListPage.razor` (a redirect: `OnInitialized` → `/me/feed?group=memberships&view=plans` since #6267; the older `?group=membership-plans` form still resolves through `FeedGroupPolicy`'s permanent alias) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the surface is a **feed cell**, not a page |
| **Canon** | [`../../../me/feed/spec.md`](../../../me/feed/spec.md) → «Види абонементів» · page-canon §6 · component-canon → *FlowFeedItem* (the no-time row law) |
| **Status** | new (#3731) — there is no retired screen to fold; `MembershipPlan` (#3729) shipped with no admin surface at all. |

## What this route is

**Nothing renders here.** `/admin/memberships/plans` redirects to the **«Види» sub-view of the «Абонементи» cell** (a sibling cell «Види абонементів» until #6267 — component-canon §6a-subview) — the studio's sellable `MembershipPlan` catalog. Distinct from **«Абонементи»** (`/admin/memberships`, #2529), which lists memberships already *issued* to clients from a plan: a plan is the offer, a membership is one purchase of it.

## The cell with no time — same shape as «Товари» (#2512)

`MembershipPlanDto` carries a name, a visit count (or unlimited flag), a validity-day span, a price, and an active flag — **and not one timestamp**. So this cell is built directly on the ratified «Товари» precedent rather than re-deriving the no-time-axis case: `IFeedItem.HasTime` is `false`, `FlowCard` renders no clock.

- **What orders the cell: attention.** A **withdrawn** plan (`IsActive == false`) sits **above «зараз»** — the operator has yet to deal with it, whether that means re-activating it or leaving it retired on purpose. Active plans sit below, alphabetical within each half.
- **What bounds it: the catalogue itself.** A studio authors a handful of plans (the market's own shape — "4, 8, 12 visits", per #3642); there is no clock to window by, so the cell loads the tenant's whole plan set and the feed's search filters it.

## Where each capability went

| Capability | Where |
|---|---|
| list plans, active or withdrawn | the **drum**, ordered by attention |
| create a plan | a **group-level trigger** on the cell → `/admin/memberships/plans/new` |
| edit a plan | the row's own next-move — tapping a row navigates straight to `/admin/memberships/plans/{id}/edit`, same as «Товари» (no detail sheet) |
| activate / withdraw a plan | a **Status** segmented field on the edit form (`SetMembershipPlanActiveCommand`) — not a dock action, mirroring «Товари»'s own available/hidden toggle exactly |

## Discrepancies / backlog

- Withdrawing a plan does **not** revoke memberships already issued from it (`MembershipPlan.Deactivate`, by design) — the row's status label speaks only to future sale, never to what clients already hold.
- Anything else about the plan catalog surface belongs in [`pages/me/feed/spec.md`](../../../me/feed/spec.md).
