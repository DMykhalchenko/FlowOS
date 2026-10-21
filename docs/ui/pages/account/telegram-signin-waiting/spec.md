# Telegram sign-in, waiting (`/account/telegram-signin/waiting`) — page spec

> **D33 (DEC-294, owner 2026-10-13):** a timer «Чекаємо підтвердження»; if Telegram does not open on this device — confirm on the phone.

> **D32 (DEC-290, owner 2026-10-13):** «Підтвердіть вхід у Telegram», «Відкрити Telegram», «Інший спосіб» on the pattern of the code screen.

| field | value |
|---|---|
| **Route** | `/account/telegram-signin/waiting` — always with `?code=<si_…>`, minted by the door |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/TelegramSignInWaitingPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Board** | `canvas/TgWait.html`, `canvas/DeskSignIn.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | shipped — FlowOS#5304, code step added #5322, confirmation number added #5326 |

## Purpose

Step two of the Telegram door (DEC-122 (channel order reversed by DEC-152) ruling 1). The person has pressed «Підтвердити в Telegram» on
[`/account/sign-in`](../sign-in/spec.md); this is where their browser waits, and it is what finishes the
sign-in.

**There are two ways to finish here, and which one a person uses is decided by something the screen
never asks and never shows (#5322).** If the number they typed already keys an account holding an
active `PlatformTelegramBinding`, the door has already sent a code into that existing chat — so they
type six digits here and never leave the browser. If it does not, no code was sent, and «Відкрити
Telegram» is their path exactly as before. **The screen is identical for both**, because a screen that
differed would answer «is this number registered, and does that person use Telegram» to anyone who
typed a number (#5249, DEC-122 ruling 3) — the same reason the door's own step one says nothing.

That is what #5322 was filed about, in the owner's words: «при входе каждый раз нужно добавлять бота»,
«добавление бота открывает всегда плюс одну вкладку», «для возвращения нужно открыть обратно браузер и
найти вкладку». All three are one cause — the trip to Telegram was unconditional, for people whose
chat with the bot already existed and whom the bot could simply message. Nothing about the trip was
broken; it was **required when it did not need to be**, at the one door DEC-121 leaves every user of
the product.

**Why a code and not a tap.** The obvious cheaper design — push the deep link into the existing chat,
one tap, no typing — is the one thing this must never do. The link finishes the sign-in *in the browser
that minted it*, so a link the SERVER sends on a typed number would let anyone type a stranger's number
and have one tap sign **the typist's** browser in as them. A code carries the opposite property: it is
useless to whoever did not also have the browser. The extra six digits are what buys that, and they are
still fewer actions than the trip they replace.

**It exists because the browser cannot be sent away.** `TelegramSignInEndpoints.StartAsync` mints a code
and writes a session-secret cookie into *this* browser, and `…/complete` — the only request that can
issue an auth cookie — refuses any browser that does not hold it. So a door that navigates the tab to
`t.me` has thrown away the only thing in the world that could finish it.

That is exactly what shipped between #5136 and #5304: the door redirected the tab to
`https://t.me/<bot>?start=<code>`, and no page, message or template anywhere in the repository ever
produced a link to `/account/telegram-signin/complete`. The bot said «Готово», the code resolved, and
the cookie was never written. **A surface can be missing without anything looking broken** — every
endpoint involved worked, and the endpoint tests passed by calling the completion directly, which is a
path no person can take.

## Component inventory

Copy → **code field** → `.auth-util` → `AuthDock`, the canon order this funnel already uses.
Vocabulary: **`FlowLineField`** (the code, `autocomplete="one-time-code"`, `inputmode="numeric"`,
`MaxLength=6` — the same field the door's own code step renders, not a second one) ·
**[`AuthLangTheme`](../../../components/AuthLangTheme/spec.md)** · **`AuthDock`** — two keys, «Назад»
(`.adk`, back to the door) and «Підтвердити» (`.adk .adk-confirm`, the primary) · **`.auth-alt`** — the
same quiet text link the door uses for its SMS alternative, here carrying «Відкрити Telegram» and the
manual completion.

**The dock's primary changed hands in #5322, and the dock stayed at two keys.** «Відкрити Telegram» was
the lit key while it was the only way to finish; it is now the path for the smaller half of the people
on this screen, and it moved to `.auth-alt` for the reason the door states about its own SMS
alternative — two lit keys make neither one primary. A third key was not considered: `AuthDock` is a
two-key dock (DEC-121), and «minimise the actions» (owner ruling 2026-09-07) is not served by a screen
that offers three.

The Telegram link keeps a **44px hit area** as `.auth-alt` (the class already sets one) — demoting a
control in the visual hierarchy must never demote it in the ergonomic one, since for a person with no
chat yet it remains the only way through.

`.auth-alt` follows the dock in DOM order, which reads two ways by width and both are right: the dock
is `position: fixed` on mobile, so the quiet link floats above it; at ≥768px the dock is static inside
the card and the link sits below it, exactly where the door puts its own `.auth-foot`.

## The confirmation number (#5326)

**The screen now carries two digits, and they are the reason a link may be followed at all.** Until
#5326 the deep link was the whole claim on the Telegram side: whoever tapped it resolved the code, and
the browser that *minted* it got the session. That is the right shape for the person who just pressed
the key on the door — and the wrong shape for anyone else, because the tapper was never asked whose
screen they were authorising. A link forwarded to a stranger was one tap from handing their account to
whoever sent it.

So the bot now asks. `/start si_…` only **claims** the code; the bot replies «надішліть дві цифри з
екрана входу», and only a matching number makes the code spendable. Both branches of the door pass
through it — registration is not the safer one, since a stranger who confirms there creates an account
keyed to **their** number and hands it to the browser that asked.

**It reduces the attack; it does not make it impossible, and the difference is the copy's job.** The
number sits on the *requester's* screen, so an attacker holds it too and can dictate it along with the
link («відкрий і надішли 47»). What changed is that a victim must now be talked through two steps
against an explicit warning instead of tapping once — the RFC 8628 device-flow posture, where the
strength lives in the sentence beside the digits rather than in the digits themselves.
`PlatformTelegramReplies.AskForConfirmationNumber` is therefore load-bearing text: trimmed as verbose,
it takes the mechanism with it.

The shape that WOULD close the class outright — a code delivered to the chat and typed into the
**browser**, worthless to whoever lacks the screen — is the one #5322 had just removed from this path,
and re-imposing it here would restore the extra tab and the manual finish #5322 was filed about. Owner
ruling, 2026-09-07: «Давай 1».

**Two digits, not six.** Nothing here is a secret to be guessed at: `Confirm` refuses anyone who has
not already **claimed** the row, which needs the code out of the deep link — so a guesser is by
construction someone already holding the link, who could simply ask its owner for the number.
`MaxConfirmationAttempts` (5) bounds a typo, not a search.

**Shown to the minting browser only.** The page resolves the number from the row and renders it only
when the request carries the `flowos-tg-signin` cookie whose hash that row stores — the same half-claim
`…/status` and `…/complete` check. Rendering it off the `?code=` alone would publish it to exactly the
person the mechanism exists to stop, since the code travels through Telegram in plain sight. A request
without the cookie is not given a smaller page: it goes back to the door with
`telegram_session_lost`, the answer that browser already gets from `…/complete`.

## Behaviour

| Element | Behaviour |
|---|---|
| code field | Posts to **`/account/sign-in/phone/confirm`** — the door's own step two, unchanged and unaware of which screen submitted it. The number is read from the sealed `HttpOnly` pending-registration cookie the door wrote, never from this page, so nothing here has to carry it and nothing here can be made to lie about it. |
| «Підтвердити» | Submits that form. Its outcomes are step two's outcomes: the number resolves to an account → signed in; it does not → the account is created with `PhoneNumberConfirmed = true`. |
| a code that never arrives | The honest state for a person with no chat yet, and it is why the field is not `required` in the sense of being the only way out: they use «Відкрити Telegram» below it and the poll finishes for them. The hint says which case is which **as a rule**, never about this number. |
| confirmation number (`.tg-confirm`) | Two digits the person sends TO the bot, sitting WITH the Telegram link rather than above the field. This screen carries two numbers travelling in opposite directions — a six-digit code that arrives in the chat and is typed into this page, and these two, read here and typed into the chat — and equal weight would make them a puzzle, so each lives with the path that uses it. Rendered for every visitor, not only the half that needs it: usefulness depends on whether a chat already exists, which is the fact this door refuses to disclose (#5249). See [The confirmation number](#the-confirmation-number-5326). |
| «Відкрити Telegram» (`.auth-alt`) | `href="https://t.me/<bot>?start=<code>"` with **`target="_blank" rel="noopener"`**. The `_blank` is the fix, not a nicety — see Purpose. |
| status line (`#tg-wait`) | `role="status" aria-live="polite"`, and it has **one** wording. Polls `/account/telegram-signin/status?code=…` every 2s from `wwwroot/js/telegram-signin-waiting.js`; on `Ready` it navigates to the completion, on `Dead` it navigates back to the door with `?error=telegram_link_expired`. |
| «Я підтвердив у Telegram» (`.auth-alt`) | A plain link to `/account/telegram-signin/complete?code=…`. The floor under the poll: a browser that blocks the fetch must still be able to finish. |
| «Назад» | `/account/sign-in`. A person who opened Telegram and changed their mind would otherwise have no exit but browser Back. |

**Both outcomes are NAVIGATIONS, and that is measured rather than stylistic.** The first
implementation answered `Dead` by rewriting this element's text, and `blazor.web.js` patched the
rewrite away once it loaded — the poll ran, the answer arrived, and the page still said «Чекаємо на
Telegram…» (live dev server, #5304). **A static-SSR page's DOM is not the script's to keep**: Blazor
patches it back to the server's markup, silently, so anything a script writes there — including a
re-entrancy marker attribute, which is how the first version's guard became a no-op — is temporary.
A navigation cannot be patched away, and the door already words the failure it lands on.

**`telegram_link_expired` had no copy until this change.** `CompleteAsync` has redirected with it
since #5136, and #5286 — which worded `telegram_unavailable` and `telegram_session_lost` — missed it
and `telegram_no_account` both. Under the door's `_ => null` arm that meant **no banner at all**: the
same silence #5286 was filed about, in the same door. Both are worded now.

**Static SSR with a plain script, not a circuit.** The page's whole job is to survive being backgrounded
while the person switches to the Telegram app and back; a Blazor circuit that drops in that interval
takes its own timer with it. CSP is `script-src 'self'` with no `'unsafe-inline'`
(`SecurityHeadersMiddleware`), so the two URLs reach the script through `data-*` attributes rather than
an inline block.

**The poll answers three things, and only to the minting browser.** `TelegramSignInProgress` is
`Waiting` · `Ready` · `Dead`; unknown, spent, expired and wrong-session all collapse into `Dead`, the
same collapse `CompleteAsync` makes when it answers every one of them `telegram_link_expired`. Telling
them apart would turn an anonymous poll into an oracle for whether a code someone is holding was ever
real — and the code travels through Telegram in plain sight, so someone else holding it is the threat
model, not an edge case.

`Waiting` covers the **registration window** as well as the ordinary one: a person with no account yet
has their code *claimed* at `/start` and only *resolved* when they share their contact, so a page that
read "not resolved" as "over" would give up mid-registration.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | N/A — nothing is fetched to render the page. |
| empty | N/A. |
| waiting on an external actor | **the page's whole subject** — the status line, polite-live. |
| mutation success | leaves the page: a real navigation to `…/complete`, which issues the cookie and routes on to `/me/feed` («Актуальне», #6368), or — for a NEW account — the first screen of its registration intent (DEC-159: `/account/secure-your-account` is retired). |
| validation failure | the code step's own error codes (`otp_expired`, `otp_attempts_exceeded`, `otp_code_required`, …) — `/account/sign-in/phone/confirm` redirects to the DOOR with them, which is where that copy already lives (`../sign-in/spec.md`). This page deliberately does not grow a second copy of it: one wording per failure, on the surface that already words it. |
| mutation failure | leaves the page: the poll's `Dead`, and the completion's own refusals, land on the door with `telegram_link_expired` / `telegram_session_lost` / `telegram_no_account`. |
| unavailable | no `?code=` → the door with `telegram_session_lost`; bot not configured → `telegram_unavailable`. Neither gets copy of its own here: both are someone who arrived by hand or on a stale bookmark, and starting again is the only thing either can do. |

## Discrepancies / backlog

- **A person who has an account but NO Telegram binding is still stuck on this screen's Telegram path**, and #5322 does not change that: no code is sent (there is no chat to send it into), and the deep link ends at `TelegramSignInRegistration`, which refuses because the key already resolves (`TelegramSignInRegistration.cs`, and the note in [`../sign-in/spec.md`](../sign-in/spec.md)). Their way in is the door's SMS alternative. Recorded here because this screen is now where that dead end is most visible — a code field they cannot fill and a link that cannot finish — not because it was introduced here.
- **The deep link is not opened automatically.** A `window.open` on page load is a popup, and browsers
  block it — so the person taps once here. Removing that tap means minting the code before the door
  renders (so the key itself can be an `<a target="_blank">` under the person's own gesture), which
  would create a database row on every view of `/account/sign-in`. Not taken; recorded so the next
  reader sees a decision rather than an oversight.
