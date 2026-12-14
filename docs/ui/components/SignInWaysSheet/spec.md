# SignInWaysSheet — spec

Board: `canvas/PublicLoginWays.html` («Вже є акаунт?»), `canvas/PublicLoginFollow.html` («В обране» гостем, layer 3a-2) — via `docs/ui/redesign/board-index.md`; D52-S9, D52-S10.

| field | value |
|---|---|
| **Type** | `SignInWaysSheet` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/SignInWaysSheet.razor` (+ `.razor.css`, and one rule in `wwwroot/css/app.css`) |
| **Built on** | `FlowSheet` — swipe, Esc and the scrim close it; there is no «Назад» (D52-E2) |
| **Status** | #7319 layer 3a-1 |

The sheet of ways to sign in that opens **over a public page**. It is not a second sign-in page: every row starts its own way at once and ends back at `ReturnUrl`, a path of this site.

| Row | What it does | Drawn when |
|---|---|---|
| Ключ доступу | the passkey picker, from the sheet (`data-passkey="sign-in"` with `data-return-url`, handled by `passkey.js`) | always |
| Telegram | a form POST to `/account/telegram-signin/start` with `ReturnUrl`; the completion returns there, a new account too (owner 28.10, #8849: after an action the person returns to where they began) | only when the platform bot is configured (`PlatformTelegramBotOptions.IsConfigured`) |
| Google | a link to `/account/google-challenge?returnUrl=…` | only when the Google scheme is configured |
| E-mail | a link to `/account/sign-in?method=email&returnUrl=…` — the e-mail sheet of the door opens at once | always, except in the folded guest sheet (`OthersFolded`, D52-X63i) |

A row for a way the host has not configured is not drawn (D52-S5 «нет данных — скрыть, не подставлять»): a row that leads to `telegram_unavailable` is a promise without its keeping. Under the rows: «Мова й тема — як у вашому пристрої» with the existing `FlowLanguageSwitcher` (`Separated`) — one switch, not a second.

**Parameters:** `Title`, `Subtitle` (the class being booked), `PersonName` + `PersonPhotoSrc` (the person's card for «В обране» — the name is not declined, D52-E5, so the title never carries it), `ReturnUrl`, `OnClose`.

**The door's own sheet (#7363, board `SignInMore`).** The phone's choice screen of `/account/sign-in` opens this component for «Інші способи»: `ShowPasskey=false` (the passkey is a button of the screen), `ShowFacebook=true` (a row where the Facebook scheme is configured, to `/account/facebook-challenge`), `ShowLanguage=false` (UA · EN stand on the screen), `Footnote` (the note under the rows). The defaults keep the public-page sheet as it was.

**The «Шукаю» guest sheet (#12147, D52-X63g, board `SeekFormGuestSheet`).** A guest's «Надіслати запит» on a «Шукаю» form opens this component titled «Куди написати, коли зʼявиться заняття?», with `ShowPhone=true` (a «Телефон» row; with `PhoneInSheet=true` — D52-X95, #12891, boards `SeekFormGuestPhone` and `SeekFormGuestCode` — it opens a name-and-number step and then a code step INSIDE the sheet, posting to the door's own `/account/sign-in/phone`, `/confirm` and `/resend`; the door answers back to the form (`SeekFormDoor`) with `phone=phone|code` and `phoneError=<code>`, and a new account takes the given name, so no name gate; without the flag the row is the link `/account/sign-in?step=phone`), `OthersFolded=true` (Facebook and the passkey behind one «Інші способи» row with the hint «Facebook, ключ доступу», unfolded in place, the passkey last; no e-mail row, because e-mail with a password signs in only to an account that exists — D52-X63i — and that is «Вже є акаунт? Увійти» on the form), `ReachHints=true` (each hint says where we will write — «напишемо в боті FlowOS», «напишемо на пошту Google», «код у SMS, напишемо в SMS») and `ShowLanguage=false`. Every way returns to the form with its chips and `send=1`; the form sends only on the mark of the tap (`seek-intent.js`), so a link alone never sends.

**Limits.** The passkey row cannot be driven end to end in a headless browser (no authenticator); its trigger and return address are asserted, the ceremony is `passkey.js`'s own. The Telegram completion returning to `ReturnUrl` needs the bot and is verified through the start's cookie (integration test), not through a real confirmation.
