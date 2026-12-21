# Reset password (`/account/reset-password`) — page spec

> **#7530 (board `LinkExpired`, DEC-292 item 6):** a reset link that no longer works is the shared screen `ExpiredLink` — «Посилання застаріло», what it was, why («строк або вже використано» — an Identity token cannot tell expired from used, until #7531), ONE action. The same screen serves the Telegram sign-in link on `/account/sign-in?error=telegram_link_expired` (reason «строк дії минув») and mirrors the invitation's gone state on `/invite/{token}`.

> **D33 (DEC-294, owner 2026-10-13):** the rules (≥ 10, a digit, upper and lower case, a symbol) are shown before an error and tick as typed; after the change other devices are signed out and this one stays.

> **Built in #7537 (layer 1 of 3).** `PasswordRules` renders the rules from the `IdentityOptions` the reset is judged by (rows: length · upper and lower · digit and symbol; a rule the policy does not ask for is not listed), `wwwroot/js/password-rules.js` ticks them as typed (delegated on `document`, no circuit; without it the list is still true, only never ticked). The page shows «Для {email}.» under the title «Новий пароль», the one line about other devices, and the key «Зберегти й увійти»: after `ResetPasswordAsync` (which rotates the security stamp) and the revoke of other clients' refresh tokens, `HandleResetPassword` signs THIS device in and goes home — except for an operator-locked, locked-out or not-yet-allowed account, which gets the plain «done» screen as before (no lock is disclosed by this door). Boards: `NewPassword` (all met), `NewPasswordPartial` (typed in part).

| field | value |
|---|---|
| **Route** | `/account/reset-password` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Account/ResetPasswordPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Board** | `canvas/NewPassword.html`, `canvas/LinkExpired.html`, `canvas/DeskSignIn.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | scaffolded — spec pending → this pass |


> **DEC-158 (ratified 2026-10-02, #6913) — auth confirm keys are in the flow.** The confirm key is an `AuthSubmit` **inside the form**, under the new password — no `AuthDock`; **back** is a plain link. The form asks for the new password **once**: the field's eye toggle shows what was typed, so «Confirm password» is gone. `/account/reset-password` still compares a `ConfirmPassword` if a stale tab sends one, and no longer requires it. Layout contract: [`../sign-in/spec.md`](../sign-in/spec.md) → *Layout*. Prose below that describes `AuthDock` keys for this page is the pre-DEC-158 shape.

## Purpose

Landing page for the emailed password-reset link (`?Email=&Token=`); sets a new password and hands back to [`../sign-in/spec.md`](../sign-in/spec.md).

## Component inventory

**`FlowLineField`** (New password · Confirm password — both `Type="password"`, so both carry the component's built-in `.lf-eye` show/hide toggle) · hidden `Email`/`Token` inputs · **`AuthDock`** (back-to-sign-in · set-new-password) · **[`AuthLangTheme`](../../../components/AuthLangTheme/spec.md)** (`.auth-util`) — the `FlowLanguageSwitcher` (`Separated="true"`) with the **theme toggle stacked under it**.

The theme toggle moved here in **#3850** (the live flow #3850 was reported from was a reset-password one). It used to sit top-right of the card, rendered by `AccountLayout`, while `/account/sign-in` had stacked it since #2656 — so moving between the two made it jump corner-to-corner. The stack is now the norm for the whole funnel and `AccountLayout` renders no toggle at all.

**Alignment is centred at every width (#3850).** It was `flex-start` below 768px and centred above, while `/account/sign-in` centred it at both — the same page-by-page drift #3850 was filed for, one axis over.

The switcher is rendered **unconditionally**, outside the state branches (same placement as `/account/verify-email`) — it is present in all four states below, not only where the form is. It was inside the form branch until #3849, which left the invalid/expired-link state with no way to change locale.

**It must stay outside the `<form>`, on every auth page.** `FlowLanguageSwitcher` is itself a `<form>` posting to `/culture/set`, and a nested `<form>` is dropped by the HTML **parser** — so in the *server-rendered* DOM the EN|UA keys become `type="submit"` buttons of the *enclosing* form, and pressing one submits the password form instead of switching language.

The reason this is easy to miss: Blazor's circuit re-inserts the switcher node through DOM APIs (which permit the nesting the parser refuses), so the page repairs itself once interactivity connects, and any check that waits for the circuit sees a working switcher. Measured in Chrome with script execution disabled (parse-only DOM):

| markup | forms in DOM | owner of the EN\|UA keys |
|---|---|---|
| nested (pre-#3849, still `/account/forgot-password` — see #3924) | `["/account/forgot-password"]` | `/account/forgot-password` ✗ |
| hoisted (this page, post-#3849) | `["/account/reset-password", "/culture/set"]` | `/culture/set` ✓ |

`/account/sign-in` already places `.auth-util` after `</form>` for this reason.

**Canon render order (post-#3969): fields → EN|UA → AuthDock**, matching `/account/forgot-password` and `/account/verify-email`. `AuthDock` is hoisted out of the `<form>` alongside the switcher — leaving it inside painted it above `.auth-util`, the reverse of every sibling page — and its confirm key submits via `form="rpf"`, the same pattern `ForgotPasswordPage` uses.

## Behaviour

Four mutually exclusive render states, resolved in this order:
1. **Invalid link** — `Token` or `Email` missing from the query string → inline error, no form.
2. **Done** (`?Done=true`) — success message + inline link to sign-in; form not rendered.
3. **Error** (`?Error=<code>`) — form rendered *with* an inline error banner above it (`mismatch` / `failed` / `missing`, localized).
4. **Ready** — the default: hidden `Email`/`Token` fields + New password + Confirm password, posted to `/account/reset-password`.

A "Back to sign-in" footer link is shown whenever the form itself is not the primary content (Done, or Invalid-link).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | None — state is derived synchronously from query params, no fetch. |
| validation failure | Server round-trip only (`?Error=mismatch|failed|missing`) — no client-side password-confirmation-match check before submit. |
| mutation pending | Not implemented — no disabled/spinner state on Set-new-password during the POST. |
| mutation success | `Done` state. |
| mutation failure | `Error` state, form re-rendered so the user can retry without re-navigating. |

## Discrepancies / backlog

- No client-side "passwords match" check — a mismatch is only caught after a full server round-trip (`error=mismatch`). Could be tightened to instant inline validation per component-canon §4a ("Validation … per-field, inline").
- ~~Plain `<input>` fields rather than `FlowLineField`, same drift noted on `/account/forgot-password`.~~ **RESOLVED** — both password fields are `FlowLineField` (the remaining plain inputs are the hidden `Email`/`Token` carriers, not form fields), verified `src/Web/FlowOS.Web.UI/Components/Pages/Account/ResetPasswordPage.razor:34-44` (canon-rot sweep #2449).
