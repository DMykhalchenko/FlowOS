# Phone claim (`/account/phone-claim`) — page spec

> **DEC-365 (owner 2026-10-17, #7378):** a number proved by SMS that an email-keyed account holds is claimed by a **letter to that account's email**. This page is where the letter's two links land.

| field | value |
|---|---|
| **Route** | `/account/phone-claim` (query: `token`, `answer=yes` or `no`; after the POST, `result`) |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Account/PhoneClaimPage.razor` |
| **Layout** | AccountLayout |
| **Auth** | anon (the token is the credential) |
| **Archetype** | Public-Marketing (auth surface) — see [`../sign-in/spec.md`](../sign-in/spec.md) |
| **Mockup** | removed (#10828 layer 6) — the board is the only visual source, see [`board-index.md`](../../../redesign/board-index.md) |
| **Status** | spec-first for #7378 |

## Purpose

The person who owns the email of an account receives «Хтось підтвердив номер +380 •• ••• 12 34, вказаний у вашому профілі. Зробити його способом входу?» and answers it. **Nothing changes on GET** — mail scanners and link previewers open every link in a letter, and a link that acted would answer both «Так, це я» and «Це не я» in the same second for nobody. The page repeats the question for the masked number and the answer is a POST (`/account/phone-claim/resolve`).

## The token (what the page can say, because the platform owns it)

Single-use, **24 hours**. The platform stores it (`AspNetUserTokens`, name `PhoneClaim`, one per account — a new letter replaces the previous one). Because the platform owns the token it **knows the cause**, so D33-E1's rule «name the cause only if you know it exactly» holds and the three failures are three screens (D32-K9):

| State | When | Screen |
|---|---|---|
| **question — yes** | token valid, `answer=yes` | «Зробити номер способом входу?» · the masked number · the key «Так, це я» (POST) · «Назад» to sign-in |
| **question — no** | token valid, `answer=no` | «Це не ваш номер?» · «Ми приберемо номер +380 •• ••• 12 34 з профілю» · the key «Прибрати номер» (POST) |
| **done — yes** | the POST resolved `yes` | «Готово. Номер +380 •• ••• 12 34 тепер — ваш спосіб входу» · the key «Увійти» |
| **done — no** | the POST resolved `no` | «Готово. Номер прибрано з профілю» · the key «На головну» |
| **expired** | older than 24 h | «Посилання застаріло» · «Минуло 24 години. Введіть номер на вході ще раз — ми надішлемо новий лист.» · «Увійти» |
| **used** | already answered (either answer) | «Це посилання вже використано» · what was answered is not repeated (the page is anonymous) · «Увійти» |
| **invalid** | no such token (malformed, another account's, or replaced by a newer letter) | «Посилання не діє» · «Можливо, ви запросили новий лист — відкрийте останній.» · «Увійти» |

A claim whose number has meanwhile become **another account's key** (someone registered it between the letter and the click) resolves to the **invalid** screen for `yes` — the number cannot be made the key of two accounts — and the number stays in the profile unconfirmed; `no` still removes it.

## What «Так, це я» does, exactly

`UserName` of the account becomes the number (the key, DEC-116/117), `PhoneNumber` the same, `PhoneNumberConfirmed = true`; the security stamp is renewed (every session of that account ends; the person signs in again — by the number, which now resolves it). The email and password are untouched and keep working: the email sign-in resolves by address. **«Це не я»** clears `PhoneNumber` (and its confirmation) from that profile and leaves `UserName` alone.

## Component inventory

Text, one POST form per question state (`<form method="post" action="/account/phone-claim/resolve">` with hidden `token` and `answer`), the funnel's shared chrome — **`AuthLangTheme`** and **`AuthDock`** in the canon order *copy → `.auth-util` → `AuthDock`* (see [`../verify-email/spec.md`](../verify-email/spec.md)). The form lives outside the dock and the key references it by `form=` id, for the reason that page records.

## Required states (page-canon §8)

Loading: none (server-rendered). Empty: not applicable. Error: the three failure screens above; a resolve that throws shows the **invalid** screen and logs. Both themes, 390 and 1440 px; touch targets ≥ 44 px (the dock keys).

## The letter (D42-E1)

`Email.PhoneClaim` — mood **КЛЮЧ** (the link is the message): subject «Підтвердіть номер для входу у FlowOS»; body names the masked number and says nobody has acted on it yet; the button is «Так, це я»; the second link «Це не я: <url>» is a line in the body, because the letter shell carries one button. Sender: the platform's (`no-reply@…`), name «FlowOS» — this is a security message, not a studio's (D42-W3).
