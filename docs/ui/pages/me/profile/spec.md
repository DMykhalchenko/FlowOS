# My profile (`/me/profile`) — redirect spec

| field | value |
|---|---|
| **Route** | `/me/profile` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Student/MyProfileRedirectPage.razor` |
| **Auth** | auth (base `[Authorize]`, no policy) |
| **Board** | none — the student's identity page is gone; the redirect target `/me/account` has its own boards ([`board-index.md`](../../../redesign/board-index.md)) |
| **Status** | redirect only (22j / 22q, owner 2026-10-22, #8337) |

## Purpose

The student's own-mode profile page was removed: no approved board draws it, and its content has its places on the boards — the disciplines in the settings tree (`/settings?active=disciplines`), the visits and the membership in «Меню → Навчання». The route survives **only** as a redirect to «Акаунт» (`/me/account`, `FacetRoutes.Account`), so inbound links keep resolving: a stored `nudge.student.complete_profile` notification target, `/me/membership`, a bookmark.

`FacetRoutes.Profile(facet)` returns `/practitioner/profile` for a Teacher or Host and `/me/account` for anyone else; nothing links to `/me/profile` itself any more.
