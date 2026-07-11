# Complete Facebook signup (`/account/complete-facebook-signup-form`) — page spec

| field | value |
|---|---|
| **Route** | `/account/complete-facebook-signup-form` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/CompleteFacebookSignupPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Mockup** | *(none yet)* |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Facebook OAuth fallback: Facebook does not always return a verified email in its token claims. When the callback lacks one, the user is routed here to supply it manually before account creation completes. This is a **single-purpose interstitial**, not a general account-completion form — it collects exactly one field.

## Component inventory

Plain `<input type=email class="flow-field">` (not `FlowLineField` — see Discrepancies) + **`AuthDock`** (back-to-sign-in · confirm/continue), the same dock shape as the rest of the auth funnel.

## Behaviour

- Single email field, posted to `/account/complete-facebook-signup` (note: singular "signup", differs from the page route's "-form" suffix — server endpoint naming, not a bug).
- `ReturnUrl` carried as a hidden field.
- Errors surface via `?error=<code>` → localized inline banner: `email_required` / `email_taken` / `create_failed`.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | N/A — static form. |
| validation failure | Native `required`/`type=email` only; server-side failures via `?error=<code>` round-trip. |
| mutation pending | Not implemented — the Continue button has no disabled/loading state during submit. |
| mutation failure | `?error=<code>` banner, form re-rendered so the user can retry. |

## Discrepancies / backlog

- ~~The only page in the auth funnel using a bare `<button class="signin-btn">` instead of `AuthDock` — every sibling auth page (sign-in, forgot/reset-password, sign-out, onboarding) uses the dock pattern. Component-canon §4 also forbids a full-width single-action button.~~ **RESOLVED** — the page uses `<AuthDock>` with two `.adk` keys (back to sign-in · continue), verified `src/Web/FlowOS.Web/Components/Pages/Account/CompleteFacebookSignupPage.razor:36-45` (canon-rot sweep #2449).
- **Email field is still a plain `<input class="flow-field">`, not the canon `FlowLineField`** (`CompleteFacebookSignupPage.razor:24-29`) — the sibling auth pages (sign-in, forgot-password, reset-password) have all moved onto `FlowLineField`; this one is the last plain field left in the funnel. (New bullet, canon-rot sweep #2449.)
