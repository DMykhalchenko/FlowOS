# Create membership (`/admin/memberships/new`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/memberships/new` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Memberships/CreateMembershipPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Issue a new membership (plan, visit count, validity window) to a client. Reachable from the toolbar on `/admin/memberships` and from a client's card on `/admin/crm`/`/admin/crm/{ClientId}` — the latter hands the client off via `?clientId=`, which this page reads and pre-selects (#2067).

## Component inventory

`FlowCreatePanel` (title + back-link to `/admin/memberships`) · a **manual** client search: `FlowField`/`FlowInput` + `FlowButton` "Search" + `FlowDataGrid<ClientDto>` with a per-row "Select" button (not `FlowClientPicker`, which the sibling `/admin/memberships` list page already uses correctly) · `FlowForm` (plan name, visit count, valid-from/valid-until as raw `datetime-local` inputs joined by a chevron icon) · `FlowButton` (create).

## Behaviour

- Client selection: type a search term, click Search, pick a row from the results grid (`FlowDataGrid`) via its own "Select" button — a full round-trip UI distinct from `FlowClientPicker`'s inline typeahead used one page over.
- Plan fields: plan name, visit count (numeric text input), valid-from/valid-until (native `datetime-local`, defaulted to today → +30 days on load).
- Create is disabled (`CanCreate`) until a client is selected, plan name is non-blank, visit count parses as a positive integer, and both dates parse with `validUntil > validFrom`.
- On success, navigates to `/admin/memberships` (no client re-selected, no confirmation).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| unauthorized / forbidden | `Common.AccessUnavailable` panel replacing the whole form. |
| empty data | Client search grid shows a localized "no clients found" empty text when a search returns zero rows. |
| validation failure | Create stays disabled until all four conditions in `CanCreate` hold; a submit past that point without a client selected or with an invalid visit-count/date range surfaces an inline message instead of relying on form-level validation (no `DataAnnotationsValidator` here, all checks are hand-rolled in `CreateAsync`). |
| mutation pending | Create button label swaps to "Creating…" and disables; search button similarly swaps to "Searching…". |
| mutation failure | Inline error message (localized domain error or generic fallback) above the client-search section. |
| mutation success | No inline success — the redirect to `/admin/memberships` is the only signal, same pattern as `/admin/crm/new`. |

## Discrepancies / backlog

- ~~**Confirmed broken client hand-off**: `CrmClientDetail`'s "Membership" action (used by both `/admin/crm` and `/admin/crm/{ClientId}`) navigates here with `?clientId={ClientId}`, but this page declares **no `[SupplyParameterFromQuery(Name = "clientId")]` parameter at all** — the id is silently dropped.~~ **RESOLVED (#2067)** — the parameter is declared and `OnParametersSetAsync` fetches and pre-selects that client, so the CRM hand-off skips the search step, verified `src/Web/FlowOS.Web/Components/Pages/Admin/Memberships/CreateMembershipPage.razor:201` and `:215-220` (canon-rot sweep #2449). Note the `/admin/memberships` toolbar link still does **not** pass `?clientId=` — see that page's Discrepancies.
- **Two different client-picking UIs one page apart**: this page hand-rolls search+`FlowDataGrid`+per-row select button, while the sibling `/admin/memberships` list page uses the canon `FlowClientPicker` for the same "pick a client" job. One of the two should go.
- Date-range fields are raw `datetime-local` inputs joined by a decorative chevron icon, not the canon range-picker language (component-canon §4a: "Duration/range = a full-width slider", "Recurrence picker = Тиждень/Місяць toggle") — closer to a generic HTML form than the editing-surface pattern the rest of the canon describes for create/edit flows.
- Visit count is a plain numeric text field with client-side `int.TryParse`/`> 0` validation only surfaced on submit-failure — no inline per-keystroke feedback.
