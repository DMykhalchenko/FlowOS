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
| empty data | No dedicated empty-state panel for "client has zero memberships" — the master section simply renders nothing extra (only shown when `State == Results`, which requires at least the fetch to have run; a zero-item result still sets `Results` but the `.ml-card-list` is just empty with no message — see Discrepancies). |
| partial failure | Inline list-load error message (localized domain error or generic fallback); no retry button (contrast with `/admin/crm` and `/admin/bookings`, which both offer Retry). |
| validation failure | Suspend confirm stays disabled until the reason code is non-blank (`CanConfirmSuspend`). |
| mutation pending | Suspend button label swaps to "Suspending…" and disables. |
| initial loading | No loading indicator distinct from empty — client switch just re-renders once the fetch resolves. |

## Discrepancies / backlog

- **No empty-state message** when a selected client has zero memberships — `State` becomes `Results` with `_memberships` empty, and the card-list section renders with nothing inside; every sibling list page in this batch (CRM, bookings) shows an explicit "no records" panel. Same category as the facet-wide loading-state gaps, but this one is a genuinely missing message, not just a missing skeleton.
- **No Retry action on list-load failure** — `/admin/crm` and `/admin/bookings` both offer a `FlowButton` "Retry" on their error panel; this page only shows the inline error text with no way to re-run the fetch short of re-picking the client.
- **"New membership" doesn't carry the currently-selected client forward** — navigating from a client's membership list to `/admin/memberships/new` drops the selection; the create page then makes the admin search for and re-select the same client from scratch. Confirmed real (not just a same-page miss): `CrmClientDetail`'s membership hand-off (both CRM pages) links to `/admin/memberships/new?clientId={ClientId}`, but `CreateMembershipPage.razor` has **no `[SupplyParameterFromQuery]` for `clientId` at all** — the param is silently dropped on arrival. See that page's Discrepancies for the confirmed gap.
- Inspector uses a raw `<dl class="flow-detail-list">` + hand-rolled status badge rather than `CrmClientDetail`'s established line-row pattern — two different "detail card" vocabularies across two adjacent Admin surfaces (CRM vs. Memberships) for structurally similar data.
