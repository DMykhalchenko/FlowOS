# Not found (`/error/404`) — page spec

| field | value |
|---|---|
| **Route** | `/error/404` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Errors/NotFoundPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — shared shape with sign-in/errors, see [`../../account/sign-in/spec.md`](../../account/sign-in/spec.md) Discrepancies |
| **Mockup** | *(none yet)* |
| **Эталон** | TRC-IA-NAV-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The dedicated 404 surface. Also reused as the "not found" render target for other pages that must not confirm a resource's existence — e.g. a non-discoverable practitioner public page redirects here rather than rendering its own 404 (page-canon §7 projection contract example, "pre-Намір / not found" state).

## Component inventory

`FlowIcon`-free — just a large error-code numeral, `<h1>`, body copy, and a single action link. No `AuthDock` (single action, doesn't need it). **No theme toggle** (#2683, owner ruling live on staging 2026-07-13) — `AccountLayout`'s shared top-right toggle is suppressed on every `/error/*` page; a dead-end failure surface isn't the place for it.

## Behaviour

Static: code · title · body · one action link labelled "go to dashboard" → `/admin/schedule`.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| unauthorized / forbidden / not-found boundary | This *is* the shared not-found surface other pages redirect to rather than leaking resource existence (page-canon §7). |

## Discrepancies / backlog

- The single action always points to `/admin/schedule`, regardless of the visiting user's role or auth state — an anonymous visitor or a non-Admin authenticated user (Student/Practitioner) lands on an Admin route they can't necessarily use. Shares this exact issue with `/error/500` (identical link) and `/account/sign-out`'s Cancel action (see [`../../account/sign-out/spec.md`](../../account/sign-out/spec.md)) — a single role-aware "home" helper would fix all three at once. Cross-reference: FlowOS#1864 (orphan/gap route reconciliation) covers nav-target correctness generally; this specific "go to dashboard" destination-per-role question may belong there.
- `[AllowAnonymous]` is correct (an anonymous visitor can legitimately 404), but the "go to dashboard" label implies an authenticated destination — copy and target disagree for anon visitors.
