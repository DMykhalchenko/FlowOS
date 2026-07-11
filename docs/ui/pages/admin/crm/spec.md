# CRM client list (`/admin/crm`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/crm` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Crm/ClientListPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

> ⚠ **This surface is slated to FOLD into the Стрічка ring (#2473, smith 2026-07-11).** The `/admin/*` exception that licensed a dedicated management screen is retired: a management **list** is a **feed cell** (drum + `FlowCard` + item-open, next-move on the dock), and this route survives as a **redirect** — the same resolution `/practitioner/{spaces,payments,trust,calendar}` already took. Bulk operations move to a **selection-mode toggle** on the drum; volume is handled by **narrowing the window** (a date range), not by scaling a client-side filter. See page-canon §6 → *route → flow collapse*.
>
> **What that means for this spec:** it documents the surface **as it ships today** and stays accurate until the fold lands. Do not invest in it as a long-lived design (no new states, no new chrome) — and when the fold PR lands, rewrite this spec to describe the redirect + the cell, rather than annotating it.

## Purpose

The studio's client roster: search/browse clients, open one in the inspector to view the full card (contact, membership, activity, private note), edit contact details, or inactivate the client. Entry point for `/admin/crm/new`.

## Component inventory

`FlowAppView` (master/inspector split) · `CrmClientCard` (master list row — the projection referenced by page-canon §8a "CRM client card") · `CrmClientDetail` (inspector body: header + stat-strip + actions + line-row sections, per page-canon §7) · `FlowInput` (search) · `FlowButton` (search/new-client/pagination/retry/edit/inactivate/cancel) · plain `<FlowInput>` edit-form fields (first/last name, email, phone) with no `FlowForm`/`EditForm` wrapper on the inline edit.

## Behaviour

- Resolves tenant on first parameter set; unresolvable → `Forbidden` panel for the whole page.
- Master: search box + "new client" button in the toolbar; results list of `CrmClientCard`s, paginated (20/page).
- Selecting a card (or a `?id=` deep link) opens the inspector with that client's full card. Toggling the same row deselects (clears `?id=`).
- Inspector actions on the card: **Edit** (inline form, no navigation), **Inactivate** (only while `Status == "Active"`, requires a confirm step), **Membership** (navigates to `/admin/memberships/new?clientId=…`), and a save-note action (`CrmClientDetail`'s `SaveNote` callback) — **see Discrepancies**, this is also fully duplicated by `/admin/crm/{ClientId}`.
- List and inspector each show their own load/error/retry messaging independently — a failed inspector fetch does not affect the master list.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| unauthorized / forbidden | Whole-page `Common.AccessUnavailable` panel when the tenant claim can't be resolved. |
| initial loading | Master: "Loading…" text, no skeleton, `aria-busy`. Inspector: separate "Loading…" text while a card is being fetched — independent of the master list's state. |
| empty data | Master shows a dedicated empty-title/body panel when a search returns zero clients. |
| partial failure | Master and inspector each surface their own inline error panel + Retry button; a broken inspector fetch doesn't blank the list. |
| not-found | Inspector shows a dedicated not-found panel if `GetClientCardAsync` returns null for the selected id. |
| validation / mutation feedback | Inline edit form has no visible per-field validation (Save is just disabled until first/last/email are non-blank — see Discrepancies); inactivate requires an explicit confirm sheet-style panel before the destructive call fires. |

## Discrepancies / backlog

- ~~**`/admin/crm/{ClientId}` (`ClientDetailPage.razor`) is a near-total duplicate** of this page's inspector...~~ **RESOLVED (#2424).** `ClientDetailPage.razor` is now a thin `NavigateTo("/admin/crm?id=…")` redirect — this page's `?id=` inspector is the single remaining implementation of client-detail. See `[ClientId]/spec.md` for the retired route's own record.
- **Inline edit form has no client-side validation feedback** beyond a disabled Save button — no `DataAnnotationsValidator`/`ValidationMessage`, unlike `/admin/crm/new` which does use `EditForm`+`DataAnnotationsValidator`. Same fields, two different validation strategies on the same entity.
- **Edit form isn't wrapped in `FlowForm`/`EditForm`** (plain `<label>`+`<FlowInput>` pairs with manual `@bind-Value`) — inconsistent with the canon editing-surface pattern (component-canon §4a) and with `/admin/crm/new`'s proper form.
