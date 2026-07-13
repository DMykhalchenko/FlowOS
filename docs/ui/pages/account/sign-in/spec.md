# Sign-in / Register (`/account/sign-in`) — page spec

| field | value |
|---|---|
| **Route** | `/account/sign-in` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/SignInPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — no dedicated auth archetype exists yet, see Discrepancies |
| **Mockup** | `./mockup.html` — flat form + responsive dock (ready / register / validation-failure states, light + dark, mobile + desktop) |
| **Эталон** | TRC-UI-AUTH-001 · [`./mockup.html`](./mockup.html) |
| **Status** | washi-done — flat-form + dock redesign (Smith 2026-07-06/07) |

## Layout (responsive) — flat form, dock like the nav-dock

No panel: the form sits on the page tone (§0 lines-not-boxes). The `AuthDock` **is** the nav-dock — same `--dock` pill, 80px keys, hover/active/press-sink, lit-confirm glow (only the content differs).

- **Language** is the `FlowLanguageSwitcher` in its **`Separated`** variant (`EN | UA`, active emphasized), sized inline with the surrounding text.
- **Mobile (<768px):** dock floats **fixed at the screen bottom**; a util row under the password holds `EN | UA` (left) + Forgot (right); privacy caption sits just above the dock.
- **Desktop (≥768px, page-canon "dock below the floating window"):** the window floats full-height — form at top, the dock drops to the **lower part of the screen** (in-flow, `margin-top:auto`), `EN | UA` **centered** in the gap (~the distance the title sits from the top), Forgot moves up to the **password level**, privacy under the dock.

## Purpose

Unified email/password + social sign-in and registration on one route (TRC-UI-AUTH-001). `/account/register` is not a separate implementation — it 302-redirects here with `?mode=register` (see [`../register/spec.md`](../register/spec.md)). Mode toggling is client-side Blazor state, no navigation.

## Component inventory

Canon vocabulary used: **`FlowLineField`** (email/password/full-name/confirm-password) · **`AuthDock`** — a 3-key contextual dock (mode-toggle · socials-sheet-toggle · confirm), same shape as the editing-surface contextual dock (component-canon §4a) but purpose-built for auth. Social sign-in is a bottom-sheet (`auth-sheet`) listing only configured providers (`IAuthenticationSchemeProvider` — Google / Facebook conditionally rendered), never a placeholder for an unconfigured provider.

## Behaviour

- **Fields:** Email (always) · Full name (register mode only) · Password (with a forgot-password link, register mode only shows Confirm password). **Email is autofocused on load** (#2234).
- **Theme toggle** (#2234): `AccountLayout` carries a theme toggle (moon/sun, top-right of the card), wired via a delegated `app.js` listener (static-SSR — no Blazor circuit). The public surface (landing + auth, `[data-public-surface]`) defaults to washi light for anonymous visitors but **honors an explicit stored choice** (`flowos-theme`) so the toggle persists across landing ↔ auth without the theme flipping (#2233).
- **Mode toggle** (`AuthDock` left key): flips Sign-in ↔ Register in place; resets the socials sheet closed.
- **Socials toggle** (`AuthDock` middle key): opens/closes the provider sheet. Sheet content is conditional: shows Google/Facebook buttons only for configured schemes, else a "no providers" message.
- **Confirm** (`AuthDock` right key, lit): submits the underlying HTML form (`method="post"`) — `/account/login` in sign-in mode, `/account/register` in register mode. This is a server-posted form, not a Blazor-intercepted submit.
- **Query-driven state:** `?mode=register|sign-in`, `?error=<code>` (mapped to a localized message per code — invalid/locked/missing/google_*/facebook_*/invite_*), `?ReturnUrl=`, prefill `?email=`/`?fullname=` (used when redirected back from a failed register attempt to preserve entered values).
- **Invited registration (#2168):** `/invite/{token}` redirects an anonymous visitor here with `?mode=register&invite=<token>&invited=<FirstName>&studio=<StudioName>`. The page then shows one line above the form — *«{studio} запрошує вас приєднатися як {invited}»* — and carries the token in a hidden `Invite` field, which `/account/register` spends the moment the account exists. A person arriving from an invite is not registering into nothing: they are joining a studio that already knows their name, and saying so is what makes the next field feel like an answer.
- **A refused invitation says WHICH way it failed**, never a blank register form: `invite_unknown`, `crm.invitation_expired`, `crm.invitation_already_accepted`, `crm.invitation_revoked`, `crm.client_already_linked_to_different_actor` each map to their own message. "This link doesn't work" sends the person to ask the practitioner a question the practitioner also cannot answer.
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

- ~~`mockup.html` exists but is **0 bytes** — either restore the intended mockup or remove the dangling reference from the field table.~~ **RESOLVED** — the mockup was restored 2026-07-07; `docs/ui/pages/account/sign-in/mockup.html` is 12461 bytes (canon-rot sweep #2449).
- The confirm key has no in-flight/disabled state during the POST round-trip (page-canon §8 "mutation pending") — a slow auth request currently gives no feedback beyond the browser's own navigation spinner.
- ~~No password show/hide toggle here, unlike `/account/reset-password` (`FlowIcon` visibility toggle) — minor inconsistency across the auth funnel.~~ **RESOLVED** — sign-in's password fields are `FlowLineField` (`SignInPage.razor:44-48`, `:58-62`) and `FlowLineField` renders the `.lf-eye` toggle for any `Type == "password"` (`src/Web/FlowOS.Web/Components/Shared/FlowLineField.razor:33-48`), so both pages behave identically (canon-rot sweep #2449).
- Archetype field has no true "Auth" archetype to point to (`archetypes.md` only defines Tenant-Mobile/Tenant-Desktop/Admin/Public-Marketing) — flagged for the whole Public/Auth facet, not just this page.
