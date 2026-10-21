# Complete Facebook signup (`/account/complete-facebook-signup-form`) — page spec

| field | value |
|---|---|
| **Route** | `/account/complete-facebook-signup-form` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/CompleteFacebookSignupPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Board** | `canvas/SignUpName.html`, `canvas/SignInMore.html`, `canvas/DeskSignIn.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | scaffolded — spec pending → this pass |


> **DEC-158 (ratified 2026-10-02, #6913) — auth confirm keys are in the flow.** The confirm key is an `AuthSubmit` **inside the form**, under the email field — no `AuthDock`; **back to sign-in** is a plain link. Layout contract: [`../sign-in/spec.md`](../sign-in/spec.md) → *Layout*. Prose below that describes `AuthDock` keys for this page is the pre-DEC-158 shape.

## Purpose

Facebook OAuth fallback: Facebook does not always return a verified email in its token claims. When the callback lacks one, the user is routed here to supply it manually before account creation completes. This is a **single-purpose interstitial**, not a general account-completion form — it collects exactly one field.

## Component inventory

Plain `<input type=email class="flow-field">` (not `FlowLineField` — see Discrepancies) + **`AuthDock`** (back-to-sign-in · confirm/continue) + **[`AuthLangTheme`](../../../components/AuthLangTheme/spec.md)** (`.auth-util`) — the `FlowLanguageSwitcher` (`Separated="true"`) with the **theme toggle stacked under it** (#3850; it used to sit top-right of the card, rendered by `AccountLayout`) — the same dock shape and the same chrome as the rest of the auth funnel.

Order is **fields → `.auth-util` → `AuthDock`**, as on [`../sign-in/spec.md`](../sign-in/spec.md), [`../forgot-password/spec.md`](../forgot-password/spec.md) and [`../reset-password/spec.md`](../reset-password/spec.md). The switcher and dock are rendered **outside the `<form>`** (#3929) — `FlowLanguageSwitcher` is itself a `<form>` posting to `/culture/set`, and a nested `<form>` is dropped by the HTML **parser**, so in the server-rendered DOM the EN|UA keys became `type="submit"` buttons of the enclosing signup form and pressing one submitted the signup instead of switching language. The dock is lifted out with it (hoisting only the switcher would have left it painted above a still-inside dock but reached after it in tab order) and its confirm key submits by `form="cfsf"`. Same fix as [`../reset-password/spec.md`](../reset-password/spec.md#component-inventory) (#3849) and [`../forgot-password/spec.md`](../forgot-password/spec.md#component-inventory) (#3924).

## Behaviour

- Single email field, posted to `/account/complete-facebook-signup` (note: singular "signup", differs from the page route's "-form" suffix — server endpoint naming, not a bug).
- `ReturnUrl` carried as a hidden field.
- Errors surface via `?error=<code>` → localized inline banner: `email_required` / `invalid_email` / `email_taken` / `create_failed`. `invalid_email` (#4761) fires when the typed address fails basic shape validation (`FlowOS.BuildingBlocks.Domain.Contact.Email.TryCreate`) — it cannot catch a typo that still parses as a valid address (e.g. a wrong-but-well-formed domain), only a malformed one.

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
