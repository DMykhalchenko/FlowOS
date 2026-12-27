# Forgot password (`/account/forgot-password`) — page spec

> **D33 (DEC-294, owner 2026-10-13):** the answer goes to one «Перевірте пошту» screen shared with e-mail confirmation (where, the term, three hints, resend after 60 s).

| field | value |
|---|---|
| **Route** | `/account/forgot-password` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/ForgotPasswordPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Board** | `canvas/ForgotPassword.html`, `canvas/DeskForgotPassword.html`, `canvas/EmailSignIn.html`, `canvas/CheckMail.html`, `canvas/DeskSignIn.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | washi-done — widened from "forgot password" to "cannot get in" (DEC-120, #5225) |


> **DEC-158 (ratified 2026-10-02, #6913) — auth confirm keys are in the flow.** The confirm key is an `AuthSubmit` **inside each step's form**, directly under its field (email, phone, code) — no `AuthDock`. The dock's other two keys are plain links under the form: the **method toggle** (entry steps only) and **back**. `enterkeyhint` is `go` on email/phone and `done` on the code. Layout contract: [`../sign-in/spec.md`](../sign-in/spec.md) → *Layout*. Prose below that describes `AuthDock` keys for this page is the pre-DEC-158 shape.

## Purpose

**The one door for "I cannot get in", holding two paths** (owner ruling 2026-09-06, DEC-120 ruling 3).
The route name is unchanged; the concept is not "forgot password" any more.

- **Reset link by email** — the original flow, untouched: collect an email, send a reset link, hand off
  to [`../reset-password/spec.md`](../reset-password/spec.md).
- **SMS code to the account's number** — new. DEC-116 made the phone the account **identifier**, and an
  account created through the Telegram door (#5136) holds exactly one authenticator at creation: losing
  that Telegram account used to lose the FlowOS account outright, with nothing to reset, because such a
  person has neither a password nor an email for the path above. DEC-120 answers it: they prove the
  number again through the SMS reserve channel DEC-117 ratified and #5147 shipped, and are let back into
  the account that number already keys.

**The entry step** says under its form «Повернутися до входу» (boards `ForgotPassword`, `DeskForgotPassword`); the title is DEC-120's «Не можу увійти».

**Why one door and not two** (the alternative that was rejected): a person who has neither a password
nor an email cannot be expected to know which of two recovery pages is theirs. The door is named after
the situation — *I cannot get in* — and the two paths sit inside it.

**Recovery unlocks the account; it never moves the key.** Signing in this way permits binding a NEW
Telegram account (DEC-101's revoke-on-rebind), and it must never become a way to *change* the account's
phone number — that still requires proving ownership of the *new* number (DEC-116, unchanged).

## Component inventory

**`FlowLineField`** (email · phone · code — one field per state, never two at once) · **`AuthDock`** (back · method-toggle · confirm/send; two keys on the code step) · **[`AuthLangTheme`](../../../components/AuthLangTheme/spec.md)** (`.auth-util`) — the `FlowLanguageSwitcher` (`Separated="true"`) with the **theme toggle stacked under it**.

The phone and code fields are the same `FlowLineField` the email field already is, differing only in `Type`/`Autocomplete`/`Inputmode` — deliberately not a bespoke OTP control with per-digit boxes, which would be a second field pattern in a funnel that has exactly one (`component-canon.md` §4a). [`../complete-phone-signup-form/spec.md`](../complete-phone-signup-form/spec.md) makes the same choice for its own code step.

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

**Four states, on two axes** — `Method` (`email` default · `phone`) and, on the phone path, `Phase`
(`code`). Both are query-driven `[SupplyParameterFromQuery]` state, the same pattern
[`../complete-phone-signup-form/spec.md`](../complete-phone-signup-form/spec.md) already uses for its own
two phases on one route. No new mechanism, and no navigation between paths — switching method is a link.

| State | Renders | Submits to |
|---|---|---|
| `Method=email`, not sent *(default)* | hint + email field | `POST /account/forgot-password` |
| `Method=email`, `?Sent=true` | **The one «Перевірте пошту» screen (DEC-294 item 2, #7537; board `CheckMail`; component `CheckMail`, shared with `/account/verify-email`):** «‹ Назад» top-left (to sign-in), the sentence «Надіслали посилання для нового пароля на **<address>**. Воно діє …», three hints (spam · wrong address → `/account/forgot-password` · sign in by phone), the outline key «Надіслати ще раз · через 0:42» and a quiet «Увійти телефоном». The email field is not shown again. The `<address>` is the one the request carried, sealed in the `flowos_mail_check` cookie (`MailCheckClock`) — never a lookup, so the screen is the same for a registered and an unregistered address; with no readable cookie the sentence has no address. The term is read from the Identity token options. The 60 s are the server's: `POST /account/forgot-password/resend` sends again only when the cookie's moment is older than 60 s and otherwise answers like a send (the screen again); the countdown (`sign-in-resend.js`) only makes the wait visible. | `POST /account/forgot-password/resend` |
| `Method=phone`, no phase | hint + phone field (`type=tel`, `autocomplete=tel`) | `POST /account/forgot-password/phone` |
| `Method=phone`, `Phase=code` | the number the code went to + code field (`inputmode=numeric`, `autocomplete=one-time-code`) | `POST /account/forgot-password/phone/confirm` |

- **The method toggle is the `AuthDock`'s middle key**, exactly as the mode toggle is on
  [`../sign-in/spec.md`](../sign-in/spec.md) (`Sign-in ↔ Register` in place). The dock is three keys on
  both entry states — back · method-toggle · confirm — and two on the code step (back to the phone step ·
  confirm), which is the shape this page already shipped. No new component, no new pattern.
- The language switcher sits below every branch and does not change with them (see *Component inventory*).

### Anti-enumeration — inherited, not re-argued

This page has answered identically whether or not an address exists since it was written
(`AccountEndpoints.cs:315`, "always redirect to the same 'sent' state"). **The phone path inherits that
rule rather than making its own**, and it is what shapes both halves:

- **Send:** the phone step **always** advances to the code step — whether or not any account carries that
  number, and whether or not the SMS actually left. When no account carries it, **nothing is sent**, so
  no message is ever bought for a number nobody registered. A send failure is logged, never rendered:
  identical to the email path, where a mail-provider failure is already invisible by ratified design.
- **Verify: every failure collapses to ONE user-facing code** (`recovery_code_invalid`), unlike
  [`../complete-phone-signup-form/spec.md`](../complete-phone-signup-form/spec.md), which maps each OTP
  domain error to its own copy (`otp_not_found`/`otp_expired`/`otp_attempts_exceeded`/…). **That door can
  afford the detail and this one cannot**, and the difference is not stylistic: the signup door has
  already told the visitor whether the number is registered (`phone_already_registered`), so its detail
  reveals nothing new. Here, `auth.phone_otp_not_found` means *no code was ever sent*, which means *no
  account carries this number* — so rendering it distinctly would make the form an oracle for which
  numbers are registered. `attempts_exceeded` leaks the same fact one step later: an unregistered number
  can never reach it. The collapse therefore covers **all** verify outcomes, not only `not_found`.
- **Response TIME — the residual the collapse did not close, closed in #5249.** The response *content*
  was always identical, but a registered number cost a lookup **plus** a send — by #5249 that had grown
  to a binding lookup, a Telegram send and a possible SMS fallback — while an unregistered one returned
  after the lookup alone. The existence bit survived in the latency of a door whose entire purpose is to
  refuse that question.
  **Measured 2026-09-08 on the email twin of this door** (`POST /account/forgot-password`, from outside
  staging and through the same CDN a stranger reaches), seven interleaved pairs: **a median of 0.53s for
  a registered address against 0.16s for an unregistered one, with no reading of either set inside the
  other's range** — a ratio anyone could read off a stopwatch, needing no statistics. The phone door was
  deliberately **not** measured, because a measurement here spends real SMS; its shape is the same and its
  registered branch does strictly more work, which is an inference, not a reading.
  The fix is neither of the two options this paragraph had ruled too large. The send still happens and
  there is no constant-time façade: the door hands the whole send to `IDeferredWork` and answers, so the
  work runs **after** the response is written and both branches differ only by the lookup they both
  perform. The queue is **bounded and drops when full**, because these doors are anonymous; a dropped send
  is treated exactly as a failed send already is — logged, never rendered, since surfacing either is what
  would rebuild the oracle. The door itself also gained the rate limit it never had (its SMS sibling has
  carried one all along): while the send was inline the caller paid for it and throttled themselves, and
  moving the cost off the request thread is what made that brake load-bearing. (Raised in review of #5237,
  measured and closed in #5249.)
- **What the code step renders is the number of the send's own cookie, never the address (#11917).** The send stores the parsed
  number — for every number, registered or not, so the page cannot tell the two apart — in a sealed HttpOnly cookie
  (`CodeStepPhoneCookie`); the address carries no phone number, because an address is written to browser history, server and proxy
  logs and the Referer of every link followed from the page. A `?phone=` in an incoming link is never read, and with no cookie the
  step is not rendered — the visitor lands back on the phone step. This is
  the same rule `ErrorMessage` already follows (#5201): only strings the product itself authored reach
  the page. Without it a crafted link puts arbitrary prose on an auth surface, in the product's own
  styling, over the real domain — which is worth more to a phisher than a lookalike domain is. Blazor
  escapes the value, so this was never XSS; the harm is authorship, not injection. The hidden
  `PhoneNumber` posts the parsed key for the same reason, so the page can no longer name a number the
  server is about to reject.
- **The cost, stated rather than hidden:** a person whose code genuinely expired is told "the code is
  wrong or expired — request a new one" instead of precisely which. The copy names both possibilities and
  the remedy is the same either way, so the vaguer message costs the honest user a re-request and costs
  the prober the signal entirely.
- No client-side validation beyond native `required`/`type=email`/`type=tel`.

### After a successful code

The person is signed in to the account that number keys and lands on `ReturnUrl` (sanitized) or the
default post-sign-in destination. Nothing about the account's phone number changes — see *Purpose*.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | None — static page, no async fetch. |
| validation failure | Native HTML5 email validation only; no inline per-field error copy from the server is rendered (see Discrepancies). |
| mutation pending | Not implemented — no disabled/spinner state on the Send key during the POST. |
| mutation success | The `Sent` state itself *is* the success state. |
| mutation failure | Not distinguished from success — a failed send (e.g. mail provider error, or an SMS the provider refused) is invisible to the user; the page always reaches the generic "check your email" / code-step framing server-side. See *Anti-enumeration*: this is the ratified behaviour of this door, now applied to both paths. |
| **code rejected (phone path)** | `?error=recovery_code_invalid` → the same inline `role="alert"` banner the rest of the funnel uses, rendered on the code step with the field preserved. One code for every verify failure, deliberately — see *Anti-enumeration*. |

## Discrepancies / backlog

- ~~Uses a plain `<input class="flow-field">` rather than the canon `FlowLineField` component used on the sign-in page — inconsistent field implementation across the same auth funnel.~~ **RESOLVED** — the email field is a `FlowLineField` and the page sits on `AuthDock`, verified `src/Web/FlowOS.Web/Components/Pages/Account/ForgotPasswordPage.razor:28-32` and `:38` (canon-rot sweep #2449).
- ~~No visible handling for a send failure distinct from success (mutation failure row above) — confirm this is deliberate reset-flow privacy rather than an oversight.~~ **ANSWERED — deliberate, anti-enumeration.** The endpoint always redirects into the same "sent" state regardless of whether the address exists: `src/Web/FlowOS.Web/Account/AccountEndpoints.cs:300-316`, with the intent stated in code at `:315` ("Always redirect to the same 'sent' state to avoid user enumeration"). Not a gap — closed (canon-rot sweep #2449).
