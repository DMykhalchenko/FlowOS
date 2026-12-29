# Meta App Review — submission pack

Trace ID: TRC-META-INTEGRATIONS-002
Related: #5374 (submission), #10243 (L1+L2), DEC-401 (review account), [`meta-integration-v2.md`](../architecture/meta-integration-v2.md) §5, [`meta-integrations-setup.md`](meta-integrations-setup.md)

What the submitter pastes into the Meta dashboard and what the videos follow. **It holds no credentials**: the reviewer's email and password go into Meta's field by the owner, never here. Rewritten 2026-12-29 from the code of that day and Meta's documentation (links in §9). The interface language of the videos is English: set it in Settings → Language.

## 0. Publish first, review after (owner, 2026-12-29)

**The order.** The owner publishes FlowOS Messaging without becoming a Tech Provider, then §0.1 is run. If it passes, Messenger needs no review and leaves round 1. If it fails, §1 and the rounds below apply to `pages_messaging` too.

**Why.** Meta's Messenger overview says App Review is «not required if you only send and receive messages for your own Facebook Page», and FlowOS notifications go only from the FlowOS Page. The dialog «Become a Tech Provider» (read 2026-12-29, closed without confirming) says that the decision **cannot be reversed** and that such an app needs App Review **before** it is published: the upgrade would close this route. The same overview also says that Standard Access limits data to people with a role on the app or the Page, so only the check settles it.

### 0.1 The check, on prod, after «Publish»

Needs: a teacher of an ordinary studio, a phone, and a Facebook account that has **no role** in the app, the Page or the business portfolio.

1. If this Facebook account is connected to another FlowOS account, disconnect it there first.
2. On the phone: Settings → Notifications → Messengers → Facebook → «Connect» → «Open Facebook», send any message, return, «Refresh». «Connected» proves that the webhook receives messages of a person without a role.
3. Within 24 hours somebody books a class of this teacher. The message «New booking for …» in Messenger proves that sending works too. Cancel the booking after.
4. Passed only if both 2 and 3 hold. Write the date and the result here.

If 2 fails, check first that the link was opened on a phone (§8), then read it as a refusal of access.

### 0.2 Two rounds of review

Meta approves a permission when the video shows the benefit a person gets from it.

| Permission | App | What it does in FlowOS today | Round |
|---|---|---|---|
| `public_profile`, `email` | FlowOS (Login) | sign-in with Facebook | the dashboard shows this app «In development» (2026-12-29); not part of these rounds, to be checked apart |
| `instagram_business_basic` | FlowOS Messaging-IG | a teacher's Instagram handle is shown as confirmed | **1** |
| `pages_messaging` | FlowOS Messaging | a teacher receives FlowOS notifications in Messenger | none if §0.1 passes, else **1** |
| `pages_show_list`, `pages_manage_metadata` | FlowOS Messaging | what `pages_messaging` depends on in Meta's permission reference; used for the FlowOS Page only | **1**, if the form asks for them |
| `business_management` | FlowOS Messaging | a studio connects a Page owned by a portfolio | **2** |
| `instagram_basic` | FlowOS Messaging | the @handle linked to the studio's Page | **2** |
| `instagram_business_manage_messages`, `HUMAN_AGENT`, `leads_retrieval`, `instagram_business_content_publish` | — | not built | **no** |

**Why the studio's Page waits.** A connected studio Page changes nothing for anybody yet: messages written to it do not reach FlowOS (the app never subscribes that Page), and no screen lets a client link to it. A reviewer would see a connection with no result, which is a usual reason for a refusal. It goes in round 2 together with the messages of the Page in the FlowOS inbox (L3).

The Login configuration «Space connect (L2)» asks for `business_management` and `instagram_basic`. It is not shown in the videos of round 1.

## 1. Before a submission

1. **Become a Tech Provider (owner, a decision).** The dashboard of FlowOS Messaging says (read 2026-12-29): «Become a Tech Provider to submit to App Review and request access to user data and data from other businesses», and the menu has no App Review item. Meta retired the *Access Verification form* on 2026-10-09, but not this upgrade: the status «follows from you explicitly upgrading the app, or from the advanced permissions the app itself requests». The dialog says that the decision cannot be reversed and that App Review must be passed before publishing. Do not confirm it before §0.1 is run; for Instagram and the studios' Pages consider a separate app, so that Messenger does not depend on their review. Its App Review page says that identity verification (an ID and a selfie) may be asked for some Page messaging permissions.
2. **The restricted portfolio.** Business verification was approved on 2026-12-29, but the portfolio stays restricted. No page of the app opened that day named the restriction, and «Required actions» shows 0. Whether it stops the upgrade or the submission is still unknown: Meta's older page listed «no restrictions» as a condition of the retired form. If a screen of step 1 names it, stop there.
3. **One successful API call per permission within the last 30 days.** Until then the button is grey, and a call may take up to two days to be counted. §4 gives the calls. Do them first, then record. Counted on 2026-12-29: `pages_messaging` 22, `pages_manage_metadata` 7, `business_management` 7, `pages_show_list` 0, `instagram_basic` 0; the dashboard does not say for which days.
4. **Add `instagram_business_basic` to the Instagram use case.** On 2026-12-29 its row offers «Add»: the app does not hold it there, although «Connect» worked through «FlowOS Messaging-IG» in November. `instagram_manage_messages` is in the use case and not in this request: leave it out of the submission.
5. **The app is Unpublished.** «Publish» is offered and all required settings are complete. Publish it before §0.1, not after a review.

## 2. Reviewer access

The review account of November has expired (30 days). A new one, on prod, by the owner:

1. `scripts/review-account.sh create prod --email <new email> --operator <owner's admin email> --reason "Meta App Review #5374"` in flowos-ops; the runbook is `docs/runbooks/review-account.md`. `Release.Account.ReviewAccount` is on (left on by the owner on 2026-12-29 for the review).
2. Sign in as that account, open Menu → «Become a teacher», and finish the steps: §3 needs the teacher settings.
3. Hide the new teacher page: `/platform/practitioners` → «Hide from catalogue». Only the studio is withheld automatically.
4. Check signed out: `/sitemap.xml` names neither the teacher page nor the studio.
5. The email and password go into Meta's field by the owner. Do not give Meta a personal account.
6. After the review: `revoke prod`, then turn the flag off.

The account is valid for 30 days: create it in the week of the submission.

## 3. `instagram_business_basic`

**How the app uses it (paste).**

> FlowOS is a service for teachers and studios of yoga, dance and similar classes. A teacher has a public page on FlowOS. The teacher connects their own professional Instagram account, so that the page shows the real @username marked as confirmed instead of a link typed by hand. This tells students that the page belongs to the person they follow on Instagram.
>
> FlowOS reads only the account id, the username and the account type, once, when the teacher gives permission. It does not read media, followers, comments or messages, and it does not keep the access token. When the teacher disconnects Instagram, the id, the username and the account type are deleted.

**Reviewer steps (paste).**

> 1. Open https://flowos.in.ua/en and sign in with the test email and password.
> 2. Open Settings, then Teaching, then Instagram.
> 3. Press «Connect». Instagram asks to sign in and to allow access. Use any professional Instagram account (Business or Creator).
> 4. You return to FlowOS. The Instagram row shows the @username and the word «confirmed».
> 5. Open the teacher's public page. The @username is shown as confirmed.
> 6. Return to the Instagram row and press «Disconnect Instagram». The row shows «not connected», and the username is no longer on the public page.

**Video 1, one take.** Signed out → the whole FlowOS sign-in → Settings → Instagram «not connected» → «Connect» → Instagram's own sign-in and permission screen, held for 3 seconds → «confirmed» → the public page with the handle → «Disconnect Instagram» → «not connected» → the public page without it.

## 4. `pages_messaging`

**How the app uses it (paste).**

> A person who has a FlowOS account chooses to receive FlowOS notifications in Messenger. They press «Connect» in their notification settings, Messenger opens the conversation with our Facebook Page, and they send us a message. The link carries a one-time code, which connects this conversation to their FlowOS account.
>
> After that, when somebody books a class of this teacher, FlowOS sends the teacher one message: «New booking for {class} from {name}.» The teacher can prepare for the class without opening the app.
>
> We only write to people who wrote to our Page first, and only within 24 hours of their last message. We use the standard RESPONSE message type and no message tags. We send no promotional messages. The person can disconnect Messenger in the same settings at any time; we then delete the Messenger id, the name and the language.

**Reviewer steps (paste).**

> 1. Open https://flowos.in.ua/en on a phone and sign in with the test email and password.
> 2. Open Settings, then Notifications, then Messengers. In the Facebook row press «Connect», then «Open Facebook».
> 3. Messenger opens the conversation with our Page. Send any message. Use a Facebook account that is not an administrator of the Page.
> 4. Return to FlowOS and press «Refresh». The Facebook row shows «connected».
> 5. A notification is sent when a student books a class of the connected teacher. The test studio is closed to the public, so please see this step in the video: the booking is made in a second browser, and the message arrives in Messenger.
> 6. Press «Disconnect», then «Yes, disconnect». The row returns to its first state.

**Video 2.** On a phone, from signed out: the whole sign-in → Settings → Notifications → Facebook «Connect» → «Open Facebook» → the message is sent in Messenger → «Refresh» → «connected». Then the booking of a class of that teacher in a second browser → the message in Messenger, held for 3 seconds → «Disconnect» → «Yes, disconnect».

What the clip needs:
- a teacher of an **ordinary** studio, because nobody can book in the review account's studio;
- a Facebook account with a role in the app (Tester) that is not an administrator of the Page;
- a phone: in a desktop browser the link loses its code (§8);
- the booking within 24 hours of the message.

The Page does not answer in the conversation. Say so in a caption, so that the reviewer does not wait for a reply.

**Calls that count for §1.3 (owner, Graph API Explorer, app «FlowOS Messaging»; never show the token in a video).**
- `pages_messaging`: the delivered notification of the clip is such a call.
- `pages_show_list`: `GET /me/accounts`.
- `pages_manage_metadata`: `GET /{page-id}/subscribed_apps`.
- `instagram_business_basic`: one «Connect» of §3 is such a call.

## 5. Round 2: the studio's Page (texts are drafts)

File when messages to a studio's Page arrive in FlowOS.

**`pages_show_list`.** A studio administrator connects the studio's Facebook Page. FlowOS lists the Pages this person manages, so that they choose one, and stores the id and the name of the chosen Page.

**`business_management`.** Many studios keep their Page in a business portfolio. Without this permission such a Page is missing from the list, and the studio cannot connect it. It is requested only to support `pages_show_list` and `pages_messaging` for these Pages. FlowOS changes nothing in the portfolio.

Screens: Settings → Integrations → «Facebook and Instagram» → «Connect» → Facebook's dialog → the name of the Page and the @handle → «Disconnect». Meta also expects the list of Pages with and without `business_management`.

## 6. Recording rules

- 1080p or more, the browser window at most 1440 px wide, no sound, English interface, a short English caption at each step.
- Every video starts signed out and shows the whole sign-in and Meta's permission screen.
- Each requested permission is seen in use. A permission that no video shows is a refusal.
- No tokens, no email of a real client, no other client's name in a frame.

## 7. Dashboard and checklist

Both apps (FlowOS Messaging, FlowOS Messaging-IG):

| Field | Value |
|---|---|
| Privacy policy | `https://flowos.in.ua/en/privacy` |
| Terms | `https://flowos.in.ua/terms` |
| User data deletion | «Data deletion instructions URL»: `https://flowos.in.ua/en/privacy`. **Not** the callback: `/account/facebook-data-deletion` and `/account/facebook-deauthorize` check the signature of the Login app only |
| App icon | 1024×1024, without Meta's logos |
| Category, contact email | filled in; the mailbox is read |

- [ ] §0.1: the app is published without the upgrade and the check is run; the result is written there.
- [ ] §1.1, §1.2: the app is upgraded, and the dashboard lets the permission be requested despite the restriction.
- [ ] §1.4: `instagram_business_basic` is added to the use case.
- [ ] Privacy policy v8 and the release with the 24-hour rule (#13767) are on prod.
- [ ] §4: one call per permission, then up to two days.
- [ ] Review account created, teacher role added, page hidden (§2).
- [ ] Video 1 and video 2.
- [ ] Texts of §3 and §4 pasted; nothing names a permission that is not requested.
- [ ] Data handling questions answered by the owner. Facts for them: the data is kept on FlowOS's own server; deletion happens on disconnect and on account deletion ([`data-retention.md`](../architecture/data-retention.md)); the other recipients are those named in the privacy policy.
- [ ] After the answer: `revoke prod` and `Release.Account.ReviewAccount` off.

## 8. Measured on prod, 2026-11-13

Screenshots: issue #5374, comment «Screenshots» (private store).

- The Facebook dialog URL carries `scope=pages_show_list,pages_messaging,business_management` and **no `config_id`**: prod runs the scope fallback (user token), so `Meta__BusinessLoginConfigId` is not set there. The dialog offers Pages and Businesses only — **no Instagram account step**, so the Page connects without its Instagram.
- «Review access request» lists the three permissions in plain words (business, Messenger conversations, list of Pages) — the frame Meta's reviewer reads.
- The review account (`Owner` of its space, `Student`) had no Teacher role; it was added through Menu → Create → «Become a teacher» (Yoga, `/p/meta-review`, Київ). The public page `/p/meta-review` now exists.
- After the Instagram Login keys were applied on prod and the Instagram redirect URL («Set up Instagram business login») was set, §2 ran end to end with the Instagram account `flowos.in.ua` (Instagram Tester, invite accepted): Connect → Instagram consent for «FlowOS Messaging-IG» («View profile and access media», one permission) → «@flowos.in.ua · confirmed» → «Instagram · confirmed · @flowos.in.ua ✓» on `/p/meta-review` → Disconnect → «Not connected». Frames `prod-ig-1…5` on #5374.
- Meta app state seen read-only the same day: configuration «Space connect (L2)» (system-user token, Pages + Instagram accounts, `business_management`, `instagram_basic`, `pages_messaging`, `pages_show_list`); Facebook Login redirect URIs include `/connect/meta/callback` and `/connect/instagram/callback`; the app is **Unpublished** (development mode); «Instagram API with Instagram login» is marked legacy by Meta (Unified login is the recommended setup); **Become a Tech Provider** is offered on the dashboard before App Review can be submitted.
- **Teacher page visibility.** `/p/meta-review` appeared in the public `sitemap.xml` once the teacher role existed: DEC-401 withholds only the studio. The platform's catalogue hide («Сховати з каталогу» on `/platform/practitioners`) removed it from the sitemap (checked: other `/p/…` pages stayed, this one went); the direct address still opens by design. When the review account is created by script (flowos-ops#2741) and given the teacher role, that hide is a manual step.
- **Messenger binding, prod, 2026-11-13.** The webhook works: Meta's own `messages` test reached `/messenger/webhook` (signed, accepted). A real message from the Page's own administrator never produced a delivery. With a second Facebook account added as app **Tester** (the invite appears under Settings → Apps and websites → Requests of that account), the m.me link opened **from a phone** gave a referral event (`SHORTLINK/OPEN_THREAD`, code present) → result `Activated`, then the message → `MessageRecorded`, and FlowOS showed Facebook «connected». Opening the same link through messenger.com in a desktop browser gave messages without the code (`code False … Ignored`). The Messenger web client also asks the person for the end-to-end PIN. Webhook logging that made this readable: #10285, #10292.
- **Notification delivery to Messenger, prod, 2026-11-13: works.** The only Messenger template is `booking.host_notified` (the host is told of a booking; recipient: the slot's linked instructor, else the studio's Host account, and only when that person has a deliverable Messenger binding, `HostChannelReachability`). On the review account's own studio it could not be triggered: DEC-401 withholds that studio publicly, so the booking page answers «Class not available»; a test class and the instructor «meta-verification» created for it were cancelled / left (no bookings). With the owner's account of an ordinary public studio as the host: its Facebook binding was made from a phone (referral → `Activated`), a booking was made on one of its classes, the worker logged «Messenger notification dispatch cycle: 1 processed, 1 sent, 0 failed», and the message arrived from the Page «Flowos».
- **What made the first host attempts fail, in order.** (1) Only the **studio's Page connection** («Facebook та Instagram» in «Інтеграції») was made: that connects a Page, not the host as a person, so Messenger was filtered out and the host got the email only (`booking.host_notified` asks for email, Telegram and Messenger and keeps the ones that can reach the person). (2) The person's own binding (Settings → Notifications → Messengers → Facebook → Connect) was `Rejected` while the same Facebook profile (PSID) was still bound to another FlowOS account: one person cannot take another's PSID, the old binding has to be disconnected first. (3) A binding on **Instagram** is also deliverable for a host, but sending there needs `instagram_business_manage_messages`, which this submission does not request.
- Not measured: the `business_management` before/after in Graph API Explorer (the token would be visible in the frame) and the Facebook disconnect.

**Changed since (2026-12-29).** Prod has the login configuration id, the Instagram keys and the webhook token. The interface exists in English. The review account described above has expired. The Page never sent a confirming reply in the conversation, although an earlier version of this pack said so.

## 9. Sources (read 2026-12-29)

- Permissions: https://developers.facebook.com/docs/permissions
- Submission guide: https://developers.facebook.com/docs/app-review/submission-guide
- Screen recordings: https://developers.facebook.com/docs/app-review/submission-guide/screen-recordings
- Data deletion: https://developers.facebook.com/docs/development/create-an-app/app-dashboard/data-deletion-callback
- Messenger changelog (message tags): https://developers.facebook.com/docs/messenger-platform/changelog
- Access Verification retired: https://developers.facebook.com/docs/development/release/access-verification and https://developers.facebook.com/blog/post/2026/10/09/retiring-access-verification-for-tech-provider-apps
- App Review: https://developers.facebook.com/docs/app-review
- Messenger overview (own Page): https://developers.facebook.com/docs/messenger-platform/overview
- The dashboard of FlowOS Messaging, read only: Dashboard, Publish, permissions of both use cases
