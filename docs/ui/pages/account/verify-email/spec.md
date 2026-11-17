# Verify email (`/account/verify-email`) — page spec

> **#7530 (board `LinkExpired`, DEC-292 item 6):** a e-mail confirmation link that no longer works is the shared screen `ExpiredLink` — «Посилання застаріло», what it was, why («строк або вже використано» — an Identity token cannot tell expired from used, until #7531), ONE action. The same screen serves the Telegram sign-in link on `/account/sign-in?error=telegram_link_expired` (reason «строк дії минув») and mirrors the invitation's gone state on `/invite/{token}`.

> **D33 (DEC-294, owner 2026-10-13):** «Перевірте пошту» is one screen with the password reset; an expired or used link goes to «Посилання застаріло» (DEC-292).

| field | value |
|---|---|
| **Route** | `/account/verify-email` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/VerifyEmailPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Board** | `canvas/VerifyEmail.html` (phone) / `canvas/DeskVerifyEmail.html` (1440) for the confirmed state; `VerifyEmailSent`, `LinkExpired` for the other two — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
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
| `?Success=true` | **Boards VerifyEmail / DeskVerifyEmail (owner 2026-10-24, #8450):** title «Пошту підтверджено», the sentence «`<address>` тепер привʼязана до вашого акаунта.» (16/1.45 on the phone, 14/1.45 from 768px) and the primary key «Продовжити» — to `/` when signed in, to `/account/sign-in` otherwise. |
| `?Failed=true` | Failure message + a recovery action that **depends on whether the visitor is signed in** (FlowOS#5015, see below) + a "back to sign-in" footer link. |
| *(neither)* | **The one «Перевірте пошту» screen (DEC-294 item 2, #7537; board `VerifyEmailSent`; the same `CheckMail` component as the password reset):** where the letter went (the signed-in account's own address, else the sealed `flowos_mail_check` cookie's, else the sentence has none), the term of the link (from the Identity token options), two hints (spam · wrong address → Security settings), the outline key «Надіслати ще раз · через 0:42» and no other key. The resend posts `/account/resend-confirmation` with `back=check-mail`, which answers with this screen again; the 60 s are the server's (it refuses an earlier post like a send). An anonymous visitor's resend leads to sign-in, as below. |

## The address in the confirmed sentence (#8450)

The page is anonymous and the sentence says «this is now bound to your account», so the address is never a
query value the visitor could have typed. `/account/confirm-email` (`HandleVerifyEmail`) has just proven which
account the link belongs to; on success it seals that account's address with `VerifiedEmailAddress.Seal`
(data protection, time-limited to 15 minutes) and redirects with `&address=<sealed>`. The page opens it with
`VerifiedEmailAddress.Open`; an absent, edited or expired value renders the same claim without the address
(`VerifyEmail.SuccessBoundNoAddress`) — never the raw string.

## The Failed state's recovery action (FlowOS#5015)

The page stays **anon** and stays free of a form — but the recovery action is no longer one link for
everybody, because the two visitors who land here in the Failed state need different things and only one
of them can be served safely:

| Visitor | Action | Why |
|---|---|---|
| **signed in** (the ordinary case) | a native POST to `/account/resend-confirmation` — no payload, the address is the signed-in account's own | `HandleRegister` signs the person in the moment the account exists, so someone who registered, waited, and clicked an expired link is still authenticated in that browser |
| **anonymous** | a link to `/account/sign-in`, with the copy saying that a new link is sent from the account | the address is unknown here, and asking for it is what makes the endpoint unsafe |

**Why the resend endpoint is authenticated rather than taking an email.** An anonymous resend necessarily
accepts an address as input, and that makes it two things at once: an account-enumeration oracle (a
differently-worded answer for a registered and an unregistered address, and a *timing* difference even
when the wording is identical) and a way to make FlowOS send mail to a stranger from its own domain,
which is paid for in deliverability rather than in errors. Neither is worth the anonymous case, which is
rare and already has a working path — sign in, then resend from Security settings.

`/account/forgot-password` is **retired** as this page's recovery action. Reusing password reset to
re-trigger email verification was a mismatch of intent — the person's password is fine; it is the address
that is unproven — and it also happened to work only because the reset letter goes to the same address
that is failing to be verified.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | N/A — no fetch. |
| mutation success | `Success` flag state. |
| mutation failure | `Failed` flag state, with a recovery link. |

All other required-states rows do not apply — this is a static, stateless landing page for a link that already did its work server-side.

## Discrepancies / backlog

- ~~The "Failed" state's recovery link points at `/account/forgot-password` (password reset), not a dedicated "resend verification email" action.~~ **Resolved by FlowOS#5015** — it was a placeholder, not intentional reuse; the dedicated `/account/resend-confirmation` action above replaces it. Kept struck through rather than deleted because the entry is what the fix was filed against.
