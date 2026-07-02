# Venues / halls (`/practitioner/venues`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/venues` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/VenuesPage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | auth (gate) — `AuthorizationPolicies.Practitioner` |
| **Archetype** | Tenant-Mobile — card list + bottom-sheet form |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | none dedicated |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Host studio-space (hall/venue) management: card list of halls with photo, capacity, and equipment tags; create/edit via a bottom sheet with a photo uploader, capacity slider, and free-text equipment tag input; delete with a confirmation sheet.

## Component inventory

`FlowIcon` (add/settings/remove/image/save/close) · `FlowPlate` (wraps the create/edit sheet's Close/Save dock — the **only** place in this facet batch that already uses `FlowPlate`) · plain `<div class="ven-card">` cards (not `FlowFeedItem`) · native `<input type="range">` capacity slider · native `<InputFile>` photo uploader.

## Behaviour

Loads the tenant's halls on init. Each card shows a photo (or a placeholder icon), name, capacity, and equipment string. Edit/Delete are icon-only buttons per card. The create/edit sheet: photo upload (5 MB cap, client-side size check before reading into memory), name (required), capacity (1–500 range slider with marked steps), and a free-form equipment tag composer (Enter/comma commits a tag, chip removal via ×). Delete requires a confirmation sheet with an explicit warning that past-event hall references survive without a hall link.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Two `ven-skel` skeleton blocks |
| empty data | "Залів ще немає." + a dedicated "Додати зал" CTA (distinct from the header's add button) |
| populated | Card grid |
| validation (client-side only) | Save button `disabled` while name is blank or capacity < 1 — no per-field inline validation messages, just a disabled affordance |
| mutation failure (domain) | `ven-notice role="alert"` inside the open sheet |
| mutation in-flight | Save/Delete buttons show "…" and disable |
| photo upload failure | `ven-notice` inline message ("couldn't upload photo, try another file") |

## Discrepancies / backlog

- **Partial adoption of the ratified dock language**: the sheet's Close/Save actions ARE wrapped in `FlowPlate` (`ven-dock`) — closer to the ratified button/dock interaction language than any other page in this batch — but the card action buttons (Edit/Delete icon buttons) and the delete-confirmation sheet's actions are still plain hand-rolled `<button>`s outside any plate. Worth using as the internal reference point when the rest of the facet gets aligned.
- No per-field validation messages (name/capacity) — only a disabled submit button communicates the requirement, which doesn't tell the user *why* until they guess.
- Equipment is a raw comma-joined string round-tripped through the API (`Client.CreateHallAsync(..., equipment, ...)`), not a structured list — tag parsing/serialization happens entirely client-side on every load/save.
