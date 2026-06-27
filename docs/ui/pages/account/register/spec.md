# Register (`/account/register`) — page spec

| field | value |
|---|---|
| **Route** | `/account/register` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/RegisterPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon (redirects to sign-in `?mode=register`) |
| **Archetype** | Public-Marketing (auth surface) |
| **Mockup** | *(none yet)* |
| **Эталон** | TRC-AUTH-UX-001 |
| **Status** | scaffolded — spec pending |

## Component inventory
- Header (minimal) · Editor/Form · Plate → AuthDock

## Required states
`ready` · `validating` · `error` · `pending`

## Behaviour
Registration funnel; shares the sign-in surface via `?mode=register`.
