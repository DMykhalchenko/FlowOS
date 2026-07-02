# Sign-in / Register (`/account/sign-in`) — page spec

| field | value |
|---|---|
| **Route** | `/account/sign-in` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/SignInPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — no dedicated auth archetype exists yet, see Discrepancies |
| **Mockup** | `./mockup.html` *(present but empty — 0 bytes, see Discrepancies)* |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | washi-done (code) — spec upgraded from stub |

## Purpose

Unified email/password + social sign-in and registration on one route (TRC-UI-AUTH-001). `/account/register` is not a separate implementation — it 302-redirects here with `?mode=register` (see [`../register/spec.md`](../register/spec.md)). Mode toggling is client-side Blazor state, no navigation.

## Component inventory

Canon vocabulary used: **`FlowLineField`** (email/password/full-name/confirm-password) · **`AuthDock`** — a 3-key contextual dock (mode-toggle · socials-sheet-toggle · confirm), same shape as the editing-surface contextual dock (component-canon §4a) but purpose-built for auth. Social sign-in is a bottom-sheet (`auth-sheet`) listing only configured providers (`IAuthenticationSchemeProvider` — Google / Facebook conditionally rendered), never a placeholder for an unconfigured provider.

## Behaviour

- **Fields:** Email (always) · Full name (register mode only) · Password (with a forgot-password link, register mode only shows Confirm password).
- **Mode toggle** (`AuthDock` left key): flips Sign-in ↔ Register in place; resets the socials sheet closed.
- **Socials toggle** (`AuthDock` middle key): opens/closes the provider sheet. Sheet content is conditional: shows Google/Facebook buttons only for configured schemes, else a "no providers" message.
- **Confirm** (`AuthDock` right key, lit): submits the underlying HTML form (`method="post"`) — `/account/login` in sign-in mode, `/account/register` in register mode. This is a server-posted form, not a Blazor-intercepted submit.
- **Query-driven state:** `?mode=register|sign-in`, `?error=<code>` (mapped to a localized message per code — invalid/locked/missing/google_*/facebook_*), `?ReturnUrl=`, prefill `?email=`/`?fullname=` (used when redirected back from a failed register attempt to preserve entered values).
- **Success:** redirects to `ReturnUrl` or `/dashboard` (server-side; not visible in this component).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | None needed — page is static markup + a fast `OnInitializedAsync` scheme lookup; no data fetch to gate render. |
| validation failure | Native HTML5 `required`/`type=email` field validation; server-side failures come back as `?error=<code>` → inline `role="alert"` banner above the form. |
| unauthorized (401) | N/A — this *is* the sign-in surface. |
| mutation pending | Not implemented client-side — the confirm key has no disabled/spinner state while the POST is in flight (see Discrepancies). |
| mutation failure | `?error=<code>` round-trip after redirect; prefilled email/full name preserved so the user doesn't retype. |

Other required-states rows (background refresh, empty data, partial failure, forbidden, tenant missing, mutation success) do not apply — this is a stateless credential form, not a data surface.

## Discrepancies / backlog

- `mockup.html` exists but is **0 bytes** — either restore the intended mockup or remove the dangling reference from the field table.
- The confirm key has no in-flight/disabled state during the POST round-trip (page-canon §8 "mutation pending") — a slow auth request currently gives no feedback beyond the browser's own navigation spinner.
- No password show/hide toggle here, unlike `/account/reset-password` (`FlowIcon` visibility toggle) — minor inconsistency across the auth funnel, not necessarily a defect.
- Archetype field has no true "Auth" archetype to point to (`archetypes.md` only defines Tenant-Mobile/Tenant-Desktop/Admin/Public-Marketing) — flagged for the whole Public/Auth facet, not just this page.
