# Register (`/account/register`) — page spec

> **D32 (DEC-290, owner 2026-10-13):** there is no separate registration; this route redirects to the door and goes away with `mode=register` and its POST door.

| field | value |
|---|---|
| **Route** | `/account/register` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/RegisterPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Board** | `canvas/SignUpName.html`, `canvas/SignInMore.html`, `canvas/DeskSignIn.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | washi-done (code) — spec upgraded from stub |

## Purpose

`/account/register` is **not an independent page** — it is a thin server-side redirect shim. Every render immediately 302s to `/account/sign-in?mode=register` (plus any `error`/`email`/`fullname`/`phone` query values, URL-escaped and forwarded). The actual registration UI is the shared sign-in/register surface documented in [`../sign-in/spec.md`](../sign-in/spec.md); this spec exists only to record the redirect contract so the route isn't mistaken for a separate blueprint.

The `/account/register` **POST** endpoint (form target, not this Blazor GET route) still exists server-side and is unrelated to this redirect page.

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

`mode=register` is always appended, unconditionally. `replace: true` is used so the redirect does not add a back-stack entry — pressing back from `/account/sign-in?mode=register` returns to whatever preceded `/account/register`, not to this shim.

## Required states (page-canon §8)

Not applicable — this route never renders a visible state; it is a pure redirect. All required-states handling lives in [`../sign-in/spec.md`](../sign-in/spec.md).

## Discrepancies / backlog

- None found. The sitemap.md annotation ("redirects to sign-in `?mode=register`") matches the code exactly.
