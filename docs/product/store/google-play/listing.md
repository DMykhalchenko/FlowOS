# Google Play: the listing and the answers of the forms

Trace ID: N/A - native shell, DEC-438, ADR-0032

Texts to paste into Play Console and an answer for each form, with the place in the code it comes from. Facts were read again on 2027-01-02 at `6a94363331`. When the app starts to send something new, this file changes in the same PR: the data form must match the app, and the store checks it.

## Texts

The app is for people who go to classes. Teachers and studios work on the web, so the texts promise them nothing.

| Field | Limit | Українська | English |
|---|---|---|---|
| App name | 30 | FlowOS: запис на заняття | FlowOS: class booking |
| Short description | 80 | Знайдіть заняття, запишіться й пишіть викладачу. Розклад завжди під рукою. | Find a class, book it and message your teacher. Your schedule in one place. |

### Повний опис

```text
FlowOS допомагає знайти заняття, записатися й не загубити своїх викладачів і студії.

Знайти й записатися:
• каталог занять, студій і викладачів за містом і напрямом;
• сторінка студії чи викладача з розкладом і цінами;
• запис і скасування, перенесення на інший день;
• черга, якщо місць немає;
• заявка «Шукаю», якщо потрібного заняття ще немає.

Ваші заняття:
• календар: коли, де і з ким;
• нотатка до запису;
• сповіщення, якщо щось змінилося, і тихі години.

Абонементи й навчання:
• скільки занять лишилося;
• абонемент для себе або в подарунок;
• навчальні плани й ваш поступ у них;
• ваші оплати й замовлення.

Спілкування:
• повідомлення студії та викладачу;
• ваші викладачі в одному списку;
• довідка й підтримка FlowOS.

Вхід за номером телефону. Якщо ви вже користуєтеся flowos.in.ua, у застосунку той самий обліковий запис. Оплата відкривається на захищеній сторінці в браузері: дані картки в застосунку не вводяться. Реклами немає. Світла й темна тема, українська й англійська мови.

Ви викладаєте або ведете студію? Розклад, учні та оплати ведуться на flowos.in.ua.
```

### Full description

```text
FlowOS helps you find a class, book it and keep your teachers and studios close.

Find and book:
• a catalogue of classes, studios and teachers by city and discipline;
• a studio's or a teacher's page with the schedule and prices;
• booking, cancelling and moving to another day;
• a waiting list when a class is full;
• a request for a class that is not there yet.

Your classes:
• a calendar: when, where and with whom;
• a note to your booking;
• notifications when something changes, and quiet hours.

Memberships and learning:
• how many visits are left;
• a membership for yourself or as a gift;
• learning plans and your progress in them;
• your payments and orders.

Messages:
• write to a studio or a teacher;
• your teachers in one list;
• help and FlowOS support.

Sign in with your phone number. If you already use flowos.in.ua, the app has the same account. Payment opens on a secure page in the browser: card details are never typed into the app. No ads. Light and dark theme, Ukrainian and English.

Do you teach or run a studio? The schedule, students and payments are on flowos.in.ua.
```

## Settings and links

| Field | Value |
|---|---|
| Default language | Ukrainian (`uk`), plus English (`en-US`) |
| Type, category | App, Lifestyle: classes here are yoga and also violin, languages or first aid, so «Health & Fitness» would be too narrow |
| Price | Free. The store does not let a free app become a paid one later |
| Website | `https://flowos.in.ua` |
| Privacy policy | `https://flowos.in.ua/privacy` |
| Account deletion | `https://flowos.in.ua/data-deletion` |
| Contact e-mail | The owner's choice; it is public on the listing |

## Pictures

| File | Store field |
|---|---|
| [`icon-512.png`](icon-512.png) | App icon, 512×512: the web's maskable icon, since the store rounds the corners itself |
| [`feature-graphic.png`](feature-graphic.png) | Feature graphic, 1024×500, drawn from [`feature-graphic.html`](feature-graphic.html) |
| [`phone/`](phone/) | Phone screenshots, five, 1080×2103, in this order: the classes ahead, a booked class, the person's card with the privacy policy and the account deletion, the classes in the dark theme, the start screen |

The screenshots are the app's own page on a real phone (Galaxy S9, 2026-12-30), without the phone's status bar. The person, the studio and the classes are made up. The store takes 2 to 8 of them, no side longer than twice the other. The English listing may use the same five until there are its own. They are older than the catalogue, the messages and the calendar of the app: take them again from the release build, with the catalogue and a conversation among them.

## Data safety

«Collected» means the data leaves the phone. Nothing is sold and there is no ad or analytics SDK in the app. Sign-in, payment and a part of the settings (security, privacy) run on the website in the person's browser. The account made there is the app's account, so its data is declared too: the wider answer is the safe one.

| Data type | Collected | Shared | Required | Purpose | Where it comes from |
|---|---|---|---|---|---|
| Phone number | Yes | No | Required | Account management | Web sign-in, `SignInPage.razor` |
| E-mail address | Yes | No | Optional | Account management | Web account |
| Name | Yes | No | Optional | App functionality, account management | `PUT /api/me/settings/name`; also the name of a child added to a shared membership, `POST /api/me/memberships/{id}/children` |
| User IDs | Yes | No | Required | App functionality, account management | Bearer token, `FirstPartyTokenHandler.cs` |
| Approximate location | Yes | No | Optional | App functionality | Only the city a person types, `PUT /api/me/settings/city`, and the city and district of a request. The app reads no location of the phone. Google's definition gives «the city a user is in» as its example, so the wide answer is yes |
| Other in-app messages | Yes | No | Optional | App functionality | Messages to a teacher, a space and the support of FlowOS, `/api/me/conversations`, `/api/me/people`, `/api/me/spaces`, `/api/me/support`; a report names the message it is about (#14135) |
| Other user-generated content | Yes | No | Optional | App functionality | The note of a booking, a request for a class, message templates, feedback about FlowOS |
| Photos | Yes | No | Optional | App functionality, account management | The picture a person chooses for their account, `PUT /api/me/settings/photo`; the same page removes it. The app reads no other picture of the phone |
| Purchase history | Yes | No | Optional | App functionality | `/api/me/payments`, `/api/me/orders`, `/api/me/memberships` |
| App interactions | Yes | No | Optional | App functionality | Bookings, moves and cancellations, the waiting list, followed teachers, steps of a learning plan, the answers after a class, what has been read |
| In-app search history | Yes | No | Optional | App functionality | The words typed in the search of the menu and of a conversation go to the platform for the answer, `POST /api/me/menu/search` |
| Device or other IDs | Yes | No | Required | App functionality, security | Random install id (`ShellDeviceId.cs`), push token (`HttpShellPushTokens.cs`), and the installation id the Firebase library makes for itself |

Not collected: the location of the phone, contacts, files, the phone's calendar, audio, card details, health and fitness data, crash logs, diagnostics.

«Shared: no» for a teacher or a space that sees a name, a message or a booking: the person sends it to them, and Google does not count what a person knowingly sends as sharing.

| Question | Answer |
|---|---|
| Is data encrypted in transit? | Yes. A release build talks only over https (`MainApplication.cs`) |
| Can people ask for deletion? | Yes, `/data-deletion`. Sending the request needs a sign-in |
| Can an account be made in the app? | Yes, by the web sign-in the app opens |
| Independent security review? | No |

What the Firebase library sends by itself, by [Firebase's disclosure page](https://firebase.google.com/docs/android/play-data-disclosure) read on 2026-12-30: its installation id, the app version, and a technical string with the device metadata, the install source and the library versions, which Firebase says it does not link to a person or a device. It goes over https and only to those who help Google run Firebase, so the answer to «shared» is no. The page has no date and names no way to switch this off: read it again when the library is updated.

## App access

The reviewer needs an account that signs in without an SMS. Give them a student account of a demo studio with a password, one booked class, one open class and one conversation. The password goes only into the form.

```text
Tap "Sign in". The browser opens. Tap "Other ways to sign in", then "E-mail", and enter the e-mail and password below. The app opens by itself and shows the upcoming classes. "Pay" opens a payment page in the browser; the reviewer does not need to pay. Security and privacy settings open the website.
```

## Other forms

| Form | Answer | Why |
|---|---|---|
| Ads | No | No ad library, no `AD_ID` permission in the merged manifest |
| Advertising ID | Not used | Same |
| Target audience | 18 and over | Accounts are for adults (privacy policy v9, «Дані дітей»). A child has no account and does not use the app: a parent adds the child's name to a family membership on the website and books for them |
| Content rating: category | All other app types | Not a game, not a social network. If the form offers a category for apps people talk in, read its text first: the app has messages |
| Content rating: violence, sex, language, drugs, gambling | No | None in the app |
| Content rating: people interact or share content | Yes | People write to teachers and spaces, and a request for a class is seen by teachers. There is no public chat and there are no public reviews. Inside a conversation a message or a person can be reported to FlowOS Support, and a person or a space can be blocked (#14135). What may not be sent: the terms, «Повідомлення» |
| Content rating: shares location | No | No location permission. A person types a city themselves; the app never shows where they are |
| Content rating: digital purchases | No | Classes, memberships and a studio's goods are paid for, on a payment page in the browser. See «Payments» below for online classes |
| Health apps | No health features | A class schedule. No health data, no Health Connect |
| Financial features | None | The app takes no payment |
| Government app, news app | No | |
| Trader status (EU) | The trader status applies to this app | The developer account is declared and confirmed as a trader (2027-01-02); Google asks per app in «App content» whether the status covers it |

## To settle before the forms are sent

Google's pages named here were read on 2027-01-02. The internal test does not wait for these points; the closed test and production do.

**1. Blocking and reporting in messages.** The app now has direct messages. [Google's rule on user content](https://support.google.com/googleplay/android-developer/answer/9876937) asks an app with them for a way to block a person and to report content inside the app, and for terms accepted before writing. FlowOS has neither a block nor a report of a person or a message, on the web or in the app. Tracked in #14135.

**2. Payments for online classes.** [Google's payment rule](https://support.google.com/googleplay/android-developer/answer/9858738) keeps its own billing away from goods and services received in person, so classes in a hall, their memberships and a studio's goods may be paid for on our page. [Its explanations](https://support.google.com/googleplay/android-developer/answer/10281818) also allow a live lesson between two people without a recording. They say nothing that frees a live online class for a **group**, or a membership that covers one: Google may ask for its own billing there. The simplest safe choice for the first version is that the app books such a class and does not open its payment. The owner decides.

**3. The privacy policy and the terms.** Settled in the texts: version 13 of the policy names messages, the photo, the city and the rest of what the app sends, and version 6 of the terms has the section «Повідомлення» with what may not be sent. The next versions add that support reads a reported message, and name the two keys of a conversation (#14135). They must be live on production before the forms are sent, because the store opens both pages. The sign-in page says that going on accepts them, so they are accepted before the first message.

**4. The reviewer's account.** The reviewer signs in on the live site, so the demo studio, its classes, the conversation and the account must exist there. Creating them is the owner's step, done through the product.
