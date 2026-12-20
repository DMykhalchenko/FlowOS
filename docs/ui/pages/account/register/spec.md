# Register (`/account/register`) — page spec

> **D32 (DEC-290, owner 2026-10-13):** there is no separate registration; this route is only a redirect to the door, kept so an old link lands; the registration mode and its POST door are gone (#7526).

| field | value |
|---|---|
| **Route** | `/account/register` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Account/RegisterPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Board** | `canvas/SignUpName.html`, `canvas/SignInMore.html`, `canvas/DeskSignIn.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | washi-done (code) — spec upgraded from stub |

## Purpose

`/account/register` is **not an independent page** — it is a thin server-side redirect shim. Every render immediately 302s to `/account/sign-in` (plus any `error`/`email`/`fullname`/`phone` query values, URL-escaped and forwarded). The actual registration UI is the shared sign-in/register surface documented in [`../sign-in/spec.md`](../sign-in/spec.md); this spec exists only to record the redirect contract so the route isn't mistaken for a separate blueprint.

There is no `/account/register` **POST** any more (#5236, #7526): nothing is mapped under that path, and `NoRegistrationModeOrRegisterEndpointGuardTests` fails the build if one returns.

## Component inventory

None — no markup is rendered; `OnInitialized` calls `NavigationManager.NavigateTo` before any UI paints.

## Behaviour

| Query in | Query out (forwarded to `/account/sign-in`) |
|---|---|
| `?error=<code>` | `&error=<code>` |
| `?email=<value>` | `&email=<value>` |
| `?fullname=<value>` | `&fullname=<value>` |
| `?phone=<value>` | `&phone=<value>` (#4788 — the phone is mandatory at registration, so a rejected submit must not make the person retype it) |
| `?intent=<value>` | `&intent=<value>` (#6673 — why the visitor came; the door validates it, see [`../sign-in/spec.md`](../sign-in/spec.md) → *Registration intent*) |

No mode is appended: the door is one (D32-A1). With no query at all the target is the bare `/account/sign-in`. `replace: true` is used so the redirect does not add a back-stack entry — pressing back from `/account/sign-in` returns to whatever preceded `/account/register`, not to this shim.

## Required states (page-canon §8)

Not applicable — this route never renders a visible state; it is a pure redirect. All required-states handling lives in [`../sign-in/spec.md`](../sign-in/spec.md).

## Discrepancies / backlog

- None found. The sitemap.md annotation ("redirects to the sign-in door") matches the code exactly. An old link `/account/sign-in?mode=register…` is also tolerated: the door reads the retired mode only to drop it (`SignInPage.LegacyMode`, `OneDoorOldRegistrationLinksTests`).
