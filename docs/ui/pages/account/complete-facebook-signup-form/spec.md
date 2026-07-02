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

Plain `<input type=email class="flow-field">` (not `FlowLineField`) + a single unstyled `<button>` (`.signin-btn`) — no `AuthDock` here, unlike the rest of the auth funnel (see Discrepancies).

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

- The only page in the auth funnel using a bare `<button class="signin-btn">` instead of `AuthDock` — every sibling auth page (sign-in, forgot/reset-password, sign-out, onboarding) uses the dock pattern. Worth aligning for consistency, though the single-action nature of this page makes a 3-key dock a poor fit as-is (component-canon §4 "grouped actions" also forbids a full-width single-action button — this page currently violates that rule).
