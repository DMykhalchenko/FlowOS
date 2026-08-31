# Complete phone signup (`/account/complete-phone-signup-form`) — page spec

| field | value |
|---|---|
| **Route** | `/account/complete-phone-signup-form` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/CompletePhoneSignupPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Mockup** | *(none yet)* |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Closes the hole named in [`../sign-in/spec.md`](../sign-in/spec.md#the-phone-field-and-why-it-is-not-verified-here-4788):
«Continue with Google»/«Continue with Facebook» used to provision a full Student account with no
phone at all, because an OAuth callback has no form to ask on (#4821). This is that form — a
**single-purpose interstitial**, exactly the shape of [`../complete-facebook-signup-form/spec.md`](../complete-facebook-signup-form/spec.md)
(its own single-purpose interstitial for a missing email), not a general account-completion form. It
collects exactly one field, whatever provider sent the person here.

Reached from three places, never navigated to directly:

- `HandleGoogleCallback`'s new-account branch (email already known from the Google claim).
- `HandleFacebookCallback`'s new-account-with-email branch (email already known from the Facebook claim).
- `HandleCompleteFacebookSignup`, chained here **after** its own email step, when Facebook withheld the
  email too — the typed email is carried through as a hidden field rather than re-derived from the
  provider claim, since it never came from one.

Account creation itself happens in `HandleCompletePhoneSignup`, not in any of the three callers above —
the same shape as `HandleCompleteFacebookSignup` creating the account only after the email is in hand.

**The account is created with the number UNVERIFIED, and nothing on this screen can change that** —
same constraint as the phone field on [`../sign-in/spec.md`](../sign-in/spec.md#the-phone-field-and-why-it-is-not-verified-here-4788):
verification needs a studio's Telegram bot, and a person on this screen belongs to no studio yet.

## Component inventory

**`FlowLineField`** (`type="tel"`, `autocomplete="tel"` — same field the register form and the
settings-page phone editor use) + **`AuthDock`** (back-to-sign-in · confirm/continue) +
**[`AuthLangTheme`](../../../components/AuthLangTheme/spec.md)** (`.auth-util`) — the same dock shape
and chrome as the rest of the auth funnel. Unlike `CompleteFacebookSignupPage`'s plain `<input>`
(a recorded discrepancy there, #2449), this page uses the canon `FlowLineField` from the start — no
reason to add a second instance of a defect already flagged for removal on its sibling.

Order is **fields → `.auth-util` → `AuthDock`**, as on every other page in this funnel. The switcher
and dock are rendered **outside the `<form>`** (#3929) for the same reason as
[`../complete-facebook-signup-form/spec.md`](../complete-facebook-signup-form/spec.md#component-inventory):
`FlowLanguageSwitcher` is itself a `<form>` posting to `/culture/set`, and a nested `<form>` is dropped
by the HTML parser.

## Behaviour

- Single phone field, posted to `/account/complete-phone-signup` (server endpoint naming, singular
  "signup" — same convention as the Facebook sibling).
- `ReturnUrl` and `Email` both carried as hidden fields. `Email` is populated only on the
  Facebook-no-email chain (see Purpose); on the Google and Facebook-with-email paths it is empty and
  the server re-derives the email from the external login's own claim.
- Errors surface via `?error=<code>` → localized inline banner: `phone_number_required` /
  `phone_number_invalid` / `create_failed`. `phone_number_invalid` fires when the typed value fails
  `FlowOS.BuildingBlocks.Domain.Contact.PhoneNumber.TryCreate` — the same parser the register form and
  the settings-page editor use, so the three doors cannot disagree about what a phone number is.
- A session that has gone stale (external login cookie expired between the OAuth callback and this
  submit) redirects to sign-in with `?error=phone_session_expired`, mirroring `facebook_session_expired`.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | N/A — static form. |
| validation failure | Native `required`/`type=tel` only; server-side failures via `?error=<code>` round-trip. |
| mutation pending | Not implemented — the Continue button has no disabled/loading state during submit, same as the Facebook sibling. |
| mutation failure | `?error=<code>` banner, form re-rendered so the user can retry. |

## Discrepancies / backlog

- None yet — this page starts on the canon `FlowLineField`, so it does not inherit the plain-`<input>`
  discrepancy still open on [`../complete-facebook-signup-form/spec.md`](../complete-facebook-signup-form/spec.md#discrepancies--backlog).
