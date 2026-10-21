# Not found (`/error/404`) — page spec

> **D32 (DEC-292, owner 2026-10-13):** three address hints and «Знайти заняття».

| field | value |
|---|---|
| **Route** | `/error/404` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Errors/NotFoundPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — shared shape with sign-in/errors, see [`../../account/sign-in/spec.md`](../../account/sign-in/spec.md) Discrepancies |
| **Board** | `canvas/Error404.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-IA-NAV-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The dedicated 404 surface. Also reused as the "not found" render target for other pages that must not confirm a resource's existence — e.g. a non-discoverable practitioner public page redirects here rather than rendering its own 404 (page-canon §7 projection contract example, "pre-Намір / not found" state).

## Component inventory

`FlowIcon`-free — just a large error-code numeral, `<h1>`, body copy, and a single action link. No `AuthDock` (single action, doesn't need it). **No theme toggle** (#2683, owner ruling live on staging 2026-07-13) — a dead-end failure surface isn't the place for it. Since **#3850** this is no longer a *suppression*: `AccountLayout` renders no toggle for anyone, the auth funnel's pages compose [`AuthLangTheme`](../../../components/AuthLangTheme/spec.md) themselves, and `/error/*` simply does not.

## Behaviour

Static: code · title · body · one action link labelled "go to feed" (uk «До стрічки») → `/me/feed`, the feed-first home (#2888).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| unauthorized / forbidden / not-found boundary | This *is* the shared not-found surface other pages redirect to rather than leaking resource existence (page-canon §7). |

## Discrepancies / backlog

- **Resolved (#2888):** the action previously pointed to `/admin/schedule` regardless of role/auth — an anon or non-Admin visitor landed on an Admin route they couldn't use, and "go to dashboard" named a concept feed-first IA retired. It now targets `/me/feed` (the feed-first home, page-canon §6 — there is no dashboard), labelled "go to feed" / «До стрічки». An anonymous visitor who taps it is redirected to sign-in, which is the correct "home" for someone with no session, so copy and target no longer disagree for anon.
- Still open: `/account/sign-out`'s Cancel action hardcodes the same retired `/admin/schedule` (out of scope for #2888) — a single role-aware "home" helper would consolidate it. Cross-reference: FlowOS#1864 (orphan/gap route reconciliation).
