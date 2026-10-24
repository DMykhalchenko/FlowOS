# Not found (`/error/404`) — page spec

> **D32 (DEC-292, owner 2026-10-13):** three address hints and «Знайти заняття».

| field | value |
|---|---|
| **Route** | `/error/404` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Errors/NotFoundPage.razor` |
| **Layout** | `ErrorLayout` (#8389) — wordmark left, language pair right, content left-aligned, actions pinned to the foot; no card, no theme toggle |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — shared shape with sign-in/errors, see [`../../account/sign-in/spec.md`](../../account/sign-in/spec.md) Discrepancies |
| **Board** | `canvas/Error404.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-IA-NAV-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The dedicated 404 surface. Also reused as the "not found" render target for other pages that must not confirm a resource's existence — e.g. a non-discoverable practitioner public page redirects here rather than rendering its own 404 (page-canon §7 projection contract example, "pre-Намір / not found" state).

## Component inventory

The ghost numeral «404» (Cormorant 76, 20% ink), `<h1>` «Такої сторінки немає», one line of body, **three numbered address hints** (D32-E1: `flowos.in.ua/s/назва`, `flowos.in.ua/p/імʼя`, «Свої записи — в «Актуальне» після входу»), a primary pill «Знайти заняття» (→ `/practitioners`, the public catalogue, for everyone: `/discover` sends an anonymous visitor to sign-in, and the owner (2026-10-24) is redirecting it to `/practitioners` too) and a text action «На головну» (→ `/`). **No theme toggle** (#2683) — `ErrorLayout` renders none; the language pair is `FlowLanguageSwitcher Separated`.

## Behaviour

Static. The two actions replace the single «До стрічки» → `/me/feed` of #2888: an anonymous visitor tapping it was only sent to sign-in, and the board (D32-E1, DEC-292) wants a way to find a class and a way home. Primary pill is `--cta-fill` / `--cta-ink` — the board's pair in the light theme, the canon pair in dark (component-canon §3c).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| unauthorized / forbidden / not-found boundary | This *is* the shared not-found surface other pages redirect to rather than leaking resource existence (page-canon §7). |

## Discrepancies / backlog

- **Resolved (#2888):** the action previously pointed to `/admin/schedule` regardless of role/auth — an anon or non-Admin visitor landed on an Admin route they couldn't use, and "go to dashboard" named a concept feed-first IA retired. It now targets `/me/feed` (the feed-first home, page-canon §6 — there is no dashboard), labelled "go to feed" / «До стрічки». An anonymous visitor who taps it is redirected to sign-in, which is the correct "home" for someone with no session, so copy and target no longer disagree for anon.
- Still open: `/account/sign-out`'s Cancel action hardcodes the same retired `/admin/schedule` (out of scope for #2888) — a single role-aware "home" helper would consolidate it. Cross-reference: FlowOS#1864 (orphan/gap route reconciliation).
