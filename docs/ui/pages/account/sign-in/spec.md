# Sign-in (`/account/sign-in`) — page spec

| field | value |
|---|---|
| **Route** | `/account/sign-in` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/SignInPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | TRC-AUTH-UX-001 |
| **Status** | scaffolded — spec pending |

## Component inventory
- Header (minimal) · Editor/Form (credentials) · Plate → AuthDock (mode · social · confirm)

## Required states
`ready` · `validating` · `error` (bad credentials) · `pending` (submit)

## Behaviour
Email/password + social sign-in. `?mode=register` toggles to registration. On success → return URL or `/dashboard`.
