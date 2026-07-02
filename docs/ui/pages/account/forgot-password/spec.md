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

`FlowLineField`-equivalent (plain HTML `<label>` + `<input type=email>`, not yet the canon `FlowLineField` component — see Discrepancies) · **`AuthDock`** (back-to-sign-in · confirm/send).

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

- Uses a plain `<input class="flow-field">` rather than the canon `FlowLineField` component used on the sign-in page — inconsistent field implementation across the same auth funnel.
- No visible handling for a send failure distinct from success (mutation failure row above) — confirm this is deliberate reset-flow privacy (never confirm/deny an email exists) rather than an oversight before treating it as a gap.
