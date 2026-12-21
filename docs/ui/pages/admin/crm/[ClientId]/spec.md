# Client detail (`/admin/crm/{ClientId}`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/crm/{ClientId:guid}` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Admin/Crm/ClientDetailPage.razor` |
| **Layout** | `MainLayout` (base, no override) |
| **Auth** | auth (`[Authorize]`) |
| **Archetype** | deep-link fallback (no UI archetype — the page renders nothing) |
| **Mockup** | *(the prior mockup described the retired full-page duplicate UI; not superseded with a new one — the target surface is `/admin/crm`'s own `?id=` inspector, already spec'd at `../spec.md`, per AGENTS.md "never invent a parallel mockup/artifact")* |
| **Эталон** | TRC-IA-NAV-001 |
| **Status** | deep-link fallback (#2424) |

## Purpose

Not a content-rendering page. This route used to be a near-total, byte-for-byte duplicate of `/admin/crm`'s `?id=` inspector — same `CrmClientDetail`, same inline edit form, same inactivate-confirm flow, same membership hand-off — first flagged as an alt-nav reconciliation candidate at FlowOS#1864 and confirmed still live (not stale) during the 2026-07-11 canon/sitemap audit (#2421). Verified it had zero inbound links anywhere in the app (only reachable by typing/bookmarking the URL). Reconciled (#2424) by picking `/admin/crm?id=…` as the single canonical implementation — the one real users actually reach via the app's own navigation — and turning this route into a redirect there, preserving any existing bookmark/deep-link.

## Component inventory

None — the page renders nothing, it only redirects.

## Behaviour

`OnInitialized` calls `Nav.NavigateTo($"/admin/crm?id={ClientId}", replace: true)` — `replace: true` so the fallback hop doesn't linger in browser history. Same pattern as `DiscoverPage`/`SpacesPage`'s deep-link-fallback redirects.

## Required states (page-canon §8)

N/A — the route never renders; there is nothing to have a loading/empty/error state. `/admin/crm` owns its own loading/error/not-found states for the inspector it now exclusively serves — see `../spec.md`.

## Discrepancies / backlog

None outstanding for this route. Prior backlog (duplicate `DetailState` enum vs. the list page's own state shape, manual back-link instead of `FlowAppView`, weaker inline-edit validation than `/admin/crm/new`) is moot — that code no longer exists here. See `../spec.md`'s own Discrepancies for the inspector's remaining gaps (validation, `FlowForm` wrapping), which now apply to 100% of client-detail traffic since there is only one implementation.
