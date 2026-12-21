# Forbidden (`/error/403`) — page spec

> **D32 (DEC-292, owner 2026-10-13):** names who you are signed in as and who gives access.

| field | value |
|---|---|
| **Route** | `/error/403` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Errors/ForbiddenPage.razor` |
| **Layout** | `ErrorLayout` (#8389) — wordmark left, language pair right, content left-aligned, actions pinned to the foot; no card, no theme toggle |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../../account/sign-in/spec.md`](../../account/sign-in/spec.md) Discrepancies |
| **Board** | `canvas/Error403.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-IA-NAV-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The shared 403 surface for both an authenticated user hitting a policy they don't hold, and an anonymous visitor hitting an authenticated-only route.

## Component inventory

`<h1>` «Немає доступу», one line of body («Ця сторінка — для власника й адміністраторів простору»), and — signed in — the **identity row**: an initial in a circle, «Ви ввійшли як», the name and the masked phone (`PhoneMask.Phone`, never the whole number), the line on who gives access («Налаштування → Ведучі»), then two full-width pills: «До «Актуальне»» (→ `/me/feed`) and «Увійти іншим обліковим записом» (a form button that posts `/account/logout`; the confirmation page is gone, D32-A9, #7527). Anonymous: the same title and body and the one pill «Увійти». **No theme toggle** (#2683). The name comes from the StudentProfile (`FlowOSUser` has none), through `IErrorPageIdentityClient` (a fresh DI scope, ADR-0014).

## Behaviour

Signed in vs anonymous is read from the authentication state. The board names the space («Простір дихання»); the page does not know which space refused the request, so the body says «простору» — an owner question if the redirect should carry it.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| forbidden (403) | This *is* the forbidden required-state's dedicated surface. Per page-canon: "explain missing permission without leaking resource data; offer a support/contact action" — this page explains and redirects, but offers no support/contact action (see Discrepancies). |

## Discrepancies / backlog

- Page-canon §8's forbidden-state row calls for a support/contact affordance; this page offers only a single navigation link (back to workspace / sign in), no contact path — unlike `/account/tenant-unavailable`'s suspended branch, which does offer a `mailto:` support action. Worth aligning if a forbidden hit is expected to sometimes need human follow-up (e.g. a genuinely mis-configured permission).
- Good reference pattern: consider backporting its `<AuthorizeView>` role-aware action to `/error/404` and `/error/500`, which currently hardcode `/admin/schedule`.
