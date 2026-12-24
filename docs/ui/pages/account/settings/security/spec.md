# Security settings (`/account/settings/security`) — page spec

| field | value |
|---|---|
| **Route** | `/account/settings/security` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Account/SecuritySettingsPage.razor` |
| **Layout** | MainLayout (app-shell settings, not the auth funnel — page-canon §8 layout-selection matrix) |
| **Auth** | auth |
| **Archetype** | Admin (settings surface) |
| **Board** | `canvas/Security.html`, `canvas/A11yChecklist.html` — via [`board-index.md`](../../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | deep-link fallback (#1890) |

## Purpose

Not a content-rendering page. `/account/settings/security` is a **deep-link fallback**: it exists only so external/legacy links (bookmarks, and — critically — the server-side Google/Facebook link-unlink redirects in `AccountEndpoints.cs`) keep working. On load it immediately client-side-navigates to `/me/settings?active=security`, which renders `SecuritySettingsBody` inside the canon settings ring (page-canon §5a). It forwards its own query string onto the target URL — `AccountEndpoints`' OAuth link/unlink handlers redirect here with `?success=...`/`?error=...`/`?info=...`, which `SecuritySettingsBody` reads via `[SupplyParameterFromQuery]` to render a status banner; dropping the query string on the hop would silently swallow that banner (#2312 fixed a regression where it did).

## Component inventory

None — the page renders nothing, it only redirects.

## Behaviour

`OnInitialized` reads the current URL's query string and navigates (`replace: true`, so the fallback route doesn't linger in browser history) to `/me/settings?active=security` with that query string appended.

## Required states (page-canon §8)

N/A — the route never renders; there is nothing to have a loading/empty/error state.

## Discrepancies / backlog

- ~~`SecuritySettingsBody` itself is out of this facet's scope (it's a shared component, not a page) — flag for the components-track spec (#1881 lineage) if it isn't already covered there.~~ **RESOLVED** — it is covered on the components track: [`../../../../components/SecuritySettingsBody/spec.md`](../../../../components/SecuritySettingsBody/spec.md) (+ `mockup.html`). The bullet's own condition is satisfied; nothing to flag (canon-rot sweep #2449).

## «Інші пристрої» (#7626, DEC-295 item 2, board `Security`)

After the sign-in methods: one line of text and «Вийти на всіх інших пристроях», a native POST to `/account/sign-out-others`; the page returns with «Вийшли на інших пристроях.». The «Це не я» key of the new sign-in letter lands on this screen with `not-me=1`, which opens the sheet «Це були не ви?» (board `SecurityNotMe`): what will happen, a word about checking the ways to sign in, and one dock key «Вийти на інших» that submits the same POST. Opening the link signs nobody out. Closing the sheet takes `not-me` out of the address.
