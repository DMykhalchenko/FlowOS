# Meta App Review — verification pack (scopes, scenarios, screenshots)

Trace ID: TRC-META-INTEGRATIONS-002
Related: #5374 (submission), #10243 (L1+L2), #10222 / DEC-401 (review account), flowos-ops#2735 (the account script), [`meta-integration-v2.md`](../architecture/meta-integration-v2.md) §5, [`meta-integrations-setup.md`](meta-integrations-setup.md)

One App Review submission covers L1 + L2 (§5 of the v2 doc). This file is what the submitter pastes into the Meta dashboard and what the screencast follows. **It holds no credentials**: the reviewer's email and password go into Meta's «Test credentials» field by the owner, never here.

## 0. What is requested, and what is deliberately not

| Permission / feature | App (prod) | Built by | Requested now |
|---|---|---|---|
| `public_profile`, `email` | flowos.in.ua (Login) | sign-in with Facebook (DEC-116/121) | already live; Data Use Checkup closed (#4316) |
| `instagram_business_basic` | Instagram API with Instagram Login | L1, `/connect/instagram/*` | **yes** |
| `pages_show_list` | FlowOS Messaging | L2, `/connect/meta/*` | **yes** |
| `business_management` | FlowOS Messaging | L2 | **yes** — hardest to pass; fallback is Meta Business Extension (v2 §3.4) |
| `pages_messaging` | FlowOS Messaging | person binding + 24 h delivery (DEC-167) | **yes** (#5374) |
| `instagram_business_manage_messages` / `instagram_manage_messages`, `HUMAN_AGENT` | — | L3, not built | **no** — asking for a permission the product does not use is a rejection |
| `leads_retrieval`, `instagram_business_content_publish` | — | L4 / L5, not built | **no** |

Each permission below has: the use case in one paragraph (paste), the reviewer's steps, the screens/frames that prove it, and what the screencast must show.

## 1. Reviewer access (blocks the submission until done)

- A **review account** (DEC-401): email + password, no phone gate, 30 days, studio withheld from every public surface, no data in it. Behind `Release.Account.ReviewAccount` (on at staging; **the owner turns it on in prod for the review days and off after**).
- **Not yet creatable on prod: the script is flowos-ops#2735 (open).** Until it ships there is no account to paste into Meta's «Test credentials».
- The reviewer needs a **teacher** surface for §2 and a **studio admin** surface for §3–4. DEC-401 gives the account a studio, so it is both; confirm the account has the teacher category (`/settings?place=teach`) before filing.
- **Measured on prod 2026-11-13: the review account is `Owner` of its space and a `Student`, with no Teacher role, so `/settings?place=teach` shows only «Account» and the «Instagram» row of §2 is unreachable** (`SettingsPage.razor` shows «Викладання» only to a person who holds the Teacher facet). §2 needs a teacher role on the reviewer's account, or a second account that has it.
- The reviewer's Facebook / Instagram test accounts: Meta supplies none. Give the reviewer a **Facebook test user with a Page that has a linked Instagram professional account**, added as a Tester/role on the app (the apps are still in development mode — #5374). The owner creates these in the Meta dashboard.

## 2. `instagram_business_basic` — a teacher confirms their own Instagram (L1)

**Use case (paste).** A FlowOS teacher links their own Instagram professional account so that the public page `/p/{slug}` shows the account's real @handle with a «verified» mark instead of a typed link. FlowOS reads only the account's id and username once, at consent time; it stores nothing else and keeps no Instagram token. It does not read media, messages or followers.

**Reviewer steps.**
1. Sign in at `https://flowos.in.ua` with the review account.
2. `/settings` → «Викладання» → «Instagram» → **«Підключити»** (the Instagram row).
3. Instagram's login screen asks for `instagram_business_basic`; sign in with the test Instagram account and allow.
4. Back on the sheet: the @username appears as connected; «Відключити Instagram» is offered.
5. Open the teacher's public page `/p/{slug}`: the handle shows with the verified mark.
6. Disconnect → the handle and the mark disappear.

**Frames.** `TeachInstagram` (empty) → Instagram consent (Meta's, recorded) → `TeachInstagramOn` → `DeskPublicContactVerified` → empty again. 390 px and 1440 px (`DeskTeachInstagram*`).

**Screencast must show:** the consent dialog naming only `instagram_business_basic`, the handle read back into FlowOS, and the disconnect.

## 3. `pages_show_list` — the studio picks the Page it connects (L2)

**Use case (paste).** A studio administrator connects the studio's Facebook Page, and the Instagram account linked to it, so the studio's customers can reach the studio through Messenger. `pages_show_list` is used only to list the Pages the administrator manages, so the administrator chooses which one to connect; FlowOS stores the chosen Page's id and name.

**Reviewer steps.**
1. Sign in with the review account → `/settings?active=integrations` → row **«Facebook та Instagram»**.
2. **«Підключити»** → Facebook Login for Business dialog (configuration `config_id`): choose the Page and the Instagram account → continue.
3. Back on the sheet: the connected **Page name** and **@handle**, who connected, when.
4. Disconnect.

**Frames.** `IntegrationsMeta` → Facebook dialog (recorded) → `IntegrationsMetaOn` → `IntegrationsMeta` after disconnect. Error states (`IntegrationsMetaNoPagesChoice` / `Role` / `Unread`) are **not** shown to the reviewer; keep them for support.

## 4. `business_management` — a Page owned by a business portfolio is visible (L2)

**Use case (paste).** Many studios run their Page through a Meta business portfolio (Business Suite). Without `business_management`, such a Page is not returned to the app and the studio cannot connect it. FlowOS requests it only to see portfolio-owned Pages and to obtain a business system-user token, so the connection survives the connecting administrator leaving the studio. FlowOS does not read or change the portfolio itself.

**Reviewer steps.** Same as §3 with a Page owned by a portfolio: the Page appears in the dialog and connects.

**Screencast must show (Meta asks for it).** Before/after: the Page is absent from `/me/accounts` without the permission (Graph API Explorer, token without `business_management`), then present with it; then the same Page connected in FlowOS. The live symptom this answers is `/me/accounts → data: []` on prod (v2 §1).

## 5. `pages_messaging` — Messenger binding and delivery (existing, DEC-167)

**Use case (paste).** A FlowOS user links their own Messenger by sending a one-time code to the studio Page (`m.me/<page>?ref=<code>`); the Page replies once to confirm. Afterwards FlowOS sends that person their own class notifications in Messenger, **inside Meta's 24-hour window after their last message**. FlowOS does not message anyone who has not written first and sends no promotional content.

**Reviewer steps.**
1. Sign in as the review account's student side (or a second test user added as a role) → `/settings` → «Сповіщення» → Messenger → **«Підключити»** → the code / `m.me` link.
2. Open the Page link **from a Facebook account that is not an administrator of the Page, on a phone, in the Messenger / Facebook app** (measured 2026-11-13, §8): the link carries the code as a referral event; written from the Page's own administrator, or through messenger.com in a desktop browser, no code reaches FlowOS. Send one message.
3. The settings screen shows Messenger as connected (Refresh after sending).
4. Trigger a notification (a booking confirmation) → it arrives in Messenger from the Page within 24 h of the message in step 2.

**Frames.** `NotifSettings` (before) → Messenger thread (recorded) → `NotifSettings` (connected) → the delivered notification (recorded).

**Measured on prod (2026-11-13), see §8.** Step 4 works: a booking on a class of an ordinary public studio, whose host is bound to Messenger, produced «Messenger notification dispatch cycle: 1 processed, 1 sent, 0 failed» and the message arrived in Messenger from the Page. It cannot be shown on the review account's own studio, which DEC-401 withholds publicly (no second person can book there). So the screencast's delivery clip is recorded with the owner's studio account as the host, or the same step is described in the submission text.

## 6. Screenshots to produce

| # | Route / source | Viewports | Who makes it |
|---|---|---|---|
| 1 | `/settings?place=teach` → «Instagram», empty (`TeachInstagram`) | 390, 1440 | agent, from the app |
| 2 | same, connected (`TeachInstagramOn`) | 390, 1440 | owner (needs Instagram) |
| 3 | `/p/{slug}` with the verified handle | 390, 1440 | owner |
| 4 | `/settings?active=integrations`, row + sheet empty (`IntegrationsMeta`) | 390, 1440 | agent, from the app |
| 5 | sheet connected (`IntegrationsMetaOn`) | 390, 1440 | owner (needs Facebook) |
| 6 | Meta consent dialogs (Instagram, Facebook Login for Business) | desktop | owner — a screenshot of Meta's own UI |
| 7 | Graph API Explorer before/after `business_management` | desktop | owner |
| 8 | Messenger thread + delivered notification | phone/desktop | owner |

The agent can only produce what the app renders without a Meta account (1, 4); everything behind a Meta sign-in is the owner's, because signing in to Facebook / Instagram is not something an agent does.

## 7. Before filing — checklist

- [ ] flowos-ops#2735 shipped; review account created on prod, flag on for the review days.
- [ ] Prod env: `Meta__InstagramAppId/Secret`, `Meta__BusinessLoginConfigId` (system-user token; assets Pages + Instagram; permissions §0), redirect URIs registered (`meta-integrations-setup.md`).
- [ ] Reviewer's test users added in the dashboard; the apps' privacy policy, data-deletion and deauthorize URLs are set (they exist: `/account/facebook-data-deletion`, `/account/facebook-deauthorize`).
- [x] §5 step 4 run once for real on prod (§8). Still to do: record it on video with the host account, not the review account.
- [ ] Screencasts recorded in English UI or with English captions (Meta reviewers read English; the product UI is Ukrainian).
- [ ] Nothing in the submission mentions a permission outside §0's «yes» rows.

## 8. Measured on prod, 2026-11-13

Screenshots: issue #5374, comment «Screenshots» (private store).

- The Facebook dialog URL carries `scope=pages_show_list,pages_messaging,business_management` and **no `config_id`**: prod runs the scope fallback (user token), so `Meta__BusinessLoginConfigId` is not set there. The dialog offers Pages and Businesses only — **no Instagram account step**, so the Page connects without its Instagram.
- «Review access request» lists the three permissions in plain words (business, Messenger conversations, list of Pages) — the frame Meta's reviewer reads.
- The review account (`Owner` of its space, `Student`) had no Teacher role; it was added through Menu → Create → «Become a teacher» (Yoga, `/p/meta-review`, Київ). The public page `/p/meta-review` now exists.
- After the Instagram Login keys were applied on prod and the Instagram redirect URL («Set up Instagram business login») was set, §2 ran end to end with the Instagram account `flowos.in.ua` (Instagram Tester, invite accepted): Connect → Instagram consent for «FlowOS Messaging-IG» («View profile and access media», one permission) → «@flowos.in.ua · confirmed» → «Instagram · confirmed · @flowos.in.ua ✓» on `/p/meta-review` → Disconnect → «Not connected». Frames `prod-ig-1…5` on #5374.
- Meta app state seen read-only the same day: configuration «Space connect (L2)» (system-user token, Pages + Instagram accounts, `business_management`, `instagram_basic`, `pages_messaging`, `pages_show_list`); Facebook Login redirect URIs include `/connect/meta/callback` and `/connect/instagram/callback`; the app is **Unpublished** (development mode); «Instagram API with Instagram login» is marked legacy by Meta (Unified login is the recommended setup); **Become a Tech Provider** is offered on the dashboard before App Review can be submitted.
- **Teacher page visibility.** `/p/meta-review` appeared in the public `sitemap.xml` once the teacher role existed: DEC-401 withholds only the studio. The platform's catalogue hide («Сховати з каталогу» on `/platform/practitioners`) removed it from the sitemap (checked: other `/p/…` pages stayed, this one went); the direct address still opens by design. When the review account is created by script (flowos-ops#2741) and given the teacher role, that hide is a manual step.
- **Messenger binding, prod, 2026-11-13.** The webhook works: Meta's own `messages` test reached `/messenger/webhook` (signed, accepted). A real message from the Page's own administrator never produced a delivery. With a second Facebook account added as app **Tester** (the invite appears under Settings → Apps and websites → Requests of that account), the m.me link opened **from a phone** gave a referral event (`SHORTLINK/OPEN_THREAD`, code present) → result `Activated`, then the message → `MessageRecorded`, and FlowOS showed Facebook «connected». Opening the same link through messenger.com in a desktop browser gave messages without the code (`code False … Ignored`). The Messenger web client also asks the person for the end-to-end PIN. Webhook logging that made this readable: #10285, #10292.
- **Notification delivery to Messenger, prod, 2026-11-13: works.** The only Messenger template is `booking.host_notified` (the host is told of a booking; recipient: the slot's linked instructor, else the studio's Host account, and only when that person has a deliverable Messenger binding, `HostChannelReachability`). On the review account's own studio it could not be triggered: DEC-401 withholds that studio publicly, so the booking page answers «Class not available»; a test class and the instructor «meta-verification» created for it were cancelled / left (no bookings). With the owner's account of an ordinary public studio («Синтез») as the host: its Facebook binding was made from a phone (referral → `Activated`), a booking was made on one of its classes, the worker logged «Messenger notification dispatch cycle: 1 processed, 1 sent, 0 failed», and the message arrived from the Page «Flowos».
- **What made the first host attempts fail, in order.** (1) Only the **studio's Page connection** («Facebook та Instagram» in «Інтеграції») was made: that connects a Page, not the host as a person, so Messenger was filtered out and the host got the email only (`booking.host_notified` asks for email, Telegram and Messenger and keeps the ones that can reach the person). (2) The person's own binding (Settings → Notifications → Messengers → Facebook → Connect) was `Rejected` while the same Facebook profile (PSID) was still bound to another FlowOS account: one person cannot take another's PSID, the old binding has to be disconnected first. (3) A binding on **Instagram** is also deliverable for a host, but sending there needs `instagram_business_manage_messages`, which this submission does not request.
- Not measured: the `business_management` before/after in Graph API Explorer (the token would be visible in the frame) and the Facebook disconnect.
