# Server error (`/error/500`) — page spec

| field | value |
|---|---|
| **Route** | `/error/500` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Errors/ServerErrorPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../../account/sign-in/spec.md`](../../account/sign-in/spec.md) Discrepancies |
| **Mockup** | *(none yet)* |
| **Эталон** | TRC-IA-NAV-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The shared 500 surface — the app shell's `ErrorBoundary` fallback destination (component-canon §10) for an unhandled server-side failure.

## Component inventory

Identical shell to `/error/404` — code numeral, `<h1>`, body, single action link. No `AuthDock`. **No theme toggle** (#2683, owner ruling live on staging 2026-07-13) — `AccountLayout`'s shared top-right toggle is suppressed on every `/error/*` page; a dead-end failure surface isn't the place for it.

## Behaviour

Static: code · title · body · one action link "go to dashboard" → `/admin/schedule`.

## Required states (page-canon §8)

This page *is* the generic unhandled-failure surface; it does not itself branch on any required-states row beyond simply existing as the fallback.

## Discrepancies / backlog

- Shares the exact same "go to dashboard → `/admin/schedule`, regardless of role/auth" issue as `/error/404` (see [`../404/spec.md`](../404/spec.md) Discrepancies) — an anonymous or non-Admin authenticated visitor lands somewhere they may not have access to. `/error/403`'s `<AuthorizeView>` pattern is the better reference (see [`../403/spec.md`](../403/spec.md)).
- No distinct copy/action for "this failure might be transient — retry" vs. a hard failure; a single static message covers all 500s.
