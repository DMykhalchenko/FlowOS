# Forgot password (`/account/forgot-password`) — page spec

| field | value |
|---|---|
| **Route** | `/account/forgot-password` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/ForgotPasswordPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Entry point of the password-reset flow: collect an email, request a reset link, hand off to [`../reset-password/spec.md`](../reset-password/spec.md) once the user follows the emailed link.

## Component inventory

**`FlowLineField`** (email) · **`AuthDock`** (back-to-sign-in · confirm/send) · **[`AuthLangTheme`](../../../components/AuthLangTheme/spec.md)** (`.auth-util`) — the `FlowLanguageSwitcher` (`Separated="true"`) with the **theme toggle stacked under it**.

The theme toggle moved here in **#3850**. It used to sit top-right of the card, rendered by `AccountLayout` — so navigating `/account/sign-in` → here made it jump from the bottom of the card to the corner, since sign-in had stacked it since #2656. The stack is now the norm for the whole funnel and `AccountLayout` renders no toggle at all.

**Alignment is centred at every width (#3850).** It was `flex-start` below 768px and centred above, while `/account/sign-in` centred it at both — the same page-by-page drift #3850 was filed for, one axis over.

The switcher is rendered **unconditionally**, outside the state branches — it is present in both states below, not only the one with the form. It was inside the form branch until #3924, which left the `Sent` state with no way to change locale. [`../reset-password/spec.md`](../reset-password/spec.md) records the same fix on that page (#3849).

Order is **fields → `.auth-util` → `AuthDock`**, as on [`../sign-in/spec.md`](../sign-in/spec.md) and [`../verify-email/spec.md`](../verify-email/spec.md). #3924 lifted the dock out of the form to keep it: hoisting only the switcher, past a dock that stayed inside the form, would have left EN|UA painted above the fixed dock but reached *after* it in the tab order (WCAG 2.4.3). The dock's confirm key submits by `form="fpf"`, the same association sign-in uses.

**It must stay outside the `<form>`, on every auth page.** `FlowLanguageSwitcher` is itself a `<form>` posting to `/culture/set`, and a nested `<form>` is dropped by the HTML **parser** — so in the *server-rendered* DOM the EN|UA keys become `type="submit"` buttons of the *enclosing* form, and pressing one submits the email form instead of switching language. Blazor's circuit re-inserts the switcher node through DOM APIs (which permit the nesting the parser refuses), so the page repairs itself once interactivity connects and any check that waits for the circuit sees a working switcher. Measured in Chrome with script execution disabled (parse-only DOM):

| markup | forms in DOM | owner of the EN\|UA keys |
|---|---|---|
| nested (pre-#3924) | `["/account/forgot-password"]` | `/account/forgot-password` ✗ |
| hoisted (post-#3924) | `["/account/forgot-password", "/culture/set"]` | `/culture/set` ✓ |

The full reasoning and the control measurement live in [`../reset-password/spec.md`](../reset-password/spec.md#component-inventory); `/account/sign-in` already places `.auth-util` after `</form>` for the same reason.

## Behaviour

- Two-state page keyed on the `Sent` query flag:
  - **Not sent** (`?Sent` absent/false): hint copy + email field + `AuthDock` (Back to sign-in · Send reset link). Submits `POST /account/forgot-password`.
  - **Sent** (`?Sent=true`): the form is replaced by a confirmation message and a single "Back to sign-in" link — the email field is not shown again.
- The language switcher sits below both branches and does not change with them (see *Component inventory*).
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
