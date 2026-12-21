# Server error (`/error/500`) — page spec

> **D32 (DEC-292, owner 2026-10-13):** shows an error code with «Скопіювати»; the code goes into `/feedback`.

| field | value |
|---|---|
| **Route** | `/error/500` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Errors/ServerErrorPage.razor` |
| **Layout** | `ErrorLayout` (#8389) — wordmark left, language pair right, content left-aligned, actions pinned to the foot; no card, no theme toggle |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../../account/sign-in/spec.md`](../../account/sign-in/spec.md) Discrepancies |
| **Board** | `canvas/Error500.html`, `canvas/Maintenance.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-IA-NAV-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

The shared 500 surface — the app shell's `ErrorBoundary` fallback destination (component-canon §10) for an unhandled server-side failure.

## Component inventory

`<h1>` «Щось пішло не так», «Помилка на нашому боці, не у вас. Ваші записи й оплати на місці.», the **code row** («Код помилки — для підтримки», the code, «Скопіювати»), the line «Ми вже отримали звіт…», and at the foot the primary pill «Спробувати ще раз» and the text action «Написати в підтримку». **No theme toggle** (#2683).

## Behaviour

- **The code** is the failed request's `CorrelationId` — the id every Serilog line of that request carries — shown as its first eight characters in two groups of four («7F3A-21C0»), so support finds the log lines by prefix. It is opaque by construction: an identifier, never a message or a stack (`ErrorReference`). It reaches this page in a cookie: `StatusCodePages` turns a 500 into a redirect that drops the request, so `ServerErrorReferenceMiddleware` (inside that redirect) leaves two short cookies — `flowos-error-ref` and `flowos-error-from` — five minutes, `Path=/error`, HttpOnly. The page is prerendered with them and persists the result across the circuit handover (`[PersistentState]`). With no cookie (the page opened by hand) no code is shown.
- «Скопіювати» copies the code (`app.js`, delegated `[data-copy]`; the selection copy is the fallback where the clipboard API is absent, i.e. a non-secure context) and reads «Скопійовано» for two seconds.
- «Спробувати ще раз» goes to the page that failed (`flowos-error-from`, a local non-error path only), else `/`. «Написати в підтримку» goes to `/feedback?message=Код помилки: …` (the form already prefills `message`).
- **An exception nobody handled** reaches this page too (#8432): `UnhandledExceptionMiddleware`, inside the labelling middleware and outside `DomainProblemDetailsMiddleware`, logs it once as an error carrying this same code («7F3A-21C0») and answers 500, so the redirect, the cookies and the page follow. A client that went away (`RequestAborted`) is not a fault and is not logged; a response that had already started cannot be changed and the exception continues, as before. `/api`, `/media`, `/feeds` and the other paths outside `StatusCodePages` still answer a bare 500 — they are not people on a page. Blazor circuit errors are a different path (`ErrorBoundary`, component-canon §10).

## Required states (page-canon §8)

This page *is* the generic unhandled-failure surface; it does not itself branch on any required-states row beyond simply existing as the fallback.

## Maintenance page (`Maintenance` board, DEC-292, #6971)

Not a route: `src/Web/FlowOS.Web/wwwroot/maintenance.html` is one self-contained file (fonts, wordmark, style and script inline) that Cloudflare fetches once and serves while the app is unreachable. Apply steps: flowos-ops `docs/runbooks/cloudflare-prod-edge.md`.

- **End time** comes from `<html data-until="HH:MM">`. Empty (the default) drops the time sentence and the first half of the footnote, so a short release never shows a stale time.
- **UA · EN.** Ukrainian by default, English when the app's culture cookie says so or the switch is pressed. The board carries only the Ukrainian text; the English wording was approved by the owner on 2026-12-14.
- **It reloads itself** when a request to its own address answers below 500; «Перевірити зараз» reloads at once.
- The board has no desktop or dark state: the page is the same column, centred, in the light theme.

## Discrepancies / backlog

- **Resolved (#2888):** the action pointed to `/admin/schedule` "go to dashboard" regardless of role/auth (shared with `/error/404`); it now targets `/me/feed`, the feed-first home, labelled "go to feed" / «До стрічки». See [`../404/spec.md`](../404/spec.md) Discrepancies for the full note (and the still-open `/account/sign-out` Cancel).
- No distinct copy/action for "this failure might be transient — retry" vs. a hard failure; a single static message covers all 500s.
