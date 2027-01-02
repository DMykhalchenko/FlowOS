# SecuritySettingsBody — spec

| field | value |
|---|---|
| **Type** | `SecuritySettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/SecuritySettingsBody.razor` *(path corrected — canon-rot sweep #2460; the component is alive, only the recorded path was dead)* |
| **Status** | **live** *(header corrected #5323 — this spec's own ~300 lines below were the live, ratified documentation of an alive component the whole time; the "folded" header and the `Profile/spec.md` pointer were never updated after #2132's settings-ring redesign superseded the #1890 fold plan. `Profile/spec.md` has never documented any of this.)* |

Settings-drum CONTENT (linked accounts, phone, email, password) — page-canon §5a's settings row-law.

## The list (#8354) — supersedes the layout of «Section structure» below

**Board:** `Security` → `SecurityFull`, `SecurityStates`, `PhoneChangeNew`, `PhoneChangeCode`, `EmailChange` (`docs/ui/redesign/canvas/`, index row `/settings`).
The behaviour documented in the sections below (native POSTs, the key gate, the statuses, the passkey and provider honesty rules) stands; **where
they describe the old layout — flat sections, a field per row, the Приватність accordion — this section wins.**

**One list «Способи входу»**, each row an `AssistRow` — icon · title · detail · one plain-text action in the take colour (`.sec-act`, 44px) —
then the rule `SecuritySettings.MethodsRule` («Телефон — ключ облікового запису: його можна змінити, але не прибрати. Інші способи можна прибрати.», DEC-116),
then the пароль accordion, then the row «Приватність ›».

| # | Row | Detail | Action |
|---|---|---|---|
| 1 | Телефон | masked number · `ключ` · badge `не підтверджено` when stored and unconfirmed · `не додано` | **Змінити** / **Додати** / **Підтвердити** (a stored, unconfirmed number — owner 23.10, board row variants) → the number sheet. Never a removal — the number is the key |
| 2 | Ключ доступу | the passkey's own detail · `не додано` | **Прибрати** (native POST) per key; **Додати** (hidden until `passkey.js` finds WebAuthn). A second key is a row of its own *(нет доски: the boards draw one row per key and no way to add another)*. **Absent** while `_passkeysSupported` is false |
| 3 | Telegram | `підключено` (the platform binding carries no `@handle` here) · `не підключено` | **Відвʼязати** (the platform bot's binding, DEC-101, #5876) / **Підключити** (`StartPhoneVerificationAsync`). Absent with no bot configured and nothing bound |
| 4 | Google | `підключено` · `не підключено` · `недоступно зараз` | **Прибрати** / **Додати** (native POSTs) · `—` when the scheme is not registered (#3842) |
| 5 | Facebook | same | same |
| 6 | E-mail і пароль | the address · badge `не підтверджено` · `не додано` | **Змінити** / **Додати** → the e-mail sheet |

**The primary way** (DEC-432, D52-X63j, board `SecurityTelegramKey`, #12166 layer 5): on an account born by its Telegram id, row 3 carries the badge «основний» in place of **Відвʼязати**, and the rule under the list reads «Спосіб, яким створено акаунт, прибрати не можна. Інші можна, поки залишається хоча б один.» The server refuses the removal too (`SignInWays.Primary`, `sign_in.primary_way`), so a forged POST changes nothing. A phone-keyed account keeps row 1 as its key and the rule above.

**D52-X63k — the other ways an account is created with** (same pattern, no board of its own): an account created with **Google** carries «основний» on row 4 in place of **Прибрати**, one created with **Facebook** on row 5; an old account with an e-mail and a password carries it on row 6 beside the title, and keeps **Змінити** (it opens the e-mail sheet, the way to the password too — not a removal). The way is recorded at birth (`FlowOSUser.SignedUpWith`); an e-mail-keyed account born before it is read from what it holds (one provider login and no password → that provider; a password and no provider login → «E-mail і пароль»; anything else → none, and the last-way rule alone holds). A forged unlink of the primary way is refused with `error=primary_way`.

**An e-mail that IS the account key cannot be changed** (owner ruling C, 2026-12-04, #12166): the e-mail sheet's save answers `error=email_is_key` — «Через цей email ви входите в акаунт, тому змінити його не можна.» — before any code or letter is sent, and nothing is written. The key is fixed at birth (DEC-432); writing a new address would leave the key on the old one and fail the confirmed-key gate. A phone- or Telegram-keyed account changes its address as before.

**Sheets** (`SecurityPhoneChangeSheet`, `SecurityEmailChangeSheet`): a `FlowSheet` over the list; the actions are the **dock** («Скасувати · Надіслати код / Підтвердити / Зберегти»),
and the dock key submits the sheet's **native POST form** with `flowosSubmitForm` — the endpoints are unchanged and still bump the security stamp, which a circuit cannot
write a cookie for (see «Email vs Password»). The number sheet opens by itself on the redirect back carrying `phase=code` or a phone/OTP error; the code step names the number from the sealed cookie of the send (`CodeStepPhoneCookie`, #11917) — the address carries no phone number. The e-mail sheet shows the
current address, `не підтверджено` and **Надіслати лист ще раз** (its own hidden form, referenced by `form=`), the new address and the password.

**Key-gate banner** (`SecurityStates`): one line — «Додайте номер телефону — це ключ вашого облікового запису» — and **Додати номер ›** beside it, which opens the number sheet. A stored but
unconfirmed number reads «Підтвердьте номер телефону …» / **Підтвердити номер ›** *(нет доски: the board draws only the no-number state)*.

**Not built here, on purpose:**
- **«Інші пристрої» / «Вийти на всіх інших пристроях»** (`LogoutOthers`) — no backend exists (session and refresh-token revocation); the row appears with it, never as a dead button. #8380 (P2).
- **The code of the number change is sent by SMS, to the new number** (DEC-378, owner 2026-10-23 11:06 — replaces DEC-116 in the channel of confirmation). The boards `PhoneChangeNew` / `PhoneChangeCode` were corrected to «Код прийде в SMS на цей номер» / «Код із SMS» on the branch `docs/canvas-boards-2026-10-23`; the copy of the sheet follows them once they are in `main`. #8378 (the code through Telegram) is cancelled.
- **A Telegram-keyed account with no password and no confirmed address adds one by a code in a letter to that address** (DEC-432, owner ruling B 2026-12-04, #12166; boards `SecurityTelegramKeyEmailAdd` → `SecurityTelegramKeyEmailCode` → `SecurityTelegramKeyEmailAdded`). «Додати» opens the sheet with the line «На цю пошту приходитимуть листи. Щоб входити з нею, після підтвердження задайте пароль.», the field «E-mail» with «Надішлемо на цю адресу код для підтвердження.» under it, no «Задати пароль ›», and the dock «Скасувати · Надіслати код». It posts `/account/change-email`, which mails the code (Identity's e-mail token, bound to the address) and redirects back with `phase=email-letter-code`; the code step is «Код із листа», «надіслали на …», «Надіслати ще раз · через 0:45» (`PhoneCodeResend`, posting `/account/change-email/resend-code`; the server sends nothing within 60 s of the last letter) and the dock «Скасувати · Підтвердити» to `/account/change-email/confirm`. The address rides two sealed cookies (the pending change, and `CodeStepEmailCookie` for the page to name it), never the URL. On success the address is confirmed at once, no link is sent, the status line is «Пошту підтверджено. Щоб входити з нею, задайте пароль.», and the row reads the address on its own line (a long one ends in «…») with «пароль не задано» on the line under it (any account with an address and no password; owner 05.12, layer 6, board edit #12201). An account whose address is already confirmed keeps the rule below. **Drawn as 6 cells, built as the one code field** both other code steps of this sheet use.
- **An account with no password confirms an e-mail change by a code in SMS to its own confirmed number** (owner, 2026-10-23; DEC-378; #8377 server refusal, #8379 the code). The server refuses without the password **or** the code. The sheet shows the address field with the line «Пароля нема — код із SMS надійде на номер облікового запису.», and «Зберегти» posts `/account/change-email`, which texts the code and redirects back with `phase=email-code`; the code step is the board `PhoneChangeCode` pattern («Код із SMS», «Надіслали на +380 50 ••• 77 21.», dock «Скасувати · Підтвердити») and posts `/account/change-email/confirm`. The address rides a sealed cookie, never the second form; the number is the account's own, never typed; the code has its own purpose (`AccountEmailChange`), so a sign-in code cannot redeem it. With no confirmed number the sheet says «Спершу задайте пароль або підтвердьте номер — тоді код із SMS підтвердить зміну.» and «Зберегти» stays off. **Not drawn:** «Надіслати ще раз через 0:45» of the board — the other code step has no resend either; a new «Зберегти» sends a new code.
- **The password** is the sheet `SecurityPasswordSheet` (board `PasswordSet`: «Задати пароль» / «Змінити пароль» with «Поточний пароль», «Новий пароль», «Повторіть», the rule «щонайменше 10 символів»), reached by the link row «Задати пароль ›» / «Змінити пароль ›» at the foot of the e-mail sheet (board `SecurityFull`, row variants). It replaces the accordion; the native POST is unchanged. A failed change comes back to the sheet — «Паролі не збігаються», or Identity's own refusal said in the product's words, never echoed.
- **«Приватність» is its own screen** (`/settings?active=privacy`, board `Privacy`), back to «Безпека»: «Дані», three rows (title · one line · ›) and the policy line. **Not as the board draws it:** the board sends «Видалити обліковий запис» to the page `DataDeletion`, but `/data-deletion` is today the anonymous status page of Meta's callback and has no signed-in request (D38's «Надіслати запит на видалення» is not built) — so the request, behind its confirm, stays in the row, and so does the export request. The cookie row's second line is the true static one («Оберіть, які файли cookie ми можемо використовувати»), not the board's «лише необхідні», which reads a choice only the browser holds.

## Section structure (SUPERSEDED by the list above — kept for the reasoning behind each section) (#6952, narrowed by #7116)

**Owner ruling 2026-10-07 (#7116) — supersedes the six-accordion stack of #6952/#7054.** Only the two
**long, rarely-opened** sections stay a **`FlowAccordion`** (`docs/ui/components/FlowAccordion/spec.md`,
component-canon §4a): **пароль** and **Приватність**. The four sections a person actually reads on
arrival — телефон, email, ключі доступу, привʼязки — are **plain, always-open sections**: nothing to
tap to reach the account key or the sign-in methods. This is still a *named extension*, not a retraction
of §5a's inline-save row-law: every row saves itself (or POSTs) and no section carries a dock.

**Sections, in DOM order** (the issue's order — the registry's «ключі first» reading is NOT adopted: the
phone is the account key and the sole key-gate target, so it stays first):

| # | Section | Label key | Shape | Body |
|---|---|---|---|---|
| 1 | телефон | `SecuritySettings.PhoneNumber` | flat | phone field · key-gate verify notes · Telegram binding · «Change number» form |
| 2 | email | `SecuritySettings.Email` | flat | email field · resend-confirmation · «Change email» form |
| 3 | ключі доступу | `SecuritySettings.Passkeys` | flat, under email | one-line hint · passkeys list + add. **Absent** (heading included) while `_passkeysSupported` is false |
| 4 | привʼязки | `SecuritySettings.LinkedAccounts` | flat | Google / Facebook provider rows |
| 5 | пароль | `SecuritySettings.Password` | **accordion** | change/set-password form |
| 6 | Приватність | `SecuritySettings.SectionPrivacy` | **accordion** | `<PrivacySettingsBody />` — cookie · data export · account deletion |

**Flat sections carry their own title where the field does not.** Телефон and email are titled by their
`FlowLineField` label (10px uppercase `--sumi-3`, §4a), so they get no second heading. **Ключі доступу** and
**привʼязки** have no field to name them — the accordion header used to — so each opens with the same
label treatment as a `FlowLineField` label (`.sec-h`: 10px uppercase `--sumi-3`, no box, no rule, no card —
§0 «lines, not boxes»). Sections are separated by vertical rhythm alone; no new dividers (page-canon §5a
row-law already hairlines the rows inside).

**Passkey hint (#7116):** `SecuritySettings.PasskeysWhy` is **one sentence** — «Вхід за Face ID, Touch ID
або PIN-кодом пристрою замість коду» (EN: «Sign in with Face ID, Touch ID or your device PIN instead of a
code»). The earlier tail («ще один спосіб увійти…», the phone-stays-the-way-in reassurance) is dropped:
the reserve-authenticator reasoning below still holds, it just is not a sentence the person needs on a
settings row.

The **key-gate banner** (#5153) and the **status-banner** line stay ABOVE the sections, as direct
children of the body root — the banner is the first thing read on arrival (its own rationale below), and
the status message reports a round-trip outcome the person needs whichever section it concerned.

**Both accordions are COLLAPSED by default (#7147, owner review 2026-10-07 — reverses #7054's
default-open).** Пароль and Приватність are the long, rarely-opened sections; opening both on every plain
visit pushed the four sections a person actually came for off the first screen. The state stays
caller-computed (FlowAccordion's `Expanded` is a plain two-way parameter, never the component's own guess —
§4a): a visit with **no deep-link** lands with **both collapsed**; a visit that **carries a target** opens
only the accordion it concerns (`ok=password` · `error=account_locked_out` → пароль). Flat sections have
no open-state, so a phone/email/привʼязки deep-link just lands on them already visible, with **both**
accordions collapsed, so the person sees what the redirect was about and nothing else.

`?active=security` alone is the category route, not a target — it is the «no deep-link» case.
**Приватність** has no target of its own and therefore **never opens by default** — the person opens it.

Accordions are **independent** (multi-open) — opening one never closes the other. There is **no
within-body locking** during the key gate: the ring and nav-dock lock (`ShellGateState`) already confines
the person to this category, and the phone section is flat, so the gate's only exit is on screen with no
click.

## What split out, and why (#5323)

Display name and the student-only social media link moved to
[`PersonalInfoSettingsBody`](../PersonalInfoSettingsBody/spec.md) — «Особисті дані», a new settings
category. The owner's own diagnosis: they only ever sat here because they render next to the phone row,
not because they mean anything about security. What stays here does so on the owner's own line —
**authenticators, password, sessions** — not proximity to the phone:

- **Phone** (below) *is* the account key (DEC-116/DEC-117) — an authenticator, not identity metadata.
- **Email** is a named **reserve authenticator** ("email, Google, Meta... signs a person in but grants
  no right to move the key" — see *Provider rows* below) and shares Password's exact native-POST
  carve-out reason (security-stamp bump).
- **Password** and the **linked-provider rows** are literally the sign-in surface.

**#5600 (2026-09-13) re-raised phone/email placement, unresolved.** The owner reported them again as
belonging in Особисті дані — the exact two fields this split named and kept, for the reason given above.
That is not unshipped scope from this section; it asks to supersede the categorization itself, which needs
its own owner ruling (a DEC entry naming what it supersedes) before this section's placement changes. Not
decided here — see #5600. What #5600 *does* change (unconditionally, regardless of the placement ruling)
is how the confirmed state renders — see "Phone verification note" and "Resend confirmation" below.

## One commit per group, and the password focus (#7054)

Each fields-together group is **one native form with exactly one submit** (page-canon §5b rule 4): **телефон**
= new number + current password → «Надіслати код» (then code → «Підтвердити»); **email** = address + current
password → «Підтвердити»; **пароль** = current + new + confirm → one `.sec-edit` key (#7147: the same row-action style and right-aligned placement as the phone/email submits — no longer a standalone `flow-button-primary`). No group carries a second
«Зберегти», and none of them borrows another group's field.

**Password-field focus, measured before touching CSS (the issue's «перевірити спершу»).** The password
fields are plain `FlowLineField`s with no rule of their own in `SecuritySettingsBody.razor.css`. Measured
2026-10-07 on the local dev server (headless Chrome, 1440px, `.lf-input` focused, 600ms settle), light AND
dark: `CurrentPassword`, `NewPassword` and the email field are **identical** — no outline, no box-shadow,
resting line `1px` (`--line`), `.lf-bar` at `scaleX(1)` with the take glow, label `--take-ink`
(`rgb(73,94,48)` light / `rgb(149,175,113)` dark) — which is component-canon §2's line-field focus. **No
deviation was found, so no CSS changed.** Limits of that measurement: local dev, not staging, and a headless
profile with **no saved password** — so the browser's own autofill state (`.lf-input:-webkit-autofill:focus`,
`FlowLineField.razor.css`) was not exercised. If the owner's «нестандартний focus» was seen with a password
manager filling the field, that is the remaining suspect and needs a measurement in that browser.

## Phone number (#3887, instant-apply since #4718; READ-ONLY since #5138; changeable via SMS OTP since #5408/DEC-126)

- **Phone number — the FIELD stays READ-ONLY (FlowOS#5138 — reversed), but the account KEY is now
  changeable through a separate control, below.** The field was once an editable, instant-apply
  `<FlowLineField Name="PhoneNumber" Type="tel">` committing via `UserManager.SetPhoneNumberAsync`, and
  under DEC-116/DEC-117 it must not be that again. `FlowOSUser.PhoneNumber` is no longer a contact field:
  it mirrors the **account key** in `UserName`, and a typed value written into one but not the other
  leaves the account lying about its own key — one number on screen, another one you sign in with.

  **#5408/DEC-126 corrected a premise this row was written on.** #5138 believed
  `ActorPhoneVerification.ConfirmAsync` (the Telegram-webhook confirmation service, wired to the
  verification note immediately below) was the promised "prove the new one" mechanism — it is not: that
  service writes only `PhoneNumber`/`PhoneNumberConfirmed`, never `UserName`, so no path ever actually
  moved the account key. Until #5408 there was **no way at all** to change the number a person signs in
  with. DEC-126 closed that gap with a **second, independent** mechanism — SMS OTP to the new number,
  the "Change number" control below — while leaving the Telegram note's own job alone: it still proves
  liveness/contact of whatever number the account already carries, and does not move the key.

  **The row still renders, and says why it cannot be typed into.** A field that silently becomes
  read-only — or vanishes — is a hidden door, not a closed one (#3842); `PhoneReadOnlyReason` now points
  at the "Change number" control rather than at Telegram alone, since Telegram is no longer the only door.

  The old behaviour's own rationale is kept here because it still explains why the field could not simply
  stay editable: `SetPhoneNumberAsync` clears `PhoneNumberConfirmed` (#4788), which was correct for a
  typed claim and is exactly what made an edit here able to un-prove a key.

- **"Change number" (#5408/DEC-126) — the actual key-change mechanism, independent of Telegram.** A
  `.sec-edit.sec-phone-toggle` button beside the phone field (same row-sharing shape as the email row's
  own header-toggle, `#5378`) reveals a collapsed two-step form, native POST for the same reason
  Password/Email are (the write bumps the Identity security stamp):
  1. **Send** — a new `<FlowLineField Name="NewPhoneNumber" Type="tel">` (not `Name="PhoneNumber"` —
     the disabled current-number field above already uses that name, and two same-named inputs in one
     DOM is an autofill/selector ambiguity even though the disabled one is never submitted, found in
     review) plus `CurrentPassword` (`<FlowLineField Name="CurrentPassword" Type="password">`, hidden
     when the account has no password — same waiver Password/Email give) posts to
     `/account/change-phone-number`, which also refuses here — before any SMS is sent — a number that
     already keys another account (found in review: refusing only at confirm would let an authenticated
     caller cause a real SMS to a stranger's phone before the write was ever refused). Re-authentication
     is required here, not optional (DEC-126 ruling 3): the OTP round trip alone only proves the caller can
     receive SMS at a number they typed, which is trivially true of an attacker's own phone under a
     hijacked session — the SAME takeover shape the email row's own re-authentication comment describes,
     applied to the field that is actually the account key.
  2. **Confirm** — shown when the redirect carries `phase=code`, a code-entry
     `<FlowLineField Name="Code" Type="text" inputmode="numeric">` posts to
     `/account/change-phone-number/confirm`. **No password field here** — the send step's password check
     is bound to this step by a sealed, HttpOnly pending-cookie
     (`FlowOS.Web.Account.PendingAccountKeyPhoneChange`), so asking again would be redundant, and skipping
     it would NOT reopen the gate the cookie already closes.

  **No help line (#7054, page-canon §5b rule 2).** The «Telegram вище підтверджує, що це справді ви…»
  sentence (`ChangePhoneNumberWhy`) that used to open this form is **deleted**, key and all: the two
  affordances are told apart by their own labels («Змінити номер» / «Підтвердити через Telegram»), and a
  caption narrating a self-evident control is the tautology §4b rung 1 deletes. The key-gate banner is the
  one prose this body keeps (§5). The code-entry step's «code sent to …» line stays — it is status, not help. Independent of the Telegram binding by design (DEC-126 ruling 2): completing this
  flow never rebinds or revokes `PlatformTelegramBinding`.

  **Also the way out of the phone door's `phone_held_by_another_sign_in` refusal (#5523), not only a
  brand-new number.** Nothing in `AccountKeyPhoneChangeService` requires the target number to be
  unfamiliar to the account — it succeeds because Identity's own `NormalizedUserName` uniqueness check
  is the only thing standing between "unclaimed" and "already somebody's key". An account created
  before #5135 (email-shaped `UserName`, the number merely *claimed* in `PhoneNumber`,
  `PhoneNumberConfirmed = false`) types that SAME number into "Change number" and proves it here —
  no new write path, no manual SQL. [`sign-in/spec.md`](../../pages/account/sign-in/spec.md) documents
  the door side: on that refusal the auth sheet opens straight to this control's email/password
  gateway, `ReturnUrl` defaulting here unless the door already carried one of its own.
- **Key-gate banner** (#5153) — rendered ABOVE everything else in this body, and only while the
  account-key hard gate is holding this circuit here (`ShellGateState.HardGateActive` with
  `HardGateCategory == "security"`). It says three things in one breath: the rest of the product is
  locked, this is why, and here is what releases it — because they are one fact and splitting them is
  what made the first version unreadable.

  **Why it exists at all.** #5137 shipped the gate without one. The owner's first live look reported
  «не совсем понятно что требуется ввести номер телефона для разблокировки»: every category dimmed,
  the dock locked, and the only thing on screen about any of it was the 13px muted verification note
  below. That note was **correct as a footnote** about the row above it (#4823) and became the gate's
  only instruction by accident — a second job it was never styled, worded or positioned for. It states
  a FACT («номер не додано») where a REQUIREMENT was owed.

  **DEC-152 also retires this banner's own "no number, it comes from Telegram" framing.** That framing
  was specifically about Telegram's push mechanism (`IssueAsync` needs no typed number, so the banner
  could truthfully say "nothing is asked of you"). SMS has no such property — confirming by SMS always
  means typing a number into the #5408/DEC-126 form, stored or not — so the banner's SMS-primary copy
  states the requirement plainly rather than reusing language that only ever described the OTHER
  channel.

  Mirrors the disciplines gate's banner (`page-canon.md` §5, which now says the banner belongs to ANY
  hard gate rather than to that one category) — but **with its own CSS rules, not that page's**.
  `.guide`/`.gl` live in `Student/SettingsPage.razor.css`, and Blazor scopes CSS per component, so
  borrowing those class names here would give an *unstyled* element rather than an inherited one — the
  same trap this spec already records for `.sec-edit` (#4663, #4736).

  **A working alternative gets named here too, not only implied (#5877), and DEC-152 swaps which one is
  primary.** The banner is the first thing read on arrival. Before DEC-152, Telegram was the correct,
  single-tap answer for most people (#5137: 5 of 7 production accounts arrive with no phone key at all)
  and SMS was the pointed-to alternative for the Telegram-binding-conflict edge case
  (`PlatformTelegramReplies.TelegramAccountAlreadyBound`, refused **inside the Telegram chat** — a
  refusal that never round-trips to this circuit, so the banner cannot react to it and can only state,
  permanently, that a second way exists). DEC-152 reverses which channel the banner leads with: SMS is
  named first, Telegram is the permanent pointer. `KeyGateBody`'s sentence: «Решта FlowOS заблокована,
  доки ваш номер телефону не підтверджено — це те, що ідентифікує ваш акаунт. Підтвердіть його по SMS
  нижче. Не вдається підтвердити по SMS? Нижче також можна підтвердити номер через Telegram.» / "The
  rest of FlowOS is locked until your phone number is confirmed — it is what identifies your account.
  Confirm it by SMS below. Can't confirm by SMS? You can also confirm a number through Telegram below."
  Still phrased as a conditional ("can't confirm"), never naming the specific failure mode — the common case
  has no conflict at all, on either channel, and naming one would read as a warning aimed at everyone.

- **Phone verification note** (#4823) — a line directly UNDER the phone row, not a section of its own: it
  is a fact about that row, and the person who has just typed a number is exactly who needs telling that a
  number is not proof of itself. **DEC-152 (2026-09-28) makes SMS the primary confirm action here, Telegram
  the fallback** — see the "three states, not two" and "permanent pointer" passages below for the full
  rationale; this line and
  the two below it describe the CURRENT (post-DEC-152) shape, not a historical one. Unverified → «Номер ще
  не підтверджено.» plus a `.sec-edit` text button («Підтвердити номер по SMS») that opens the existing
  #5408/DEC-126 "Change number" form (typing + an SMS OTP), the same mechanism the door's own SMS-primary
  branch now leads with (DEC-152). Verified → a small `.ctxbadge` reading «Підтверджено», beside the
  field's own label in `.sec-phone-head` — not a line under the row (#5600, corrected below).

  **Confirmed state moved from a full-row sentence to a label-adjacent badge (#5600).** The line used to
  read «Номер підтверджено.» as its own `<p role="status">` under the field, in the same visual weight as
  the unconfirmed prompt above it. Reported from staging (owner, 2026-09-13) as reading like a body
  sentence where the two-word fact it states («confirmed», about the field right above it) should be
  small and attached to that field's label instead — the same misreading-by-proximity shape #4774 named
  (a bare confirmation word must visibly tie to the field it confirms). The badge renders in `.sec-phone-
  head`, the same header row that already holds the field and its «Змінити номер» toggle, reusing
  component-canon §4a's global `.ctxbadge` class (`wwwroot/css/app.css` — `--take-lo` background,
  `--take-ink` text, 10.5px bold, radius 7) directly, the same way `FlowCreatePanel`'s context-prefill
  badge already does. **This is not the `.sec-edit` borrowed-scoped-class trap** (#4663, #4736): that
  trap is about a class scoped by Blazor to a *different* component's own `.razor.css`, which renders
  unstyled here; `.ctxbadge` lives in the global, unscoped stylesheet loaded on every page, so reusing it
  needs no local reimplementation. Unconfirmed and no-bot-configured states are unchanged: they carry an
  action or an explanation a badge cannot hold, so they keep the full-row `.sec-phone-verify` sentence
  form. **The row wraps (`flex-wrap`) rather than squeezing the field** when the badge and the «Змінити
  номер» toggle no longer both fit beside it at mobile width — the same stack-under-rather-than-squeeze
  fix the email row's own submit step already uses (#5378).

  **The wrap itself was dead on both rows until #5731 — the ratified answer is that it should wrap, and
  now it actually does.** `.sec-phone-head > :first-child` / `.sec-email-head > :first-child` compiled to
  `[…scope] > :first-child[b-…]`, and FlowLineField's rendered root (`.lf`) carries FlowLineField's OWN
  Blazor CSS-isolation scope, not this component's — so the selector never matched either row's field,
  which sat at its flex-item UA default (no `flex-grow`, no `min-width` floor) rather than the
  `flex: 1 1 auto` this file already documented. The email row's default happened to starve the field down
  to ~185px, clipping a real address to «stand.student@demo.f»; the phone row's shorter value mostly hid
  the same defect. Fixed with `::deep .lf` (`SecuritySettingsBody.razor.css`, the same escape hatch
  `FlowFieldRow.razor.css` already uses against this component), plus an explicit `min-width: 220px` on the
  email field so the row has a concrete floor to overflow on before wrap kicks in. **Owner ratified
  2026-09-16 (#5731): a badge/toggle pair landing on its own line under the field at 390px, inset with the
  field rather than the row edge, is the intended mobile answer** — not a defect to redesign around.

  **#7147 (owner review 2026-10-07, sketch on the issue) moves both halves of this row's header.** The
  *badge* sits on the **label line, right after the label text** — passed to `FlowLineField` as its
  `LabelAddon` (see its spec), so it floats with the label and cannot drift from it; and the *action button*
  sits on the **input row**, at the row's trailing edge, bottom-aligned with the value's underline
  (`align-items: flex-end`) — no longer top-aligned against the label line. The `.sec-phone-actions` /
  `.sec-email-actions` grouping wrapper (#5714) is **gone**: its only job was to keep a badge and a button
  centred against each other, and they no longer share a line. The same placement applies to the **email**
  row. The wrap rule survives for the button alone: if the field's floor (`min-width`) no longer leaves
  room for it, the button drops to its own line under the field — the #5731 ratification covered that
  case for the pair, and still holds for the button.

  **Accessible name carries the full sentence, not the badge's visible word.** `aria-label` on the badge
  is the original «Номер підтверджено.» — shrinking the *visible* text to «Підтверджено» would otherwise
  also shrink what a screen reader announces, for a `<span>` sibling that (unlike the FlowLineField's own
  `<label>`) is not part of the input's accessible name and so cannot rely on visual proximity to say
  which field it confirms.

  **Placement (which settings category holds Phone/Email) is unchanged by #5600** — see the note under
  "What split out, and why (#5323)" above. #5600 only changes how the *confirmed* state renders, not where
  the field lives; the owner's placement question is open pending a ruling, tracked on the issue.

  **Rendered whenever a bot exists to verify with — a stored number is NOT a precondition (#5137).** A
  stand where the platform bot is unconfigured shows nothing at all rather than a dead link
  (`IPlatformTelegramVerificationClient.IsAvailable`) — an unset bot is the normal state of every stand
  until an operator sets a token, not a fault. That half is unchanged.

  What changed is the *number* half, and it changed because DEC-116 made the phone the account
  **identifier**, confirmed by exactly one channel. Three facts make requiring a stored number wrong:

  - `IPlatformTelegramVerificationClient.IssueAsync` takes only a `PlatformActorId`. **The deep link
    never needed a number** — the dependency was historical, from when this line was conceived as a
    footnote about the row above it rather than as the door to the key.
  - `ActorPhoneVerification.ConfirmAsync` **replaces** whatever the account carried with the number
    Telegram vouched for. A number typed first is a value that will be overwritten seconds later, and
    by DEC-116 it could never have become the key anyway.
  - Measured on production 2026-09-05: **5 of 7 accounts carry no number at all.** Under #5137's gate
    those are exactly the people held here, so the precondition hid the only exit from precisely the
    people who could not leave without it. A gate whose door renders only for those who do not need it
    is a trap, not a gate.

  So the note carried **three** states before DEC-152, and carries **two** after it:

  | Account state | Line | Action |
  |---|---|---|
  | not verified (no number stored, OR one stored but unconfirmed) | «Номер ще не підтверджено.» | «Підтвердити номер по SMS» — opens the #5408/DEC-126 form |
  | confirmed | `.ctxbadge` «Підтверджено» beside the label, in `.sec-phone-head` (#5600) | none |

  **DEC-152 collapses the "no number" / "unconfirmed" distinction that #5137 introduced, deliberately —
  it does not carry over as a cosmetic swap.** That distinction existed only to tell a person that
  Telegram's deep link needs no typed number ("the number arrives as evidence, not as a claim"). SMS has
  no such property: confirming by SMS always means typing a number into the #5408/DEC-126 form, whether
  or not one is already stored, so there is nothing left to distinguish on the primary line — both cases
  now read the one channel-neutral fact, «Номер ще не підтверджено.», and both open the same form. The
  distinction Telegram-specific reasoning does not silently vanish: it still applies to the FALLBACK
  branch below, where the Telegram deep link genuinely needs no number, exactly as it always has.

  The action reuses this component's own `.sec-edit` rule rather than a class borrowed from elsewhere:
  Blazor scopes CSS per component, so a borrowed class is an *unstyled* class, not an inherited one
  (#4663, and #4736 where two adjacent CTAs rendered as one run-on word on production for exactly that).

  **A permanent pointer sits directly under the SMS button too, not only in the banner (#5877), and
  DEC-152 swaps which channel it points AT.** Before DEC-152 this was the SMS escape from a Telegram
  refusal (prod measured three Telegram refusals in three minutes on one account, flowos-ops#1984); it is
  now the Telegram escape from an SMS-OTP friction case (a number the carrier is slow to deliver to, a
  person who would rather not type a code). **This one still cannot be a reactive hint** for the same
  underlying reason ruling out a reactive Telegram-side hint always did: neither failure mode round-trips
  cleanly to a state this circuit can react to synchronously in every case, so the pointer stays
  unconditional rather than conditional on an observed failure. Renders inside the same
  `@if (!_phoneConfirmed && PhoneVerification.IsAvailable)` block, as a second, `flow-muted`-toned
  `.sec-phone-verify` line directly below the SMS row: «Не вдається підтвердити по SMS?» ("Trouble
  confirming by SMS?", new key `SecuritySettings.PhoneVerifyTroubleHintSms`) plus a `.sec-edit` button
  «Підтвердити через Telegram» ("Confirm through Telegram", the existing `SecuritySettings.
  VerifyPhoneViaTelegram` — same string, now in the secondary slot) that calls `StartPhoneVerificationAsync`
  (mints a code, navigates to the platform bot's deep link) — the exact mechanism that used to sit in the
  PRIMARY slot, unchanged in every respect except position and which line names it.

  **Deliberately not a second «Змінити номер».** An identically-labelled second button doing the
  identical thing, sitting one line under the header's own "Change number" toggle, is exactly the
  duplication the two affordances' own labels already guard against. The PRIMARY line's own button
  now IS effectively a second opener for that same form — see "Opens, never toggles" below for why that
  is fine — so this note now applies to a button that opens the form directly, not merely to the hint.

  **Opens, never toggles.** The primary SMS button (`OpenPhoneChangeFromHint` — name unchanged by
  DEC-152; the handler moved slots, not identity) sets `_phoneChangeEditing = true` unconditionally
  rather than reusing `TogglePhoneChangeEditing` directly — two independent openers sharing one toggle
  would let the *second* click close a form the *first* one just opened (header opens it, this button —
  still visible below — flips it shut). Only the header's own button keeps toggle/cancel behaviour.

  **Does not auto-expand on gate arrival, even now that SMS is primary.** Defaulting
  `_phoneChangeEditing = true` whenever the security hard gate is active was rejected before DEC-152 to
  avoid forcing a re-authenticating SMS-OTP form on everyone; DEC-152 does not revisit that call — the
  reasoning was about progressive disclosure (a form should open on an explicit click, not on arrival),
  not about which channel is primary, and that reasoning is unaffected by which button does the opening.
  The hint (now Telegram's) remains a one-click door in, not an always-open one, matching the primary
  button's own behaviour.

  **What this does not resolve, named rather than guessed at.** The escape only *works* when the
  person has a phone number the SMS OTP can prove that isn't already someone else's key. When their
  real number already keys their *other* account via the same Telegram binding, typing it here still
  refuses — correctly and *audibly* this time, with the existing `phone_number_taken` message — a real
  on-screen reason instead of a silent Telegram failure, but not a resolution of the two-account
  collision (DEC-132): the same dead end this spec's #5520-family precedents already route to support
  for a contested number. **Decided by the owner 2026-12-01 (#11910):** `phone_number_taken`'s copy points at support/merge, as
  `TelegramAccountAlreadyBound`'s and `phone_confirmed_by_another_account`'s do: «Цей номер уже належить іншому
  акаунту. Напишіть нам, і ми об’єднаємо їх.» (en: «Another account already holds this number. Write to us and we
  will merge them.»). A person signed in with Google who tries the number a guest booking already keyed has no
  self-service merge (an operator does it, DEC-137); a self-service one is a separate decision.

  Why Telegram and not an SMS code: it is the only channel that costs nothing — Telegram vouches for the
  number itself, with no OTP — and it needs a **platform** bot because every studio bot is tenant-owned
  and a person may belong to no studio (ADR-0005, DEC-101).

- **Disconnect Telegram (#5876) — the self-service escape this binding never had.** A person whose
  Telegram account is already `PlatformTelegramBinding`-ACTIVE for a DIFFERENT FlowOS account (two
  accounts belonging to the same real person is the common case; see DEC-132) had, until this, exactly
  one way out: a support conversation, the same dead end this spec's own #5520-family precedents accept
  for a contested phone number — but unlike a phone conflict, there is no ownership ambiguity here: only
  the account that already HOLDS the binding can reach this control, because reaching it at all requires
  signing into that account. A single line, `.sec-phone-verify` (the same class the unconfirmed states
  above use), renders whenever `IPlatformTelegramVerificationClient.HasActiveBindingAsync` is true:
  **"Telegram is linked to this account."** plus a `.sec-edit.sec-edit--danger` action, **"Disconnect
  Telegram"**, that calls `DisconnectAsync` and revokes the binding in place — no navigation, no query-
  string round trip, the same in-circuit shape `StartPhoneVerificationAsync` above already uses for the
  Issue half of this same lifecycle.

  **Renders on its OWN condition, independent of `PhoneConfirmedWithNumber` above.** DEC-126 ruling 2
  changes the account's key phone by SMS OTP and *deliberately* never rebinds or revokes
  `PlatformTelegramBinding` — so a stale platform binding can stand ACTIVE while the number Telegram
  once vouched for is no longer the one on screen. Folding this into either the confirmed or unconfirmed
  branch above would hide the action exactly when the two facts disagree, which is precisely when
  disconnecting the stale binding matters most.

  **No confirm step, unlike `NotificationsSettingsBody`'s two-step Disconnect for the tenant-scoped
  binding.** This component's own precedent for a destructive action is Google/Facebook **Unlink** and
  **PasskeyRemove** — a single click, `.sec-edit.sec-edit--danger` — not a second, confirming click. Two
  facts make single-click safe here: `PlatformTelegramBinding.Revoke` is unconditional and idempotent
  (no aggregate state refuses it), and losing this binding does not remove a way into the account — it
  degrades the phone-door sign-in's Telegram delivery leg to its existing SMS fallback (DEC-122 ruling
  6), the same graceful-degradation guarantee that flow already gives an unconfigured bot.

  **No `last_credential`-style guard, and that is a deliberate difference from Unlink above, not an
  oversight.** Google/Facebook Unlink guards against removing the account's only ASP.NET Identity login
  provider. `PlatformTelegramBinding` is not an Identity login provider at all — it is the mechanism that
  VERIFIES the phone number, not a sign-in credential of its own — so the question Unlink's guard asks
  ("would this leave the account with no way in?") does not apply to it the same way, and does not gate
  this action.

- **Email address** (FlowOS#5015) — the account's own address, and the **second** row in this section that
  is native-POST rather than instant-apply (see *Personal info vs Password* below, which is no longer a
  one-member exception). Rendered as a `<form method="post" action="/account/change-email">` holding a
  `<FlowLineField Name="Email" Type="email">` pre-filled with the current address and a
  `.sec-edit` submit — the same shape the Password block below already uses inside this component.

  **Header-row trigger + progressive disclosure (FlowOS#5378).** The field and its `.sec-email-head`
  wrapper hold a `.sec-edit.sec-email-toggle` button (label «Змінити»/«Скасувати», `ToggleEmailEditing`)
  beside the FlowLineField, at the SAME row as the field rather than trailing the form. Clicking it flips
  `_emailEditing` and reveals the password-confirm step + `.sec-email-submit` («Підтвердити») below;
  collapsed by default. **Why:** the password/submit step used to render directly under the *password*
  field with only the resend note between it and Email, so «Змінити пошту» read as the password field's
  own button rather than Email's — proximity is what a person reads as ownership, and the button visually
  belonged to the wrong control (owner's own live screenshot, #5378). The confirm/resend note (below)
  moved to sit directly under the header row for the same reason, ahead of the now-collapsed password
  step — see `ShowResendConfirmation` in *Resend confirmation* below, which now also gates the hidden
  `resend-confirmation` `<form>` itself (previously unconditional) so a confirmed account never carries a
  live resend endpoint in its markup at all.

  **The row asks for the current password when the account has one — this protects the RESERVE
  authenticator, not the login identifier (FlowOS#5154, ratified by the owner 2026-09-06, replacing the
  reasoning below in full).** The original justification — that this write moves the **login
  identifier**, because `UserName` followed `Email` — no longer holds ANY form here: since FlowOS#5135
  the account key is the phone, `UserName` carries it, and `Email` is a contact field that does not move
  the key. That old reasoning is retired, not merely superseded; it must not be read as still-true
  background for the gate below.

  The gate's actual justification is DEC-120: a reserve authenticator — **email + password** — is what
  gets a person back into the account when the phone itself (not just the Telegram binding) is lost, and
  it is the only way back in that case. Taking over the email on a session an attacker merely holds would
  hand the attacker that reserve path — not the account's key, but still its one fallback — which is
  worth a password precisely when the account actually has one to check. **This is FlowOS#5154's chosen
  option (в): the gate is conditional on the reserve being real** — not (а) unconditional, and not (б)
  universal because email is always a fallback. (б) was the initial recommendation, but stopped being
  coherent once DEC-120 (2026-09-06) made the reserve authenticator explicitly **optional**: a
  Telegram-only account can have no email at all, and a gate protecting a reserve that does not exist
  would guard an empty room.

  An account with **no** password is asked for none — the same split `HandleChangePassword` makes between
  `ChangePasswordAsync` and `AddPasswordAsync`. Under (в) this is not a special case carved out of a
  universal rule; it is the ordinary case where there is nothing to protect: no password means the
  email+password reserve was never configured, so there is no reserve path for a takeover to inherit. A
  social-signup or Telegram-only account has nothing to prove, and demanding a password would lock them
  out of their own address permanently — the exact shape of defect FlowOS#5015 fixed and FlowOS#5154 was
  careful not to reintroduce.

  > **REVERSED 2026-10-23 (owner, #8377).** An account with **no** password now cannot change its address at all: the
  > endpoint answers `error=email_password_required` and writes nothing. The reasoning above held that there was no
  > reserve for a takeover to inherit; the owner's ruling is that a borrowed session must not be able to move the address
  > — the reserve authenticator (DEC-120) — whatever is configured, and that **the server holds the rule, not the sheet**
  > (a field hidden by the interface is not a defence). Such an account sets a password first (the link row in the e-mail
  > sheet, «Задати пароль ›»), or — when it exists, #8379 — confirms by a code from Telegram. The cost is stated: until
  > then a Google-only or Telegram-only account has no way to change its address. Guarded by
  > `ChangeEmailEndpointTests.ChangingEmail_OnAnAccountWithNoPassword_IsRefused_AndChangesNothing`.

  **Consistent with #5138's own boundary, stated as one rule covering both sides:** a reserve
  authenticator may never touch the key (#5138 — the phone/Telegram binding is untouchable through any
  reserve-authenticator flow), and a reserve authenticator is protected only while it is actually
  configured as one (#5154 — this gate). Neither side borrows the other's justification: the key is
  protected because it is the key, the reserve is protected only when it exists.

  Three things then happen on one successful write, and none of them is optional:

  - **`UserName` does NOT move with `Email` (FlowOS#5135 — reversed).** It used to, and had to, while
    `FlowOSUser.CreatePlatformUser` set `UserName = email` at registration. Since DEC-116/DEC-117 the
    **account key is the phone**, and `UserName` carries it — so moving the address into it would destroy
    the key and leave the person unable to sign in by either, which is the very failure the old rule
    existed to prevent, produced by the old rule. `HandleLogin` is unchanged and needed no change:
    `PasswordSignInAsync` resolves by user name (`FindByNameAsync`), and now resolves a phone.

    The re-authentication above stays regardless, for the reserve-authenticator reason stated above — not
    because the address still moves a login identifier, which it no longer does.
  - **`EmailConfirmed` clears**, because `UserManager.SetEmailAsync` clears it — the same clear-on-edit
    the phone row inherits from `SetPhoneNumberAsync` (#4788), and for the same reason: an address the
    person merely typed has not been proven. Per #4787 this drops them back behind the booking/enrollment
    gate until the new address is confirmed, **by design** — the alternative is a typed address inheriting
    the verified standing of the one it replaced.
  - **A fresh confirmation letter is sent to the NEW address** via `IEmailConfirmationMailer`, on the same
    `GenerateEmailConfirmationTokenAsync` path registration uses. A failed or unconfigured send does not
    fail the change (the address is already written and the account is real), mirroring
    `HandleRegister` — it logs at Error, exactly as `EmailConfirmationMailer` already does.

  **Duplicate addresses ARE an explicit check now (FlowOS#5135 — reversed).** They used to be Identity's
  own refusal, via `RequireUniqueEmail = true`. That flag is off, and not as a relaxation: with it on,
  Identity's `UserValidator` validates the email whenever the flag is set and rejects an empty one, so an
  **optional** email — which DEC-116/DEC-117 requires, the phone being the key — could not exist while it
  was true.

  So Identity no longer raises `DuplicateEmail` at all. Uniqueness moved to a **filtered unique index** on
  `NormalizedEmail` (`PlatformDbContext`), which two accounts without an address do not collide in, and
  `HandleChangeEmail` asks `FindByEmailAsync` before writing. Without that ask the write would reach the
  index and surface as a `DbUpdateException` — a 500 where the person should read «Ця пошта вже зайнята».
  `ClassifyEmailFailure` still nets `DuplicateUserName` to `email_taken` as a backstop.

- **Resend confirmation** (FlowOS#5015) — a line directly UNDER the email header row (FlowOS#5378 moved it
  ahead of the now-collapsed password/submit step so it stays adjacent to the field it's a fact about,
  rather than trailing after the whole form), the same shape as the phone's verification note above it
  (#4823) and for the same reason. Gated by `ShowResendConfirmation` (`!string.IsNullOrWhiteSpace(_email)
  && !_emailConfirmed`) — a confirmed address shows a small `.ctxbadge` reading «Підтверджено» beside the
  field's own label in `.sec-email-head` instead (#5600 — previously a quiet full-row confirmation line;
  see the phone row's own note above for the reasoning, shared verbatim). **The
  predicate now also gates the hidden `resend-confirmation` `<form>` itself** (FlowOS#5378 — it used to
  render unconditionally alongside the note; the two could not previously drift apart in practice since
  they shared one `@if`, but hoisting the hidden form outside `<form class="sec-email">` — to avoid an
  illegal nested `<form>` once the note moved inside the change-email form — split them into two
  call sites, so both now read the same computed property rather than duplicating the raw condition).
  The action is a native POST to `/account/resend-confirmation` — no payload at all, since the address is
  the signed-in account's own; the button reaches it via an explicit `form="resend-confirmation"`
  attribute rather than ambient nesting (a `<form>` cannot itself nest inside another, but a button can
  still explicitly own one that isn't its DOM ancestor).

  **It is authenticated, and that is a design decision rather than a convenience.** An anonymous resend
  endpoint necessarily takes an address as input, which makes it both an account-enumeration oracle and a
  way to send mail to a stranger from FlowOS's domain. Registration signs the person in immediately
  (`HandleRegister` → `SignInAsync`), so the ordinary path — registered, letter arrived, link expired —
  is already authenticated in that browser. See the verify-email page spec for what the anonymous case
  gets instead.

- `_phoneNumber`/`_email` are read in `OnInitializedAsync` and pre-fill their fields.
- The `StatusMessage` banner is reserved for codes that cross an HTTP round trip (link/unlink, password,
  email, phone) and need a query string to carry the result — an instant-apply row (none remain in this
  component since #5323) would use a group-level inline message instead, the
  `PersonalInfoSettingsBody`/`StudioSettingsBody` convention.

### Email vs Password — why both stayed native-POST (#4718, extended #5015)

- **Password is different: a successful change bumps the Identity `SecurityStamp`**, and
  `AccountEndpoints.HandleChangePassword` calls `SignInManager.RefreshSignInAsync(user)` immediately
  after, specifically to keep *this* session's auth cookie valid (the stamp bump invalidates every other
  session's cookie — refreshing this one is what stops the person who just secured their account from
  being signed out of it). Re-issuing a cookie is an HTTP-response-level `Set-Cookie` write, which a
  Blazor Server circuit cannot reliably perform once past the initial connection handshake. Native POST
  stays for Password because of this concrete constraint, not because "it was always the pattern."
- **Email is the second member of Password's carve-out, not a third pattern** (#5015). `UserManager.SetEmailAsync`
  bumps the `SecurityStamp` through Identity's own `UpdateSecurityStampInternal`, exactly as
  `ChangePasswordAsync` does — so the same `SignInManager.RefreshSignInAsync(user)` is required
  immediately after, and for the same reason: without it the person who just corrected their address is
  signed out of the session they corrected it from. That refresh is an HTTP-response-level `Set-Cookie`
  write, which a Blazor Server circuit cannot reliably perform past the handshake. **The test for this
  carve-out is "does the write bump the security stamp", not "does it feel important"** — email and
  password do; `PersonalInfoSettingsBody`'s instant-apply rows do not. Anything added to either component
  later gets asked the same question rather than inheriting either answer.
- Deliberately **not** propagated to `CRM.Client` (the studio's own record of the person): per DEC-032
  anti-capture, a client's studio-facing name/phone is never set unilaterally by the platform identity —
  it stays the studio's own editable copy.

**The password row's `AddPasswordAsync` branch 400'd unconditionally until #5138** — found verifying
that task's own, separate "secure your account" screen, which posts to this same endpoint. The row
correctly omits the `CurrentPassword` `FlowLineField` when `_hasPassword` is false (there is nothing to
type into it — see the split above), but `ChangePasswordRequest`'s Blazor form-data binder requires
that key present in the POST body regardless of C#-level nullability or a default value; omitting the
field entirely threw `BadHttpRequestException: Missing required value for constructor parameter
'CurrentPassword'` before `HandleChangePassword` ever ran. Fixed by rendering a hidden, always-empty
`CurrentPassword` field in that branch instead of nothing — the row's visible behaviour is unchanged,
only the request the browser was actually sending.

| param | code | meaning |
|---|---|---|
| `ok` | `phone_number_changed` | account-key phone changed via SMS OTP (#5408/DEC-126) |
| `error` | `phone_number_required` | blank submit (send step) |
| `error` | `phone_number_invalid` | failed `AccountPhoneKey.TryCreate` (send step) |
| `error` | `phone_number_unchanged` | submitted the number that already keys the account |
| `error` | `phone_number_taken` | another account already holds the new number (confirm step) |
| `error` | `phone_number_change_failed` | the write failed for a reason other than a taken number |
| `error` | `phone_password_incorrect` | re-authentication failed at the send step |
| `error` | `phone_change_session_expired` | confirm reached with no/mismatched pending cookie |
| `error` | `otp_code_required` \| `otp_incorrect` \| `otp_expired` \| `otp_already_used` \| `otp_attempts_exceeded` \| `otp_not_found` \| `otp_unavailable` \| `otp_send_failed` | the OTP round trip itself — same codes `MapOtpErrorCode` already produces for the sign-in door, localized through the shared `CompletePhoneSignup.Error.Otp*` keys rather than a second translation of the same facts |

**`/account/update-phone-number` (`HandleUpdatePhoneNumber`) was deleted by #5408/DEC-126.** It had had no
caller since Phone became read-only (#5138) — the row it once served was disabled and fired no change
event — and it only ever wrote the *contact* `PhoneNumber` type (`BuildingBlocks.Domain.Contact.PhoneNumber`),
never the account-key type (`AccountPhoneKey`/`UserName`), so repurposing it for the change-phone flow
above would have mixed the two phone types. `/account/change-phone-number` + `/confirm` (documented above)
are its replacement — a different write path entirely, not a revival of this one. The display-name door
(`/account/update-display-name`, `display_name`/`display_name_required`/`display_name_too_long`/
`no_profile`) was removed the same way, earlier, in #5323.

## Passkeys (#5325)

Face ID / Touch ID / Windows Hello, listed as what DEC-116 calls them: a **reserve authenticator**. It
signs a person into an account that already exists and never mints the account key — the same standing
the provider rows below have, and the same standing the phone row above explicitly does *not*.

- **Registration lives here and on no other surface, and that is a security boundary rather than a
  placement preference.** Registering a passkey asserts «this authenticator speaks for THIS account»,
  which needs an account already proven — an anonymous door has none to point at. The sign-in door
  therefore offers passkey only as a way IN (see
  [`account/sign-in`](../../pages/account/sign-in/spec.md)), and the ceremony that *creates* a credential
  is reachable only from an authenticated session.
- **«Додати ключ доступу» is `hidden` in the markup and revealed by `passkey.js`.** Whether an authenticator
  exists is a fact only the browser holds and the server cannot ask, so this is the one control in this
  body decided client-side. Same rule as the provider rows' three honest states below (#3842), applied to
  the one question the server cannot answer — a button that cannot open anything is worse than no button.
- **No empty state (#7147).** With no passkey registered the section shows its hint and the add button
  and **nothing else** — the «Ключів доступу ще немає.» line (`SecuritySettings.PasskeysNone`,
  `.sec-passkey-empty`) is deleted, key and rule included (uk + en). The add button directly under the hint
  already says there is nothing yet; a sentence restating it is the tautology §4b rung 1 deletes.
- **Each row says whether the passkey survives the device.** A backed-up credential lives in a synced
  keychain; one that is not is gone with the phone. Nothing else on the row distinguishes two passkeys, so
  without this a person choosing which to remove is choosing blind.
- **Removing the LAST passkey is allowed**, deliberately and against the obvious instinct to protect the
  account from itself. A passkey is the reserve; the number (DEC-116) and DEC-120 recovery are what the
  account may not be left without. Refusing here would make a lost or stolen device unrevokable — the
  failure this feature owes protection *from*, not one it may cause.
- **Native POST for removal**, like Password above and for the same family of reason: it is an account
  change whose result is re-read by the redirect, with nothing to reconcile in the circuit.
- **The row's name and the OS picker's label are the account key** (the number in `UserName`), not the
  display name from «Особисті дані» — that belongs to a facet profile an account may not have yet, since
  the name gate runs after the door (#5205). What the credential picker shows has to be the thing a person
  recognises as *which account this is*.

**What this section does not decide.** Whether the product should OFFER a passkey after a first successful
sign-in — the way #5138 offers a reserve method to a fresh account — is open (#5325's own question 2) and
deliberately not built: it is a prompt in the sign-in flow, not a settings row, and belongs to whoever
takes that question.

## Status-banner codes

The one contract this component owns that lives nowhere else: `AccountEndpoints`' link/unlink handlers
redirect to `/account/settings/security?…`, and the banner is rendered from that query string
(`[SupplyParameterFromQuery]` — see the [page spec](../../pages/account/settings/security/spec.md), which
exists so the query string survives the hop). Adding a redirect code without adding it here renders **no
banner at all** — a silent success or a silent failure.

| param | code | meaning |
|---|---|---|
| `success` | `linked` · `facebook_linked` | account linked (#3349) |
| `success` | `unlinked` · `facebook_unlinked` | account unlinked |
| `error` | `link_failed` · `facebook_link_failed` | linking did not complete (#3349) |
| `error` | `link_unavailable` · `facebook_link_unavailable` | the provider is not configured on this deployment (#3842) |
| `error` | `last_credential` | refused — it is the only way in |
| `info` | `already_linked` · `facebook_already_linked` | nothing to do |
| `info` | `not_linked` · `facebook_not_linked` | nothing to unlink |
| `ok` | `password` | password changed (#2649) |
| `ok` | `email` | email changed; `EmailConfirmed` cleared and a fresh letter sent to the new address (#5015) |
| `ok` | `confirmation_sent` | confirmation letter re-sent to the current address (#5015) |
| `error` | `email_required` | blank submit (#5015) |
| `error` | `email_invalid` | Identity refused the address as malformed (#5015) |
| `error` | `email_taken` | another account already holds it — `DuplicateEmail`/`DuplicateUserName` (#5015) |
| `error` | `email_unchanged` | submitted the address it already has; nothing was written and no letter sent (#5015) |
| `error` | `password_incorrect` | re-authentication failed — asked only of an account that has a password (#5015) |
| `error` | `confirmation_send_failed` | the address was **not** changed — the send is only reported this way for a *resend*, where sending is the entire act (#5015) |

The `linked`/`link_failed` pair arrived with #3349, which is also when linking first worked: the callback
route both link handlers redirect to was mapped nowhere, so every attempt ended on a 404 and no success
code was ever needed.

## Provider rows — three honest states (#3842)

**Row layout — by the boards `SecurityFull` and `SecurityFullShareOff` (#13959).** A row has no side inset: its icon starts
where the section label starts, its key ends where a switch of «Бачать викладачі» / «Бачать простори» ends, and the words of
a switch stand under the words of the row. This replaces the 16px inset confirmed on 2026-09-16 (#5731) for the layout that
stood before the boards; since 2026-10-21 the approved board is the only visual source.

A provider row has **three** states, not two, because a provider can be absent from the deployment
entirely. Whether the provider is *available* is not a property of the user — it is whether
`AddSocialProviders` registered that scheme, which it does only when `Auth:Social:Google:ClientId` /
`Auth:Social:Facebook:AppId` is set. Resolve it the way `SignInPage` already does: ask
`IAuthenticationSchemeProvider` whether a scheme of that name exists.

| state | condition | trailing action | status badge |
|---|---|---|---|
| **linked** | the user has a login for this provider | unlink POST (`sec-edit--danger`) | `SecuritySettings.Linked` (take tone) |
| **connectable** | not linked · scheme registered | link POST (`sec-edit`) | `SecuritySettings.NotLinked` (muted tone) |
| **unavailable** | not linked · scheme **not** registered | **none** — the trailing slot is empty | `SecuritySettings.ProviderUnavailable` (muted tone) |

**The state is a badge on the title line, not a detail line (#7147).** «Google · Не привʼязано» reads as one
fact on one line, via `AssistRow.TitleAddon` (see its spec); the row is one line tall and its action button
sits on that same line. Linked is the take-toned `.ctxbadge`; the two not-linked states use the same shape
in a muted tone (`.sec-badge--muted`), so "nothing is wrong" and "this is connected" stay distinguishable
without colour alone (the words differ).

The row still renders in the unavailable state rather than disappearing. A provider that vanishes from the
list answers "is Google linked?" with silence, which reads as *no such feature* — the detail line is the
honest answer, and it is where the row-law already puts state.

Two rules the table encodes rather than leaves to inference:

- **Linked outranks unavailable.** A user who linked Google while it was configured must still be able to
  *unlink* after the credentials are pulled — unlinking removes a stored binding and never touches the
  provider, so it cannot fail for a missing scheme. Gating the whole row on configuration would strand
  that binding permanently.
- **A hidden button is not a closed door.** The rows above are what a person sees; the endpoints behind
  them are reachable by URL regardless, so `AccountEndpoints` guards the scheme itself at every
  `Results.Challenge` site and redirects with the `*_link_unavailable` codes above. #3842 was exactly this
  gap in the other direction: `SignInPage` had hidden its buttons since #988, while
  `/account/google-challenge` stayed anonymous, live, and 500-ing.

## Discrepancies / backlog

- **#7147 adds no `mockup.html` either.** The visual source for that change is the owner's sketched
  screenshot of the Security tab attached to the issue (a picture of the intended result, drawn by the
  person who rules on it); the spec's own prose above is the written canon. Drawing a second mockup from
  the sketch would be a parallel artifact that can only drift from it. Real mockup for this component is
  still open work, as below.
- **No `mockup.html` exists for this component, and DEC-152/#6511 does not create one.** Unlike
  `docs/ui/pages/account/sign-in/`, this component was never given a visual mockup — `flowos canon
  SecuritySettingsBody` reports "mockup not found" both before and after this change. Fabricating one
  now, scoped to a single copy/ordering reversal and untethered from any actual visual design pass,
  would be exactly the "invent a parallel mockup" the canon-check hard gate warns against (AGENTS.md) —
  a mockup is a picture of an intended RESULT, not a byproduct of a text edit. This spec's own prose (the
  state table, the exact copy, the CSS-shape reuse of `.sec-phone-verify`/`.sec-edit`/`.flow-muted`) is
  this component's canon artifact, as it already was before DEC-152. Creating a real mockup for this
  component remains open work, decoupled from this reversal.

## «На цьому пристрої» — the offline snapshot switch (#11319, ADR-0031, board `SecurityFullDevice`)

Between the methods list and the «Приватність» row, one block: the section label «На цьому пристрої», one row of the title «Зберігати розклад на цьому пристрої» with its state line («вимкнено» / «увімкнено») and a `FlowSwitch`, and one 13 px muted rule («Ваші заняття на найближчі 14 днів відкриваються без інтернету. Вони лежать лише на цьому пристрої, без оплат і даних інших людей, не довше 7 днів, і зникають, щойно ви виходите з облікового запису.»). It is the component `OfflineSnapshotSetting`, drawn only behind `Release.Pwa.OfflineSnapshot` and only once the actor is known; off until the person turns it on, per device and per account; turning it off deletes the snapshot on the spot. Switching on writes nothing by itself: the schedule is written on its next live load (the feed's `OfflineSnapshotWriter`). The app has the same block in the same place (#14130).

## The section in the app (#13952)

The app draws `MySecurityBody` (boards `Security`, `SecurityFull`, `SecurityFullShareOff`, `SecurityTelegramKey`): the same rows, states, «основний», rule and «Приватність ›». Two differences: a key of a row opens this section on the web, where the change is made, and «Інші пристрої» is not drawn (pressed there it would sign out the app itself). The switches are one component for both, `ContactShareRows`: in the app a switch moves at once and goes back when it is not saved, and the reason stands under its own channel.

## «Приватність» in the app (#13964)

The app draws `MyPrivacyBody` (boards `Privacy`, `PrivacyExportPreparing`, `PrivacyExportReady`, `PrivacyCorrection`, `PrivacyCorrectionEmpty`, `PrivacyCorrectionSent`): the same rows, states, confirmation and sheet. The cookie row, «Завантажити» of a ready file and «Видалити обліковий запис» open this section on the web; the copy and the correction are asked for in the app. «Назад» returns to «Безпека» when it led here.
