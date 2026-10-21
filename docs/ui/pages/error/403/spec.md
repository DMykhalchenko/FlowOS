# Forbidden (`/error/403`) — page spec

> **D32 (DEC-292, owner 2026-10-13):** names who you are signed in as and who gives access.

| field | value |
|---|---|
| **Route** | `/error/403` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Errors/ForbiddenPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../../account/sign-in/spec.md`](../../account/sign-in/spec.md) Discrepancies |
| **Board** | `canvas/Error403.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-IA-NAV-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The shared 403 surface for both an authenticated user hitting a policy they don't hold, and an anonymous visitor hitting an authenticated-only route.

## Component inventory

Same shell as `/error/404` — code numeral, `<h1>`, body, single action — but the action is **role-aware** via `<AuthorizeView>` (see Behaviour), unlike the sibling error pages. **No theme toggle** (#2683, owner ruling live on staging 2026-07-13) — a dead-end failure surface isn't the place for it. Since **#3850** this is no longer a *suppression*: `AccountLayout` renders no toggle for anyone, the auth funnel's pages compose [`AuthLangTheme`](../../../components/AuthLangTheme/spec.md) themselves, and `/error/*` simply does not.

## Behaviour

- `<AuthorizeView>` branches the single action link:
  - **Authorized** → "Back to workspace" → `/calendar`.
  - **Not authorized** (anon) → "Sign in" → `/account/sign-in`.

This is the one error page that gets the "route back somewhere sensible for who you are" question right (contrast with `/error/404` and `/error/500`, which hardcode `/admin/schedule` regardless of role — see [`../404/spec.md`](../404/spec.md) Discrepancies).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden (403) | This *is* the forbidden required-state's dedicated surface. Per page-canon: "explain missing permission without leaking resource data; offer a support/contact action" — this page explains and redirects, but offers no support/contact action (see Discrepancies). |

## Discrepancies / backlog

- Page-canon §8's forbidden-state row calls for a support/contact affordance; this page offers only a single navigation link (back to workspace / sign in), no contact path — unlike `/account/tenant-unavailable`'s suspended branch, which does offer a `mailto:` support action. Worth aligning if a forbidden hit is expected to sometimes need human follow-up (e.g. a genuinely mis-configured permission).
- Good reference pattern: consider backporting its `<AuthorizeView>` role-aware action to `/error/404` and `/error/500`, which currently hardcode `/admin/schedule`.
