# <Page name> — spec

| field | value |
|---|---|
| **Route** | `/...` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/....razor` |
| **Layout** | MainLayout / AccountLayout / LandingLayout / StudentMeLayout / PractitionerGateLayout / AdminDisciplineGateLayout |
| **Auth** | anon / auth / staff (+ gate) |
| **Archetype** | Tenant-Mobile / Tenant-Desktop / Admin / Public-Marketing — see [`../archetypes.md`](../archetypes.md) |
| **Mockup** | `./mockup.html` |
| **Эталон** | TRC-… |
| **Status** | scaffolded / washi-done / pending |

## Component inventory

Which canon components this page composes (names from [`../component-canon.md`](../component-canon.md); the closed vocabulary is Header · Plate · HorizontalFeed · DrumFeed · FeedGroup · Feed · FeedItem · Calendar · Profile · Settings · Editor/Form):

- …

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` · *(page-specific)* — see [`../page-canon.md`](../page-canon.md) §8.

## Behaviour

What the page does · primary actions · data dependencies · responsive (narrow = sheet / wide = master-detail).

## Discrepancies / backlog

- #NNN — …
