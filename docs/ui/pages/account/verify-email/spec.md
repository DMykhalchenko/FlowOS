# Verify email (`/account/verify-email`) — page spec

| field | value |
|---|---|
| **Route** | `/account/verify-email` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/VerifyEmailPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Mockup** | *(none yet)* |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Landing page for the emailed "verify your email" link. Pure display — no form, no fields; the verification itself already happened server-side (via the emailed token) before this page renders its result.

## Component inventory

No form controls — there is nothing to input. Beyond plain text/links the page carries the funnel's two shared chrome pieces: **`AuthDock`** and **[`AuthLangTheme`](../../../components/AuthLangTheme/spec.md)** (`.auth-util`, locale + theme stacked as one unit), in the canon order **copy → `.auth-util` → `AuthDock`**. The theme half arrived with #3850, which moved the toggle out of `AccountLayout`'s card-top into this row on every auth page.

## Behaviour

Three mutually exclusive states, driven entirely by query flags — no fetch, no `@code` logic beyond two boolean parameters:

| Query | Rendered |
|---|---|
| `?Success=true` | Success message + inline link to sign-in. |
| `?Failed=true` | Failure message + link to "request a new link" (`/account/forgot-password` — reused, not a dedicated resend-verification flow, see Discrepancies) + a "back to sign-in" footer link. |
| *(neither)* | Hint copy only ("check your email") — this is the state shown immediately after registration, before the user has clicked the link. |

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | N/A — no fetch. |
| mutation success | `Success` flag state. |
| mutation failure | `Failed` flag state, with a recovery link. |

All other required-states rows do not apply — this is a static, stateless landing page for a link that already did its work server-side.

## Discrepancies / backlog

- The "Failed" state's recovery link points at `/account/forgot-password` (password reset), not a dedicated "resend verification email" action — reusing the password-reset flow to re-trigger email verification is a mismatch of intent that a user could find confusing. Worth confirming with product whether this is intentional reuse or a placeholder.
