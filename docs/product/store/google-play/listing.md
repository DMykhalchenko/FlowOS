# Google Play: the listing and the answers of the forms

Trace ID: N/A - native shell, DEC-438, ADR-0032

Texts to paste into Play Console and an answer for each form, with the place in the code it comes from. Facts were read on 2026-12-30 at `2d600874f3`. When the app starts to send something new, this file changes in the same PR: the data form must match the app, and the store checks it.

## Texts

The app is for people who go to classes. Teachers and studios work on the web, so the texts promise them nothing.

| Field | Limit | Українська | English |
|---|---|---|---|
| App name | 30 | FlowOS: запис на заняття | FlowOS: class booking |
| Short description | 80 | Ваші найближчі заняття, запис і скасування. Усе в одному місці. | Your upcoming classes, booking and cancelling, all in one place. |

### Повний опис

```text
FlowOS показує ваші заняття у студіях і викладачів, до яких ви ходите.

Що є в застосунку:
• найближчі заняття: коли, де і з ким;
• запис на заняття і скасування запису;
• адреса, ціна і скільки занять лишилося в абонементі;
• події: що змінилося у ваших заняттях і записах;
• світла і темна тема, українська й англійська мови.

Вхід за номером телефону. Якщо ви вже користуєтеся flowos.in.ua, у застосунку той самий обліковий запис.

Оплата й налаштування облікового запису відкриваються на сайті FlowOS. Застосунок не показує реклами.

Ви викладаєте або ведете студію? Розклад, учні та оплати ведуться на flowos.in.ua.
```

### Full description

```text
FlowOS shows your classes with the studios and teachers you go to.

In the app:
• upcoming classes: when, where and with whom;
• booking a class and cancelling a booking;
• the address, the price and the visits left on your membership;
• events: what has changed in your classes and bookings;
• light and dark theme, Ukrainian and English.

Sign in with your phone number. If you already use flowos.in.ua, the app has the same account.

Payments and account settings open on the FlowOS website. The app shows no ads.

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

The screenshots are the app's own page on a real phone (Galaxy S9, 2026-12-30), without the phone's status bar. The person, the studio and the classes are made up. The store takes 2 to 8 of them, no side longer than twice the other. The English listing may use the same five until there are its own.

## Data safety

«Collected» means the data leaves the phone. Nothing is sold and there is no ad or analytics SDK in the app. Sign-in, payment and settings run on the website in the person's browser. The account made there is the app's account, so its data is declared too: the wider answer is the safe one.

| Data type | Collected | Shared | Required | Purpose | Where it comes from |
|---|---|---|---|---|---|
| Phone number | Yes | No | Required | Account management | Web sign-in, `SignInPage.razor` |
| E-mail address, name | Yes | No | Optional | Account management | Web account |
| User IDs | Yes | No | Required | App functionality, account management | Bearer token, `FirstPartyTokenHandler.cs` |
| Device or other IDs | Yes | No | Required | App functionality, security | Random install id (`ShellDeviceId.cs`), push token (`HttpShellPushTokens.cs`), and the installation id the Firebase library makes for itself |
| App activity, other actions | Yes | No | Optional | App functionality | Bookings and cancellations, `HttpEventDetailClient.cs` |
| Other in-app messages | Yes | No | Optional | App functionality | Conversations with teachers, spaces and FlowOS Support, `HttpConversationsClient.cs`; a report carries the message it is about (#14135) |
| Purchase history | Yes | No | Optional | App functionality | Payments made on the site, shown as the state of a booking |

Not collected: location, contacts, photos, files, e-mail and SMS, calendar, audio, card details, health data, crash logs, diagnostics.

| Question | Answer |
|---|---|
| Is data encrypted in transit? | Yes. A release build talks only over https (`MainApplication.cs`) |
| Can people ask for deletion? | Yes, `/data-deletion`. Sending the request needs a sign-in |
| Can an account be made in the app? | Yes, by the web sign-in the app opens |
| Independent security review? | No |

What the Firebase library sends by itself, by [Firebase's disclosure page](https://firebase.google.com/docs/android/play-data-disclosure) read on 2026-12-30: its installation id, the app version, and a technical string with the device metadata, the install source and the library versions, which Firebase says it does not link to a person or a device. It goes over https and only to those who help Google run Firebase, so the answer to «shared» is no. The page has no date and names no way to switch this off: read it again when the library is updated.

## App access

The reviewer needs an account that signs in without an SMS. Give them a student account of a demo studio with a password, one booked class and one open class. The password goes only into the form.

```text
Tap "Sign in". The browser opens. Tap "Other ways to sign in", then "E-mail", and enter the e-mail and password below. The app opens by itself and shows the upcoming classes. "Pay" and account settings open the website in the browser.
```

## Other forms

| Form | Answer | Why |
|---|---|---|
| Ads | No | No ad library, no `AD_ID` permission in the merged manifest |
| Advertising ID | Not used | Same |
| Target audience | 18 and over | Accounts are for adults (privacy policy v9, «Дані дітей»). A child has no account and does not use the app: a parent adds the child's name to a family membership on the website and books for them |
| Content rating: category | All other app types | Not a game, not a social network: messages serve classes |
| Content rating: violence, sex, language, drugs, gambling | No | None in the app |
| Content rating: people interact or share content | Yes | People write to each other in «Повідомлення». A message or a person can be reported to FlowOS Support, and a person or a space can be blocked, inside the conversation (#14135). Nobody writes to a stranger: a conversation needs a shared class, membership or request |
| Content rating: shares location | No | No location permission |
| Content rating: digital purchases | No | Only classes are paid for, on the website |
| Health apps | No health features | A class schedule. No health data, no Health Connect |
| Financial features | None | The app takes no payment |
| Government app, news app | No | |

## To settle before the forms are sent

The privacy policy does not mention the app yet: the install id, the phone model sent at sign-in, the push token and Firebase as the service that delivers push. It also names e-mail as the sign-in name, while the main way in is by phone. The store compares the policy with the data form, so the text needs the owner's yes and a new version first.

The reviewer signs in on the live site, so the demo studio, its two classes and the account must exist there. Creating them is the owner's step, done through the product.
