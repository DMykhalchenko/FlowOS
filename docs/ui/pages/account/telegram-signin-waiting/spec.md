# Telegram sign-in, waiting (`/account/telegram-signin/waiting`) — page spec

| field | value |
|---|---|
| **Route** | `/account/telegram-signin/waiting` — always with `?code=<si_…>`, minted by the door |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/TelegramSignInWaitingPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) Discrepancies |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | TRC-UI-AUTH-001 |
| **Status** | shipped — FlowOS#5304 |

## Purpose

Step two of the Telegram door (DEC-122 ruling 1). The person has pressed «Підтвердити в Telegram» on
[`/account/sign-in`](../sign-in/spec.md); this is where their browser waits while they press Start in
Telegram, and it is what finishes the sign-in when they come back.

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

Copy → `.auth-util` → `AuthDock`, the canon order this funnel already uses. Vocabulary:
**[`AuthLangTheme`](../../../components/AuthLangTheme/spec.md)** · **`AuthDock`** — two keys, «Назад»
(`.adk`, back to the door) and «Відкрити Telegram» (`.adk .adk-confirm`, the primary) · **`.auth-alt`**
— the same quiet text link the door uses for its SMS alternative, here carrying the manual completion.

No fields: there is nothing to type on this screen.

## Behaviour

| Element | Behaviour |
|---|---|
| «Відкрити Telegram» | `href="https://t.me/<bot>?start=<code>"` with **`target="_blank" rel="noopener"`**. The `_blank` is the fix, not a nicety — see Purpose. |
| status line (`#tg-wait`) | `role="status" aria-live="polite"`. Polls `/account/telegram-signin/status?code=…` every 2s from `wwwroot/js/telegram-signin-waiting.js` and navigates the tab to the completion the moment the answer is `Ready`. |
| «Я підтвердив у Telegram» (`.auth-alt`) | A plain link to `/account/telegram-signin/complete?code=…`. The floor under the poll: a browser that blocks the fetch must still be able to finish. |
| «Назад» | `/account/sign-in`. A person who opened Telegram and changed their mind would otherwise have no exit but browser Back. |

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
| mutation success | leaves the page: a real navigation to `…/complete`, which issues the cookie and routes on to `/me/feed` or `/account/secure-your-account`. |
| mutation failure | leaves the page: the completion redirects back to the door with `telegram_link_expired` / `telegram_session_lost`, which [`../sign-in/spec.md`](../sign-in/spec.md) already words. |
| unavailable | no `?code=` → the door with `telegram_session_lost`; bot not configured → `telegram_unavailable`. Neither gets copy of its own here: both are someone who arrived by hand or on a stale bookmark, and starting again is the only thing either can do. |

## Discrepancies / backlog

- **The deep link is not opened automatically.** A `window.open` on page load is a popup, and browsers
  block it — so the person taps once here. Removing that tap means minting the code before the door
  renders (so the key itself can be an `<a target="_blank">` under the person's own gesture), which
  would create a database row on every view of `/account/sign-in`. Not taken; recorded so the next
  reader sees a decision rather than an oversight.
