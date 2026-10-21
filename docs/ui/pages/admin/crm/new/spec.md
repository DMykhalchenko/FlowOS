# Create client (`/admin/crm/new`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/crm/new` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Crm/CreateClientPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | Admin |
| **Board** | `canvas/ImportClients.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-SHELL-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Onboard a new client record into the studio's CRM. On success, returns to `/admin/crm`.

## Component inventory

`FlowCreatePanel` (title + back-link to `/admin/crm`; **primary submit action lives on its bottom action-dock**, component-canon §4a) · `EditForm`+`DataAnnotationsValidator`+`FlowForm` · `FlowLineField`/`FlowSegmented` (type, first name, last name, email, phone) · `ValidationMessage` per field.

## Behaviour

- Resolves tenant on parameters-set; unresolvable → `Forbidden` panel replacing the form.
- Standard create form: first name, last name, email required; phone optional. A GDPR note is shown under the fields (static copy, no consent checkbox — collection is implied by the note, not gated by it).
- **Primary action is the `FlowCreatePanel` dock's confirm key** («Створити клієнта»), not an inline in-body button (#3376 — it used to render as a text link inside the form, diverging from every other §4a create form). The dock key runs `EditContext.Validate()` then submits, mirroring `CreateSlotPage`/`CreateMembershipPage`; it disables while the create call is in flight.
- **Тип: «Без акаунту» / «Запросити як учня» (#4762 — the lock shipped and lifted).** Both options are selectable; the toggle is no longer locked. `FlowSegmented` is two-way bound to the selected type.
  - **«Без акаунту»** (unchanged): submit creates the record and navigates back to `/admin/crm` — the new client is not selected/opened automatically, the admin has to find it again in the list.
  - **«Запросити як учня»**: submit creates the record, then immediately calls `InviteClientAsStudentAsync` (`InviteClientAsStudentHandler`, #2168 — the same handler `ClientDetail`'s own dock already calls for an existing client) and switches the page to the **Invited** state below instead of navigating away. The handler's own guards (erased / blocked / already-linked) cannot fire against a client just created in this same call, so no new error surface is introduced by this path.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| unauthorized / forbidden | `Common.AccessUnavailable` panel in place of the form. |
| validation failure | Per-field inline messages via `DataAnnotationsValidator`/`ValidationMessage`; submit doesn't require a fully-valid form client-side beyond that (no disabled-until-valid — see Discrepancies). |
| mutation pending | Submit label swaps to "Creating…" and disables. |
| mutation failure | Inline error message above the form (domain error localized, or a generic unexpected-error fallback). |
| mutation success — «Без акаунту» | No inline success — the redirect to `/admin/crm` *is* the success signal; there's no toast/confirmation on the destination page either. |
| mutation success — «Запросити як учня» (**Invited**, new) | The form is replaced by an inline invite-link section (mirrors `ClientDetail`'s own post-invite section, #2168): a selectable link, not a copy button (no email channel exists, #1967), with the same 14-day validity hint. The dock's confirm key relabels to «Готово» and returns to `/admin/crm`; the cancel key does the same via `ParentHref`. |

## Discrepancies / backlog

- **No post-create confirmation or auto-select for the «Без акаунту» path**: after creating a no-account client the admin lands back on the plain list with no indication which row is the new one and no toast — contrast with `/admin/memberships/new`, whose sibling flows at least keep the admin in context. A "select the new client" or a success toast would close this gap. (The «Запросити як учня» path no longer shares this gap — see the Invited state above.)
- **Submit isn't disabled while the form is invalid** — only while `_isLoading`; a click with empty required fields triggers `EditForm`'s built-in validation summary rather than being prevented up front (minor, consistent with `EditForm` defaults, but worth noting since other forms in this facet gate the button on a computed `CanCreate`/`CanSave`, e.g. `/admin/memberships/new`).
- The GDPR note is static prose with no explicit consent control — flag for whoever owns data-collection compliance; out of scope for a UI-only pass.
