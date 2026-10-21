# Server error (`/error/500`) — page spec

> **D32 (DEC-292, owner 2026-10-13):** shows an error code with «Скопіювати»; the code goes into `/feedback`.

| field | value |
|---|---|
| **Route** | `/error/500` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Errors/ServerErrorPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../../account/sign-in/spec.md`](../../account/sign-in/spec.md) Discrepancies |
| **Board** | `canvas/Error500.html`, `canvas/Maintenance.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-IA-NAV-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The shared 500 surface — the app shell's `ErrorBoundary` fallback destination (component-canon §10) for an unhandled server-side failure.

## Component inventory

Identical shell to `/error/404` — code numeral, `<h1>`, body, single action link. No `AuthDock`. **No theme toggle** (#2683, owner ruling live on staging 2026-07-13) — a dead-end failure surface isn't the place for it. Since **#3850** this is no longer a *suppression*: `AccountLayout` renders no toggle for anyone, the auth funnel's pages compose [`AuthLangTheme`](../../../components/AuthLangTheme/spec.md) themselves, and `/error/*` simply does not.

## Behaviour

Static: code · title · body · one action link "go to feed" (uk «До стрічки») → `/me/feed`, the feed-first home (#2888).

## Required states (page-canon §8)

This page *is* the generic unhandled-failure surface; it does not itself branch on any required-states row beyond simply existing as the fallback.

## Discrepancies / backlog

- **Resolved (#2888):** the action pointed to `/admin/schedule` "go to dashboard" regardless of role/auth (shared with `/error/404`); it now targets `/me/feed`, the feed-first home, labelled "go to feed" / «До стрічки». See [`../404/spec.md`](../404/spec.md) Discrepancies for the full note (and the still-open `/account/sign-out` Cancel).
- No distinct copy/action for "this failure might be transient — retry" vs. a hard failure; a single static message covers all 500s.
