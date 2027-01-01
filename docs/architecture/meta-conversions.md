# Meta conversions — a space or a teacher connects their own dataset

Trace ID: TRC-META-CONVERSIONS-001
Status: **RATIFIED — the owner's approving review of PR #13978, 2026-12-31 (DEC-456, #13976).** Built behind `Release.Integrations.AdsConversions` (off by default): layers 1–4 of §7. The Ukrainian texts of §5 and §6 are drafts and are not in force.
Related: `meta-integration-v2.md` §3 items 6 and 7 (amended by this file), DEC-304, DEC-324, DEC-331, DEC-332, ADR-0014

## 1. What it is

The person who buys the ads connects their own Meta dataset: its id and an access token made in their Events Manager. FlowOS then tells Meta, from its server, that a booking or a membership purchase followed an ad, and only when the visitor agreed. No Meta script runs on any page.

## 2. Who answers for what

| | The space owner, or the teacher with no space | FlowOS |
|---|---|---|
| Role in Law 2297-VI | володілець: sets the purpose | розпорядник: acts on the owner's instruction |
| Answers for | the decision to switch it on, the Meta account and who can open it, how the data is used in ads, requests of their visitors | asking for the permission, sending only what §3 lists, keeping the token, deleting on time, stopping at once when asked |

The privacy policy already separates the two roles (section «Хто розпоряджається вашими даними»); this adds one more case to it. FlowOS stays responsible for its own part: delegation does not move that.

## 3. Rules

1. **Owner of the connection = owner of the class or membership.** A teacher's class in a rented hall goes to the teacher's dataset, never to the hall's. No connection of that owner: nothing is sent.
2. **Asked only of a visitor who came by a Meta ad** (`fbclid` in the address) to a page of an owner with a connection switched on. Everyone else sees no question. It is one switch of the booking or the purchase form, «Повідомити Meta про цей запис» / «…про цю покупку», and nothing lies over the owner's pages (owner, 2027-01-01). Until the switch is used the click mark lives only in the memory of the open page; a visitor whose page was loaded anew on the way to the form is not asked and not counted. GA and GTM stay off these pages.
3. **The permission is per recipient, for the booking or the purchase it stands in, and the switch is off.** It counts with the press of the form's key, not before. Left off: nothing is sent and `fbclid` is not stored. Until the event is sent it can be taken back on `/privacy`.
4. **What is sent:** the event name (`Schedule` for a booking, `Purchase` for a membership), its time and a random event id, the address of the owner's public page (`/s/{slug}` or `/p/{slug}`; never the booking page, whose address carries the class id, rule 5), the ad click mark (`fbc`), the browser's user agent, and for a purchase the sum actually paid and the currency.
5. **What is never sent:** name, phone, e-mail, FlowOS ids, the class title, the discipline, the teacher, the IP address. Meta forbids events that reveal health data, and a class title can.
6. **Kept by FlowOS:** the click mark and the user agent, only after the permission, until the event is sent, at most 7 days (Meta refuses older events), then erased. A refused event is not kept for later.
7. **The token** is encrypted, never shown again, never logged. Disconnecting deletes it.
8. **The terms of §6 are accepted by the press of «Підключити».** The version, the time and the person are stored.
9. **Behind a release flag that is off by default.** The sender follows `Ga4ConversionSender` (#11962, #12756).

## 4. What it rests on

Law of Ukraine «Про захист персональних даних» No. 2297-VI, read 2026-12-31 in the consolidation of [zakon.cc](https://zakon.cc/law/document/read/2297-17), whose newest amendment is of 2022. The official site refused automated reading, and a revision of 14.06.2025 exists: **compare these articles with it before the texts are published.**

| Norm | What it asks | How it is met |
|---|---|---|
| Art. 2, 11(1) | consent: voluntary, informed, for a stated purpose | a separate switch, off by default; the booking does not depend on it |
| Art. 4(4), 4(5) | a розпорядник works under a written contract and inside its purpose and scope | §6, accepted at connection |
| Art. 6(3) | data not excessive for the purpose | rules 4 and 5 |
| Art. 7 | health data only on unambiguous consent | not sent (rule 5) |
| Art. 8(2)(11) | consent can be withdrawn | rule 3 |
| Art. 12(2) | tell the person the controller, the data, the purpose, the recipients, their rights, at collection | the line under the switch, its link «що саме», and §5 |
| Art. 29(3), 29(4) | abroad: EEA states count as adequate; elsewhere unambiguous consent to that transfer is one of the grounds | the line under the switch says the data leaves Ukraine |

Readings that the law text does not settle, so they are our decision: that a click mark and a user agent are treated as personal data (the stricter reading); that acceptance in the product is a written contract; who answers in an administrative case for a розпорядник (Art. 28 refers to other laws).

Bill 8153, which replaces this law, was being prepared for the second reading by the sources found on 2026-12-31. Re-read §5 and §6 when it is adopted.

Meta, read 2026-12-31: [Business Tools Terms](https://www.facebook.com/legal/businesstech) (whoever sends data for another must be authorised by them; no health, financial or children's data), [customer parameters](https://developers.facebook.com/docs/marketing-api/conversions-api/parameters/customer-information-parameters) (the user agent is required for a website event, the IP address is not), [click id](https://developers.facebook.com/docs/marketing-api/conversions-api/parameters/fbp-and-fbc), [best practices](https://developers.facebook.com/docs/marketing-api/conversions-api/best-practices).

**App Review (read 2026-12-31).** The owner makes the token in their own Events Manager. [Get started](https://developers.facebook.com/docs/marketing-api/conversions-api/get-started) says that this route creates an app and a system user on their side and needs no App Review and no permission request. FlowOS then calls with that token: no Meta app of FlowOS takes part in the call, so there is nothing of ours to submit for review.

**What the documentation does not settle:** [the page for platforms](https://developers.facebook.com/docs/marketing-api/conversions-api/set-up-conversions-api-as-a-platform) lists App Review, Advanced Access and a Facebook representative for a company that offers the API as a platform, does not say which onboarding option they belong to, and does not name our case. So the flag stays off in production until a real owner's token has sent a test event from staging (layer 5) and the owner has decided on this limit. `partner_agent` attributes events to a platform and is agreed with a representative; it is not sent. Neither page names a call that checks a token without sending an event.

**Expected limit:** without e-mail or phone Meta matches fewer events, and only visitors who agreed are counted. The report in Meta will show fewer bookings than FlowOS.

## 5. Draft — privacy policy, uk (en is written with the code layer)

Added to «Хто розпоряджається вашими даними»:

> - **Реклама студії чи викладача** — якщо ви прийшли з їхньої реклами у Facebook чи Instagram і дали дозвіл, платформа повідомляє Meta про ваш запис або покупку абонемента. Рішення про це ухвалює студія чи викладач, вони ж відповідають за використання цих даних. Платформа передає їх за дорученням.

Added to «Хто ще отримує дані»:

> - **Meta, для реклами студії чи викладача** — лише якщо студія чи викладач це ввімкнули, ви прийшли з їхньої реклами й увімкнули «Повідомити Meta» в записі чи покупці. Передаються: подія (запис або покупка), її час, адреса сторінки, позначка рекламного переходу, дані браузера (user-agent) і сума покупки. Не передаються: ім'я, телефон, пошта, назва заняття, IP-адреса. Meta обробляє дані за межами України, зокрема в Ірландії та США. До відправлення платформа зберігає позначку й дані браузера щонайдовше 7 днів, потім стирає. Дозвіл можна відкликати будь-коли, передане раніше залишається в Meta.

Replaced: «Платформа не продає персональні дані й не передає їх для стороннього рекламного таргетингу.»

> Платформа не продає персональні дані. Рекламним мережам вона не передає їх без вашого дозволу. Єдиний такий випадок описано вище: реклама студії чи викладача в Meta.

Clarified in «Як ви до нас потрапили», after «Вона не зберігає вашу IP-адресу, дані браузера…»:

> Виняток один: дані браузера для реклами студії чи викладача, якщо ви це дозволили.

«Що змінилося»:

> Студія чи викладач можуть просити вашого дозволу повідомити Meta про запис або покупку, якщо ви прийшли з їхньої реклами. Без дозволу нічого не передається.

**These texts go into `src/Web/FlowOS.Web/Legal/` only with the layer that ships the feature:** a changed file publishes the next version by itself, and the policy describes what the program does today. The statement «Ми не продаємо ваші дані й не передаємо їх рекламним мережам» (DEC-324 item 4, D52-X60) is corrected wherever it stands in the same change.

## 6. Draft — «Умови обробки даних» for the person who connects

> 1. Ви вирішуєте передавати Meta дані про записи й покупки людей, які прийшли з вашої реклами. Ви є володільцем цих даних, FlowOS є розпорядником і діє за вашим дорученням.
> 2. FlowOS передає лише подію, її час, адресу сторінки, позначку рекламного переходу, дані браузера й суму покупки. Мета одна: виміряти й налаштувати вашу рекламу в Meta.
> 3. FlowOS питає дозволу відвідувача перед передаванням. Без дозволу дані не передаються.
> 4. Ви підтверджуєте, що набір даних і токен належать вам або вам дозволено ними користуватися, і що ви прийняли умови бізнес-інструментів Meta.
> 5. Ви відповідаєте за використання даних у Meta, за доступ інших людей до вашого акаунта й за відповіді на запити ваших відвідувачів щодо цих даних. FlowOS допоможе з відповіддю.
> 6. FlowOS відповідає за запит дозволу, захист токена, склад переданих даних і видалення їх у строк до 7 днів.
> 7. Ви можете відключити передавання будь-коли. FlowOS одразу припиняє його й видаляє токен. Передане раніше залишається в Meta.
> 8. FlowOS може зупинити передавання, якщо воно порушує закон, ці умови або правила Meta, і повідомить вас про причину.

### The check of a token (layer 2)

Meta documents no call that checks a Conversions API token without sending an event. On connect FlowOS reads `GET /{dataset id}?fields=id` with the token in the `Authorization` header (an address is logged, a header is not) and looks only at what the answer says about the token:

| Meta's answer | What happens |
|---|---|
| success | connected |
| error code 190 or 102 | «Meta не прийняла токен», nothing is stored |
| a timeout, 5xx, 429, Meta's «try later» codes, or an answer that is not Meta's | «Meta зараз не відповідає», nothing is stored |
| any other error | connected: a token made for one dataset may be able to send events and not to read the dataset |

The last row is an assumption, not yet seen with a real token: the test event of layer 5 settles it. A replaced token stays in force until the new one is accepted.

### The sender (layer 4)

The page or the door that made the booking or the order records a waiting row, only when the visitor has allowed this recipient. The row holds the owner, the visitor's key, what was made and a random event id; the click mark and the user agent stay in the permission alone. A failure here is logged and never reaches the person who booked.

`AdsConversionSenderWorker` looks at the waiting rows once a minute. For each it reads again the connection, the permission and the booking or the purchase, so a visitor who changed their mind or an owner who disconnected stops what was not sent yet.

| What the visitor made | Event | When it counts |
|---|---|---|
| a booking, also one that is free or paid by a membership | `Schedule` | once confirmed, whether or not it is paid |
| a booking paid later | `Schedule` | at once: the seat is confirmed |
| a space's membership, by card or at the desk | `Purchase` | once the money is recorded; the sum is what was paid, discounts included |
| a space's membership given free of charge | none | |
| a teacher's gift membership | `Purchase` | once the teacher confirms the payment |
| cancelled before the sending | none | |
| a booking made by staff, a walk-in, an invitation, the embedded widget, the JSON door `/public/book/{slotId}` | none | no visitor of an ad is known there |

| Meta's answer | What happens |
|---|---|
| success | the row is erased; the permission too, unless another row of this visitor waits |
| refused (a bad token, a malformed event, no right) | the same: a refused event is not kept |
| a timeout, 5xx, 429, Meta's «try later» codes | the row waits for the next pass under the same event id, so Meta can drop a double; this owner is not asked again in the same pass |

A row older than 7 days is erased unsent. Because a sent event erases the permission (rule 6), a second purchase made later by the same visitor is not counted unless they come by an ad again. A visitor with two waiting rows keeps the permission after the first is sent; if the second is then dropped unsent, the click mark stays until the permission expires, at most 7 days.

Sending needs the public address of the host (`Account:BaseUrl`). Without it the rows wait and are erased after 7 days.

## 7. Delivery (one issue, a stack)

1. Domain and storage: the connection of a space or a teacher, the accepted terms, the encrypted token.
2. The settings sheet for a space, then for a teacher.
3. The notice, the permission, the short-lived click mark.
4. The sender on a confirmed booking and a settled membership purchase; tests of rules 1, 3, 5 and 6 and of tenant isolation.
5. The policy in uk and en, a help article, a test event on staging, the switch in the forms in place of the notice of layer 3 (`SpaceBookAdConsent`, `SpaceBookSignedInAdConsent`, `DeskSpaceBookAdConsent`, `EventBookAdConsent`, `BuyPlanAdConsent`, `TeacherBuyPlanGiftAdConsent`), and the withdrawal on `/privacy` (`LegalDocAdConsent`), one row per recipient this browser has allowed.

Boards: `IntegrationsAds`, `IntegrationsAdsError`, `IntegrationsAdsHow`, `IntegrationsAdsOn`, `IntegrationsAdsOnNew`, `IntegrationsAdsReplace`, `IntegrationsAdsTerms`, `IntegrationsAdsUnavailable`, `IntegrationsAdsDisconnect`, `TeachAds`, `SpaceBookAdConsent`, `SpaceBookSignedInAdConsent`, `DeskSpaceBookAdConsent`, `EventBookAdConsent`, `BuyPlanAdConsent`, `TeacherBuyPlanGiftAdConsent`, `LegalDocAdConsent`, `LegalDocAdConsentWithdrawn`, and the row in `IntegrationsMore`.
