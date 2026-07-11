# Forgot password (`/account/forgot-password`) — page spec

| field | value |
|---|---|
| **Route** | `/account/forgot-password` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/ForgotPasswordPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Mockup** | *(none yet)* |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Entry point of the password-reset flow: collect an email, request a reset link, hand off to [`../reset-password/spec.md`](../reset-password/spec.md) once the user follows the emailed link.

## Component inventory

**`FlowLineField`** (email) · **`AuthDock`** (back-to-sign-in · confirm/send).

## Behaviour

- Two-state page keyed on the `Sent` query flag:
  - **Not sent** (`?Sent` absent/false): hint copy + email field + `AuthDock` (Back to sign-in · Send reset link). Submits `POST /account/forgot-password`.
  - **Sent** (`?Sent=true`): the form is replaced by a confirmation message and a single "Back to sign-in" link — the email field is not shown again.
- No client-side validation beyond native `required`/`type=email`; the page never reveals whether the address exists (standard reset-flow privacy — server always "succeeds" into the Sent state).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | None — static page, no async fetch. |
| validation failure | Native HTML5 email validation only; no inline per-field error copy from the server is rendered (see Discrepancies). |
| mutation pending | Not implemented — no disabled/spinner state on the Send key during the POST. |
| mutation success | The `Sent` state itself *is* the success state. |
| mutation failure | Not distinguished from success — a failed send (e.g. mail provider error) is invisible to the user; the page always reaches the generic reset-flow "check your email" framing server-side. |

## Discrepancies / backlog

- ~~Uses a plain `<input class="flow-field">` rather than the canon `FlowLineField` component used on the sign-in page — inconsistent field implementation across the same auth funnel.~~ **RESOLVED** — the email field is a `FlowLineField` and the page sits on `AuthDock`, verified `src/Web/FlowOS.Web/Components/Pages/Account/ForgotPasswordPage.razor:28-32` and `:38` (canon-rot sweep #2449).
- ~~No visible handling for a send failure distinct from success (mutation failure row above) — confirm this is deliberate reset-flow privacy rather than an oversight.~~ **ANSWERED — deliberate, anti-enumeration.** The endpoint always redirects into the same "sent" state regardless of whether the address exists: `src/Web/FlowOS.Web/Account/AccountEndpoints.cs:300-316`, with the intent stated in code at `:315` ("Always redirect to the same 'sent' state to avoid user enumeration"). Not a gap — closed (canon-rot sweep #2449).
