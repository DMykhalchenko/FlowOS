# Memberships (`/admin/memberships`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/memberships` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Memberships/MembershipListPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-FEED-PROJECTION-001 |
| **Status** | scaffolded — spec pending → this pass |

> ⚠ **This surface is slated to FOLD into the Стрічка ring (#2473, smith 2026-07-11).** The `/admin/*` exception that licensed a dedicated management screen is retired: a management **list** is a **feed cell** (drum + `FlowCard` + item-open, next-move on the dock), and this route survives as a **redirect** — the same resolution `/practitioner/{spaces,payments,trust,calendar}` already took. Bulk operations move to a **selection-mode toggle** on the drum; volume is handled by **narrowing the window** (a date range), not by scaling a client-side filter. See page-canon §6 → *route → flow collapse*.
>
> **What that means for this spec:** it documents the surface **as it ships today** and stays accurate until the fold lands. Do not invest in it as a long-lived design (no new states, no new chrome) — and when the fold PR lands, rewrite this spec to describe the redirect + the cell, rather than annotating it.

## Purpose

Client-scoped membership browser: pick a client (via `FlowClientPicker`), see their memberships as feed-projection cards, drill into one to view detail and suspend it. Entry point for `/admin/memberships/new`.

## Component inventory

`FlowAppView` (master/inspector) · `FlowClientPicker` (client filter — the *correct* canon picker usage, contrast with `/admin/memberships/new`'s manual client search) · `FlowCard` fed a `MembershipFeedItem` per row (this list **is** a real `IFeedItem` projection, per page-canon §7's adapter pattern) · `FlowButton` (new-membership, pagination, suspend flow) · `FlowInput` (suspend reason code, unlabelled raw value binding — see Discrepancies) · a raw `<dl>` detail list + status badge in the inspector (not `CrmClientDetail`'s line-row pattern).

## Behaviour

- No client selected → empty master, no fetch. Picking a client loads page 1 of their memberships (20/page).
- Each row renders via `FlowCard`+`MembershipFeedItem` — this is the one page in this batch that already goes through the real feed-item projection path described in page-canon §7, rather than a bespoke card/row component.
- Selecting a row opens the inspector: plan name, remaining visits, valid-until, status badge. An `Active` membership can be **suspended**, which requires a free-text reason code before the confirm button enables.
- Toolbar "new membership" navigates to `/admin/memberships/new` (no client pre-selected — see Discrepancies).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| unauthorized / forbidden | Whole-page `Common.AccessUnavailable` panel. |
| empty data | A zero-item result (`State == Results`, `_memberships` empty) renders a `flow-state-panel` with `MembershipList.EmptyTitle` / `EmptyText` instead of the card list (`MembershipListPage.razor:57-63`). |
| partial failure | Inline list-load error message (localized domain error or generic fallback); no retry button (contrast with `/admin/crm` and `/admin/bookings`, which both offer Retry). |
| validation failure | Suspend confirm stays disabled until the reason code is non-blank (`CanConfirmSuspend`). |
| mutation pending | Suspend button label swaps to "Suspending…" and disables. |
| initial loading | No loading indicator distinct from empty — client switch just re-renders once the fetch resolves. |

## Discrepancies / backlog

- ~~**No empty-state message** when a selected client has zero memberships — `State` becomes `Results` with `_memberships` empty, and the card-list section renders with nothing inside.~~ **RESOLVED** — a zero-item result renders the `MembershipList.EmptyTitle` / `EmptyText` state panel, matching the sibling CRM/bookings lists, verified `src/Web/FlowOS.Web/Components/Pages/Admin/Memberships/MembershipListPage.razor:57-63` (canon-rot sweep #2449).
- **No Retry action on list-load failure** — `/admin/crm` and `/admin/bookings` both offer a `FlowButton` "Retry" on their error panel; this page only shows the inline error text with no way to re-run the fetch short of re-picking the client.
- **"New membership" doesn't carry the currently-selected client forward** — still live, but for a narrower reason than originally recorded. This page's own toolbar button navigates to a bare `/admin/memberships/new` with **no `?clientId=`** (`MembershipListPage.razor:36-38`), so the admin who just picked a client in the filter has to search for and re-select that same client on the create page. The create page itself is *not* at fault any more: it declares `[SupplyParameterFromQuery(Name = "clientId")]` and pre-selects the client when one is passed (`CreateMembershipPage.razor:201`, `:215-220`, #2067) — which is why the CRM hand-off (`/admin/memberships/new?clientId={ClientId}`) works. The fix is to pass `_selectedClient.Id` on this button. (The old bullet's proof — "`CreateMembershipPage.razor` has no `[SupplyParameterFromQuery]` at all" — is false as of the canon-rot sweep #2449.)
- Inspector uses a raw `<dl class="flow-detail-list">` + hand-rolled status badge rather than `CrmClientDetail`'s established line-row pattern — two different "detail card" vocabularies across two adjacent Admin surfaces (CRM vs. Memberships) for structurally similar data.
