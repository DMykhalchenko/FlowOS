# Sign-in / Register (`/account/sign-in`) — page spec

| field | value |
|---|---|
| **Route** | `/account/sign-in` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/SignInPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — no dedicated auth archetype exists yet, see Discrepancies |
| **Mockup** | `./mockup.html` — flat form + responsive dock (ready / register / validation-failure states, light + dark, mobile + desktop) |
| **Эталон** | TRC-UI-AUTH-001 · [`./mockup.html`](./mockup.html) |
| **Status** | washi-done — flat-form + dock redesign (Smith 2026-07-06/07) |

## Layout (responsive) — flat form, dock like the nav-dock

No panel: the form sits on the page tone (§0 lines-not-boxes). The `AuthDock` **is** the nav-dock — same `--dock` pill, min-width-80px keys that grow sideways for a long label rather than ellipsising it (#4815), hover/active/press-sink, lit-confirm glow (only the content differs).

- **Language + theme** are one unit — [`AuthLangTheme`](../../../components/AuthLangTheme/spec.md): the `FlowLanguageSwitcher` in its **`Separated`** variant (`EN | UA`, active emphasized), with the theme toggle **directly under** it, ~6px gap, centred on the switcher's own middle (#2734). Not beside it, not top-right of the card.
- **This is no longer a sign-in-only treatment (#3850).** The stack was ratified here first (#2656) while every other auth page kept a top-right toggle owned by `AccountLayout`, which `AccountLayout` then had to suppress for this one route. Navigating sign-in → forgot-password made the toggle jump corner-to-corner; owner ruling #3850 made the stack the norm for the whole funnel, `AccountLayout` renders no toggle at all, and the suppress-list is gone. See the component spec for what replaced it.
- **Mobile (<768px):** dock floats **fixed at the screen bottom**; the **Forgot** link sits at the **password level** — directly under the password field, right-aligned (same as desktop) — *not* bundled into the util row. The language+theme stack is its own **centered** block placed **lower** (below the fields), and its height must **not** feed back into the card's vertical placement — the card stays vertically **centered** so the wordmark is not lifted to the top of the screen. Privacy caption sits just above the dock. (Owner ruling 2026-07-15, #2816, reversing #2691's "Forgot pinned into the util row" and the #2734 mobile full-height *stretch* treatment — the 1:2 gap distribution is dropped on mobile; the card centers as every other account page does.)
- **Desktop (≥768px, page-canon "dock below the floating window"):** the window floats full-height — form at top, the dock drops to the **lower part of the screen** (in-flow, `margin-top:auto`), the language+theme stack **centered** in the gap (~the distance the title sits from the top), Forgot moves up to the **password level**, privacy under the dock.

## Purpose

**ONE door, ONE field: the phone number** (DEC-121, owner ruling 2026-09-06, implemented in #5236). The number is known → this is a sign-in; the number is new → this is a registration. A person does not have to know which they are doing before they type, so there is no `Вхід / Реєстрація` switch any more — there is nothing left for it to switch between.

That is DEC-116 applied to the surface rather than a new idea: phone is the account **identifier**, and email+password, Google and Meta are **reserve authenticators** — ways into an account that already exists, never ways to mint the key. They live behind the dock's «інші способи» sheet. `/account/register` still 302-redirects here (see [`../register/spec.md`](../register/spec.md)); it no longer has a mode of its own to arrive in.

Everything a phone-registered account still lacks — its **name** (required; otherwise a person is named after their phone number, the defect #5205 fixed for the email address) and an **email for recovery** (optional) — is collected by a settings gate AFTER the code, then the disciplines gate. The door asks for one thing because identity is one thing.

## Component inventory

### The phone field IS the door now (#4788 → DEC-121/#5236)

**Everything in this section below the next paragraph is the door as it was until 2026-09-06.** It is kept because it records how the invariant came to be broken and by which decisions it was corrected, not because it describes the current form. What the form does today is in *Purpose* and *Behaviour* above: one field, a code, and an account that cannot exist without a verified number.

The historical account:

Register mode asks for a phone number and **will not create the account through this form without a usable one** — parsed
server-side by the same `BuildingBlocks.Domain.Contact.PhoneNumber` value object the settings editor uses,
so the two doors cannot store one number in two shapes. `type="tel"` and `autocomplete="tel"`, so a phone
keypad opens rather than a full keyboard. A rejected submit comes back with the typed number preserved
(`?phone=`), like `?email=`/`?fullname=` already are.

**The social doors used to be a hole in that, closed by #4821:** «Continue with Google»/«Continue with
Facebook» used to provision a full Student account with no phone, because an OAuth callback has no form
to ask on. Both now route a genuinely new account through
[`../complete-phone-signup-form/spec.md`](../complete-phone-signup-form/spec.md) — the same
post-OAuth-interstitial shape the Facebook flow already used for a missing email — before the account is
created, mirroring `HandleCompleteFacebookSignup`'s own missing-email step.

> **DEC-122 (2026-09-07) reorders the channels below.** The passage that follows was written when SMS was
> the door's only channel; it remains correct about what makes a number the key (some channel must prove
> ownership) and is now out of date about which channel the door reaches for first. Read it with the
> step-one bullets under *Behaviour* as the current word.

**The account is created with the number UNVERIFIED, and nothing on this screen can change that — and
since DEC-117 that is a DEFECT, not the design.** This passage read "only a number Telegram itself
vouches for does (DEC-116)" until 2026-09-06, and DEC-117 (2026-09-05, the same day, later than DEC-116)
had already replaced that invariant: **a number becomes the key only after SOME channel has proved
ownership of it** — Telegram proves it by push (it hands back a number it already vouches for), an SMS
one-time code proves it by pull (it confirms receipt at a number the person supplied). Both are proof.
The defect DEC-117 names is neither typing nor Telegram's absence: it is a typed number **stored as if it
were proof with no channel behind it at all**, which is exactly what this door still does
(`HandleRegister` → `AccountPhoneKey` → `UserName`, `PhoneNumberConfirmed = false`).

The channel exists and is wired elsewhere: `TurboSmsSender`/`SendPhoneVerificationCodeCommand` (#5147)
feed the two-phase form at [`../complete-phone-signup-form/spec.md`](../complete-phone-signup-form/spec.md),
which creates its account with the number ALREADY verified. This door was never connected to it —
`PhoneOtpEndpoints`' own comment says so out loud ("a future `HandleRegister` task's job"), and that task
was never filed until **#5236**. **DEC-120 (2026-09-06) makes it heavier:** an SMS code to the account's
number is now the *recovery* path, so a number that became a key without proof hands over both the key
and its recovery — and, measured, it also blocks the real owner of that number from registering through
the Telegram door at all (`TelegramSignInRegistration.cs:73` refuses when the key already resolves).
Fixing it is #5236's scope, not this spec's; what changes here is that the behaviour is recorded as a
defect against a live invariant rather than as this page's settled design.

**A platform-scoped Telegram bot exists and predates this page's next revision.** DEC-101 (2026-08-31)
ratified `PlatformTelegramBinding` as `IPlatformOwned` — carrying a `PlatformActorId`, not a `TenantId` —
precisely because a person registering here belongs to no studio yet, and every *tenant* bot
(`TelegramBotConfig : ITenantOwned`) is scoped to a studio that doesn't exist for them. The platform bot,
`PlatformTelegramWebhookEndpoints`, and `PlatformTelegramBotSender` are already in code. An earlier
revision of this section claimed no platform bot exists and that verification could only ever happen
inside a studio — that claim was already false the moment DEC-101 shipped, and stayed uncorrected here
past it (the exact drift class DEC-102 names): a spec that denies a decision that overturned it, read by
the next author as still current.


Canon vocabulary used: **`FlowLineField`** (email/password/full-name/confirm-password) · **[`AuthLangTheme`](../../../components/AuthLangTheme/spec.md)** (`.auth-util`, locale + theme as one stacked unit) · **`AuthDock`** — a 2-key contextual dock since DEC-121 (other-ways-sheet-toggle · confirm; the mode toggle is gone, and the code step drops the sheet key too, leaving one), same shape as the editing-surface contextual dock (component-canon §4a) but purpose-built for auth. **`.auth-alt`** — the SMS alternative under the phone field (DEC-122): a quiet text link, deliberately NOT a second dock key, because two lit keys make neither one primary and the Telegram branch is the primary. Social sign-in is a bottom-sheet (`auth-sheet`) listing only configured providers (`IAuthenticationSchemeProvider` — Google / Facebook conditionally rendered), never a placeholder for an unconfigured provider.

## Behaviour

- **Field:** phone number, and nothing else. Autofocused on load. `type="tel"` / `autocomplete="tel"` so a phone keypad opens rather than a full keyboard, parsed server-side by `AccountPhoneKey` — the same value object every other door uses, so two doors cannot store one number in two shapes.
- **Theme toggle** (#2234, repositioned #2656, generalized #3850): rendered by [`AuthLangTheme`](../../../components/AuthLangTheme/spec.md) under the language switcher, the same way on every auth page. Wired via the delegated `app.js` listener (`data-theme-toggle`, static-SSR — no Blazor circuit), which is why the funnel does not reuse the circuit-backed `FlowThemeSwitch`. The theme itself is carried by `<html data-theme>` alone — an explicit stored choice (`flowos-theme`) wins, otherwise `prefers-color-scheme` (#4129). The button carries the label (`aria-label="Toggle theme"`); its two `FlowIcon`s are `Decorative="true"` so they do not double-announce over it (#2790).
- **«Інші способи»** (`AuthDock` left key): opens the reserve-authenticator sheet — Google and Facebook where the scheme is configured, plus **email+password**, which moved here from the main form (DEC-121 ruling 3). The sheet is a master-detail: picking email swaps its rows for the email+password fields, and its confirm posts `/account/login`. Content stays conditional on `IAuthenticationSchemeProvider`, so an unconfigured provider is not offered.
- **A hidden provider button is not a closed door (#3842).** The sheet has asked `IAuthenticationSchemeProvider` which schemes exist since #988, and that alone never fixed anything: `/account/google-challenge` and `/account/facebook-challenge` are **anonymous, mapped, and live** whatever this page renders, so a bookmark, a stale tab or a crawler reached `Results.Challenge` for an unregistered scheme — which throws, producing a 500 with an empty body the browser shows as a blank page. `AccountEndpoints` therefore repeats the check at the challenge itself and redirects back here with `?error=google_unavailable` / `facebook_unavailable`. Two codes that read alike but are not: **`*_disabled`** is a *tenant's* policy switch (`Tenant.IsGoogleSignInEnabled`) for a provider that works; **`*_unavailable`** is the provider absent from the deployment. Same for the account-linking twin of this surface — see [`SecuritySettingsBody`](../../../components/SecuritySettingsBody/spec.md#provider-rows--three-honest-states-3842).
- **Confirm** (`AuthDock` right key, lit): posts the underlying HTML form — `/account/sign-in/phone` on the number step, `/account/sign-in/phone/confirm` on the code step, `/account/login` from the sheet's email detail. A server-posted form, not a Blazor-intercepted submit.
  - **While the sheet is open the dock IS the sheet's action bar, and must stay reachable over it (#5267).** This line exists because the sentence above prescribes the mechanism and said nothing about the layout that permits it, and the implementation duly shipped without one: the scrim (z-index 40) covered `.auth-dock` (30), so the email detail's only submit could not be pressed — and neither could its fields, which were rendered at page level under the same scrim instead of inside the sheet. Email sign-in was unreachable from this door, not merely awkward. So: the sheet state lifts the dock above the scrim and pins it to the viewport bottom at **both** widths (≥768px the dock is otherwise `position: static` inside the card, where raising only its z-index punches it through the sheet), and the sheet reserves the dock's strip in its own bottom padding. The sheet's contents are capped at the card's own 400px so its fields sit in the column of the field they replace rather than spanning the viewport.
- **Two steps, and the second one decides everything** (`?phase=code&phone=…`, a query-driven phase on this same route — the shape [`../complete-phone-signup-form/spec.md`](../complete-phone-signup-form/spec.md) established):
  - **Step one confirms the number, and TELEGRAM is the branch it leads with (DEC-122, owner ruling 2026-09-07).** The confirm key takes the person into the Telegram deep-link flow `TelegramSignInEndpoints` already implements; **«надіслати SMS» sits beside it from the first paint** as an alternative the PERSON picks, never a fallback the server picks for them. The reason that choice is visible rather than automatic is that the commonest reason Telegram «does not work» — the person simply does not have it — is invisible to the server, so a silent server-side fallback would leave exactly those people stuck while looking healthy from the inside. Both channels confirm the number equally (DEC-117): neither is a lesser proof.
  - **Pressing it leaves this page for [`../telegram-signin-waiting/spec.md`](../telegram-signin-waiting/spec.md), NEVER for `t.me` (#5304).** The door mints a code against a cookie in *this* browser, and the completion endpoint refuses any browser that does not hold it — so navigating the tab to Telegram throws away the only thing that could finish the sign-in. That is what the door did from #5136 until #5304, while nothing anywhere produced a link back to `/account/telegram-signin/complete`: the bot answered «Готово», the code resolved, and the cookie was never written. The waiting page is where the browser stays; the deep link opens from there in a new tab.
  - **This inverts what shipped under DEC-121 ruling 2**, which built step one on SMS alone. Nothing ever decided that Telegram should stop being first — DEC-116 ruling 2 made it the confirming channel, DEC-117 added SMS as a second proof channel the next day, and the door was then built on the second one. It surfaced when no stand had a TurboSMS credential and the single channel refused, taking the only door with it (#5284, and see #5278 for why the failure read as a blip).
  - **The SMS alternative spends an SMS only when there is nothing free to spend instead (#5292, DEC-122 ruling 5).** When the typed number already keys an account holding an active `PlatformTelegramBinding`, the code goes into that existing chat through the platform bot; otherwise it goes by SMS. This is not the server picking a channel over the person's head in the sense ruling 3 forbids — ruling 3 is about reacting to a FAILURE, and this reacts to nothing: Telegram cannot message a person by number at all, so the branch is reachable exactly when a chat already exists and never otherwise. **Nothing on the surface says which channel was used, and nothing may:** naming it would answer both "is this number registered" and "does that person use Telegram". That is why the code step's hint stays channel-neutral («Ми надіслали код на {0}») rather than naming SMS — a copy change here is a data leak, not a wording preference.
  - **Whichever branch is taken, step one says nothing about whether the number is known.** Deliberately: an answer here would make the door an oracle for "does this person have an account", which is the enumeration class #5249 is already open about. So the response is identical either way.
  - **Step two verifies the code.** The number resolves to an account → sign in. It does not → create the account, keyed on that number, **`PhoneNumberConfirmed = true`**, no password and no email. That is #5236's invariant — *a number becomes the key only after some channel proved ownership of it* (DEC-117) — satisfied by construction rather than by a check, because there is no path here that creates an account without a verified code.
  - **The code step drops the sheet key too.** A code is in flight; opening the reserve list from here abandons it silently. The way back is the link under the hint (`/account/sign-in/phone/restart`), which cancels the attempt and returns the number still filled.
  - Each OTP failure keeps **its own** error code (`otp_expired`, `otp_attempts_exceeded`, …), unlike [`../forgot-password/spec.md`](../forgot-password/spec.md), which collapses them all. This door names the reason because it reveals nothing it has not already conceded — it sent a code to that number — and it saves a person retyping a code that had expired.
- **Query-driven state:** `?phase=code`, `?phone=<E.164>` (rendered only after it PARSES — the raw value is never echoed), `?error=<code>` (mapped to a localized message per code — invalid/locked/missing/google_*/facebook_*/telegram_*/phone_*/invite_*; `phone_session_expired`/`phone_no_email` land here from `HandleCompletePhoneSignup`/`HandleCompletePhoneSignupConfirm`, #4821; `phone_already_registered` joins them from both handlers, #5143/DEC-117 — the typed number is already a DIFFERENT account's key, so retyping a number here is not the fix and the person is pointed at signing in with that account instead), `?ReturnUrl=`, prefill `?email=`/`?fullname=` (used when redirected back from a failed register attempt to preserve entered values).
- **Invited registration (#2168):** `/invite/{token}` redirects an anonymous visitor here with `?mode=register&invite=<token>&invited=<FirstName>&studio=<StudioName>`. The page then shows one line above the form — *«{studio} запрошує вас приєднатися як {invited}»* — and carries the token in a hidden `Invite` field, which `/account/register` spends the moment the account exists. A person arriving from an invite is not registering into nothing: they are joining a studio that already knows their name, and saying so is what makes the next field feel like an answer.
- **The Telegram door's own two refusals land here and are named (#5286).** `TelegramSignInEndpoints` redirects back with **`telegram_unavailable`** (the platform bot is not configured on this deployment — the exact twin of `google_unavailable`/`facebook_unavailable`, and worded the same way) and **`telegram_session_lost`** (the `flowos-tg-signin` browser cookie is gone by the time Telegram hands the person back, so this browser can no longer prove it is the one that started the attempt — it expired, or the return landed in a different browser). Both had no copy until #5286, which under the unrecognised-code rule below meant **no banner at all**: a person who pressed a Telegram sign-in and came back to an ordinary-looking door, with the product silent about why. The two are kept apart rather than collapsed for the reason this door already applies to OTP failures — `unavailable` is nobody's doing and nothing retries it, `session_lost` is recoverable by starting again in this browser, and one message cannot say both.

- **A refused invitation says WHICH way it failed**, never a blank register form: `invite_unknown`, `crm.invitation_expired`, `crm.invitation_already_accepted`, `crm.invitation_revoked`, `crm.client_already_linked_to_different_actor` each map to their own message. "This link doesn't work" sends the person to ask the practitioner a question the practitioner also cannot answer.
- **Success:** redirects to `ReturnUrl` or `/dashboard` (server-side; not visible in this component).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | None needed — page is static markup + a fast `OnInitializedAsync` scheme lookup; no data fetch to gate render. |
| validation failure | Native HTML5 `required`/`type=email` field validation; server-side failures come back as `?error=<code>` → inline `role="alert"` banner above the form. |
| unauthorized (401) | N/A — this *is* the sign-in surface. |
| mutation pending | Not implemented client-side — the confirm key has no disabled/spinner state while the POST is in flight (see Discrepancies). |
| mutation failure | `?error=<code>` round-trip after redirect; prefilled email/full name preserved so the user doesn't retype. |
| **external login refused — address not proven (#5191)** | `?error=email_not_confirmed`, rendered through the same inline `role="alert"` banner. Reached when an external login (Google/Facebook, and both phases of the phone-signup completion) matches an existing account **by an address that account never confirmed**. The door refuses instead of signing in, sends a confirmation letter to the address, and attaches **no** provider identity — owner ruling 2026-09-06, option 2 on #5191. The copy says "confirm the address and sign in again" and deliberately **does not say which account or provider matched**: this door is reachable by anyone holding any Google account, so naming what was found would turn it into an oracle for which addresses are registered. That reticence is the same rule the password-reset form already follows (`HandleForgotPassword` answers identically whether or not the address exists). |
| **unrecognised `?error=` code (#5201)** | Renders **nothing** — no banner at all. The banner shows only strings the product itself authored, resolved from the known-code list through `IStringLocalizer`; a value that matches no code falls to the `_ => null` arm. Until #5201 an arm above it echoed the raw query value, so any text chosen by whoever composed the link appeared as the product’s own message, in the product’s own error styling, on the authentication surface — measured live on staging and on production 2026-09-06. Not XSS (Blazor escapes interpolated content); the exposure was attacker-chosen **prose**. `/account/register?error=<value>` forwards its query here, so this page is the single sink for both doors. Whether an unrecognised code is worth logging server-side is deliberately left open — owner ruling 2026-09-06 — because a log line is another place arbitrary text could be written. |

Other required-states rows (background refresh, empty data, partial failure, forbidden, tenant missing, mutation success) do not apply — this is a stateless credential form, not a data surface.

## Discrepancies / backlog

- ~~`mockup.html` exists but is **0 bytes** — either restore the intended mockup or remove the dangling reference from the field table.~~ **RESOLVED** — the mockup was restored 2026-07-07; `docs/ui/pages/account/sign-in/mockup.html` is 12461 bytes (canon-rot sweep #2449).
- ~~The phone-verification note above asserted no platform-scoped Telegram bot exists and that verification could only ever happen inside a studio.~~ **RESOLVED** — DEC-101 (2026-08-31) ratified `PlatformTelegramBinding` as `IPlatformOwned`, and the bot is in code; the note survived that decision uncorrected until DEC-116/#5133 (2026-09-05).
- The confirm key has no in-flight/disabled state during the POST round-trip (page-canon §8 "mutation pending") — a slow auth request currently gives no feedback beyond the browser's own navigation spinner.
- **The mockup depicts the sheet's LIST state only.** `mockup.html`'s `data-state="sheet"` panel shows the three provider rows and no email detail, so the master-detail this page's prose prescribes has never had a picture. That gap is part of how #5267 survived: there was nothing to compare the built detail against, and the prose's "swaps its rows" was the only statement of it. A detail state belongs in the mockup; not added here because the mockup is a flat harness with no overlay, and giving it one is its own piece of work.
- ~~No password show/hide toggle here, unlike `/account/reset-password` (`FlowIcon` visibility toggle) — minor inconsistency across the auth funnel.~~ **RESOLVED** — sign-in's password fields are `FlowLineField` (`SignInPage.razor:44-48`, `:58-62`) and `FlowLineField` renders the `.lf-eye` toggle for any `Type == "password"` (`src/Web/FlowOS.Web/Components/Shared/FlowLineField.razor:33-48`), so both pages behave identically (canon-rot sweep #2449).
- Archetype field has no true "Auth" archetype to point to (`archetypes.md` only defines Tenant-Mobile/Tenant-Desktop/Admin/Public-Marketing) — flagged for the whole Public/Auth facet, not just this page.
- ~~`mockup.html`'s `.theme-toggle` is a simplified standalone demo (fixed top-right, its own inline JS) predating #2656's language+theme stack — it doesn't reflect the live `.auth-lang-theme` positioning.~~ **RESOLVED (#3850)** — the mockup now depicts the stack inside `.auth-util`. The fixed top-right two-button control that remains is the mockup **harness's** own light/dark preview switch (every `docs/ui/pages/account/*` mockup carries the same one); it is not, and never was, a depiction of the product's toggle.
- **The consent caption is now interactive (#3540).** `.auth-foot` used to render `Auth.Footer` as flat text asserting *"you accept the Terms and Privacy Policy"* — while **neither document existed anywhere in the product**, and the sentence did not even link to them. It is now a composite format string whose two placeholders are real links to `/privacy` and `/terms` (see [`../../privacy/spec.md`](../../privacy/spec.md)), rendered through `MarkupString`, so the anchors need `::deep` to style and take `--take-ink` for AA contrast. The link labels are their own resource keys (`Auth.Footer.TermsLink` / `Auth.Footer.PrivacyLink`) and **not** the document titles, because Ukrainian needs the accusative inside this sentence («Політику приватності») where the page title is nominative («Політика приватності»).
  - *Open observation, not changed here:* the caption is `font-size: 10px`, which is the ratified size for a caption but is now the type size of the only route to a legally operative document. Raising it is a canon decision, so it is flagged rather than taken.
- **WCAG AA contrast fix (#3393)** — `FlowLineField`'s `.lf-label`, the auth dock (`.adk`/`.adk-confirm`), `.flow-lang-opt`, and `.auth-foot` were all under 4.5:1 (some as low as 1.78:1), reading as `--sumi-4`/plain `--take` where the surface actually needed `--sumi-2`/`--take-ink`. No layout or token-family change — same washi palette, darker tier of the same scale. See `docs/ui/design-tokens.md` → `--take-ink`.
