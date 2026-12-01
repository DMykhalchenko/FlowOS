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
| **Status** | washi-done — two-phase SMS verification (DEC-116/DEC-117, #5143) |


> **DEC-158 (ratified 2026-10-02, #6913) — auth confirm keys are in the flow.** The confirm key is an `AuthSubmit` **inside each phase's form** (number → «Продовжити», name + code → «Підтвердити») — no `AuthDock`; **back / change number** is a plain link under the form. The name and the code are already one screen here. Layout contract: [`../sign-in/spec.md`](../sign-in/spec.md) → *Layout*. Prose below that describes `AuthDock` keys for this page is the pre-DEC-158 shape.

## Purpose

Closes the hole named in [`../sign-in/spec.md`](../sign-in/spec.md#the-phone-field-and-why-it-is-not-verified-here-4788):
«Continue with Google»/«Continue with Facebook» used to provision a full Student account with no
phone at all, because an OAuth callback has no form to ask on (#4821). This is that form — a
**single-purpose interstitial**, exactly the shape of [`../complete-facebook-signup-form/spec.md`](../complete-facebook-signup-form/spec.md)
(its own single-purpose interstitial for a missing email), not a general account-completion form.

Reached from three places, never navigated to directly:

- `HandleGoogleCallback`'s new-account branch (email already known from the Google claim).
- `HandleFacebookCallback`'s new-account-with-email branch (email already known from the Facebook claim).
- `HandleCompleteFacebookSignup`, chained here **after** its own email step, when Facebook withheld the
  email too — the typed email is carried through as a hidden field rather than re-derived from the
  provider claim, since it never came from one.

Account creation itself happens in `HandleCompletePhoneSignupConfirm` (the second phase below), not in
any of the three callers above — the same shape as `HandleCompleteFacebookSignup` creating the account
only after the email is in hand.

**DEC-116 originally had this screen route straight into Telegram binding, never collecting a typed
number at all; DEC-117 corrects that same day.** A typed number is not the defect — the defect was a
typed number stored as `PhoneNumberConfirmed = false` **forever**, with no channel behind it. This page
keeps the typed field and instead gates account creation on an SMS one-time code (DEC-117's reserve
verification channel, #5147): **the account is created with the number ALREADY verified, never with it
merely typed.**

## Two phases, one route

The route renders one of two phases, switched by the `phase` query param — the same
`[SupplyParameterFromQuery]`-driven state pattern `ForgotPasswordPage`/`VerifyEmailPage` already use for
their own post-submit states, not a new pattern:

1. **`phase` absent (default) — phone entry.** One `FlowLineField` (`type="tel"`), submitted to
   `POST /account/complete-phone-signup`. The handler validates the number, sends an SMS code (#5147's
   `SendPhoneVerificationCodeCommand`), and redirects to phase 2 with the **canonical** phone (the
   `AccountPhoneKey` value the code was actually sent to, never the raw typed string) in a sealed HttpOnly cookie
   (`CodeStepPhoneCookie`, #11917) — **the address carries no phone number**: an address is written to browser history,
   server and proxy logs and the Referer of every link followed from the page. A `?phone=` in an incoming link is never read;
   with no cookie `phase=code` shows phase 1.
2. **`phase=code` — code entry.** The canonical phone from step 1 renders as **static text**
   ("Код надіслано на +380…"), never a re-editable field — re-typing a different number here could never
   match the code that was actually sent, so nothing on this phase lets it drift from what phase 1 sent
   to. One `FlowLineField` (`type="text"`, `inputmode="numeric"`, `autocomplete="one-time-code"`,
   `MaxLength="6"`) for the 6-digit code, submitted to `POST /account/complete-phone-signup/confirm`
   together with the phone as a hidden field. Success creates the account with `PhoneNumberConfirmed =
   true`; failure redirects back to `phase=code` with `?error=<code>`, the phone kept in the cookie.

**"Change number" (phase 2's back link) returns to phase 1 with the field empty (the number is in no address, #11917), not a resend
button.** Resubmitting phase 1 sends a fresh code to whatever number is in the field — same action,
whether the person mistyped the number or simply wants the code again. No separate resend affordance,
no countdown timer: one action covers both cases, and the rate limits below are what stop it being
abused as a resend loop.

## Component inventory

**`FlowLineField`** (phase 1: `type="tel"`, `autocomplete="tel"`, same field the register form and the
settings-page phone editor use; phase 2: `type="text"`, `inputmode="numeric"`, `autocomplete="one-time-
code"`, `MaxLength="6"`) + **`AuthDock`** (back · confirm/continue) +
**[`AuthLangTheme`](../../../components/AuthLangTheme/spec.md)** (`.auth-util`) — the same dock shape
and chrome as the rest of the auth funnel. Unlike `CompleteFacebookSignupPage`'s plain `<input>`
(a recorded discrepancy there, #2449), this page uses the canon `FlowLineField` throughout — no reason
to add a second instance of a defect already flagged for removal on its sibling.

Order is **fields → `.auth-util` → `AuthDock`**, as on every other page in this funnel, on **both**
phases. The switcher and dock are rendered **outside the `<form>`** (#3929) for the same reason as
[`../complete-facebook-signup-form/spec.md`](../complete-facebook-signup-form/spec.md#component-inventory):
`FlowLanguageSwitcher` is itself a `<form>` posting to `/culture/set`, and a nested `<form>` is dropped
by the HTML parser.

## Behaviour

- Phase 1 posts to `/account/complete-phone-signup`; phase 2 posts to
  `/account/complete-phone-signup/confirm` — two routes, not one, so each can carry its **own** rate
  limit: `phone-otp-send` (an SMS costs money per send) and `phone-otp-verify` (the aggregate's own
  5-attempt ceiling caps guesses against one code, but not the number of codes requested) respectively —
  the same policies `PhoneOtpEndpoints` (#5147) already defines, applied here rather than duplicated.
- `ReturnUrl` and `Email` are carried as hidden fields through both phases. `Email` is populated only on
  the Facebook-no-email chain (see Purpose); on the Google and Facebook-with-email paths it is empty and
  the server re-derives the email from the external login's own claim.
- Phase 1 errors surface via `?error=<code>` → localized inline banner: `phone_number_required` /
  `phone_number_invalid` / `otp_send_failed`. `phone_number_invalid` now fires when the typed value fails
  `AccountPhoneKey.TryCreate` (DEC-117's canonical-key parser — the same one `SendPhoneVerificationCode`/
  `VerifyPhoneVerificationCode` use), not the contact `PhoneNumber` parser the pre-#5143 version of this
  page used: the two calls that follow must agree on the exact canonical value, so validating with a
  different, more permissive parser here would let a value through that those calls then reject.
- Phase 2 errors surface via `?phase=code&error=<code>`, phone preserved: `otp_code_required` /
  `otp_incorrect` / `otp_expired` / `otp_already_used` / `otp_attempts_exceeded` / `otp_not_found` /
  `create_failed` — mapped from the dot-namespaced domain errors `VerifyPhoneVerificationCodeCommand`
  throws (`auth.phone_otp_incorrect`, `auth.phone_otp_expired`, etc.).
- A session that has gone stale (external login cookie expired between the OAuth callback and either
  submit) redirects to sign-in with `?error=phone_session_expired`, mirroring `facebook_session_expired`.
- **Phase 2 asks for the person's name, and it is REQUIRED (#5205).** The field is prefilled with the
  provider's `ClaimTypes.Name` when the provider sent one, and empty when it did not (Facebook today;
  Google depending on scopes) — so the person confirms a name they can see instead of discovering one
  later. Until #5205 the endpoint fell back to `?? email` and the account was permanently named with its
  own **email address**: `StudentProfile.Provision` refuses an empty display name, so a fabricated value
  was the only way the flow could proceed, and the address is what it fabricated. Owner ruling
  2026-09-06 approved fixing the class. The name is carried through a failed submit in `?fullname=`,
  like `email` and `phone` already are, and an empty one comes back as
  `?phase=code&error=display_name_required` **before the OTP is consumed** — a missing name must not
  burn a code the person then has to re-request.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | N/A — static form, both phases. |
| validation failure | Native `required`/`type=tel` (phase 1), `required`/`MaxLength` (phase 2) only; server-side failures via `?error=<code>` round-trip. |
| **name missing on phase 2 (#5205)** | `?phase=code&error=display_name_required`, rendered through the same inline `role="alert"` banner, with the typed code and the phone preserved. Checked BEFORE `VerifyPhoneVerificationCodeCommand` runs, so the code survives the round-trip. No name is ever derived from the email address, and none is invented: the person is asked. |
| mutation pending | Not implemented — the Continue/Confirm button has no disabled/loading state during submit, same as the Facebook sibling. |
| mutation failure | `?error=<code>` banner, form re-rendered on the same phase so the user can retry. |

## Discrepancies / backlog

- None yet — this page starts on the canon `FlowLineField` on both phases, so it does not inherit the
  plain-`<input>` discrepancy still open on
  [`../complete-facebook-signup-form/spec.md`](../complete-facebook-signup-form/spec.md#discrepancies--backlog).
