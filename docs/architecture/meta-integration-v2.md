# Meta Integration v2 — person and space, not studio

Trace ID: TRC-META-INTEGRATIONS-002
Status: **PROPOSED — ratified by the owner's approving review of the PR that adds this file.** Until then `meta-integration-blueprint.md` and `domain/integrations/meta-social-blueprint.md` stand. After approval this file wins where the two disagree, and both carry a pointer here.
Related: TRC-META-INTEGRATIONS-001, TRC-META-SOCIAL-001, DEC-064…066, DEC-101, DEC-116, DEC-121, DEC-167, DEC-262 (D22-M1), #339, #453, #7380, #7230, #4336
Owner context (2026-11-12): the owner's business passed Meta Business Verification today; the integration is to be rebuilt for the current product (person-first, spaces, conversations). The goal is to help the people on FlowOS (teachers, spaces, students) and the product itself.

---

## 1. What exists (measured 2026-11-12)

| Part | State | Where |
|---|---|---|
| Sign-in with Facebook (fallback sign-in, DEC-116/121) | Works; data-deletion and deauthorize callbacks done. Platform operator screen shows the app in development mode (#4520) | Platform/Identity, board `PlatformIntegrations` |
| Space connects a Facebook Page / Instagram for Messenger | Built (`MessengerPageConnection`, OAuth, encrypted token). The dialog asks only `pages_show_list,pages_messaging` for **both** surfaces. The Page is `pages[0]` of `/me/accounts` (no choice). The Page name is not stored, so the screen cannot say which Page is connected | `MessengerPageConnectEndpoints`, `CompleteMessengerPageConnectCommand`, spec `pages/admin/settings/messenger` |
| Graph API version | `v19.0` hard-coded in `MetaAppOptions.GraphApiBaseUrl` and in the dialog URL. **v19.0 expired 2026-05-21** (calls are auto-upgraded by Meta to the oldest live version; v20.0 expires 2026-09-24; current v25.0) | code |
| Person binding to a space Page (`m.me?ref=` code) | Built; hidden in settings when a platform binding exists | DEC-167 |
| Person binding to the platform Page | Built (domain + webhook); waits for App Review | DEC-167 |
| Delivery to Messenger (24 h window) | Built; never exercised against a live app | code |
| Booking links / buttons for social networks | Done | #7380 |
| Lead Ads, Instagram content, Pixel/CAPI, business profile | Not built; three rows «Meta · недоступно» on the space «Інтеграції» | boards `Integrations`, `IntegrationsMore` |
| Space social links (Instagram, Facebook) | Free-text links, no ownership check | board `SpaceEditSocial` |
| Meta apps | Four: flowos.in.ua, FlowOS Messaging and their staging copies. Prod uses FlowOS Messaging; staging uses «flowos.in.ua – staging» without Messenger. App Review for `pages_messaging` not filed | live |

**Live symptom.** On prod a space connect returns `/me/accounts → data: []` although the token carries the granted scopes (also reproduced in Graph API Explorer). The user then reads «Facebook відхилив підключення… перевірте налаштування застосунку Meta», which blames the platform. Most likely cause (Meta developer forum, not stated in the official docs): a Page managed through a **business portfolio / Business Suite** is not returned without **`business_management`**. Other candidates: the Page was not ticked in the login dialog; the user has no role on an app in development mode. If most spaces run their Page through Business Suite, the present connect cannot work for them at all.

## 2. What Meta offers now (checked 2026-11-12)

- **Facebook Login for Business** — a *configuration* (`config_id`) names the assets and permissions; the person picks the Page / Instagram account in the dialog. A **business system-user token** is long-lived and belongs to the client's business portfolio, not to the admin who clicked. https://developers.facebook.com/documentation/facebook-login/facebook-login-for-business
- **Instagram API with Instagram Login** — **no Facebook Page needed**; professional (Business or Creator) account; `instagram_business_basic`, `…_content_publish`, `…_manage_comments`, `…_manage_messages`; host `graph.instagram.com`. The Facebook-Login variant needs a linked Page and is the only one with insights. https://developers.facebook.com/documentation/instagram-platform/overview
- **Messaging window** — 24 h after the person's action. **Since 2026-04-27 the tags `CONFIRMED_EVENT_UPDATE`, `ACCOUNT_UPDATE`, `POST_PURCHASE_UPDATE` fail with error 100.** Left: `HUMAN_AGENT` (a person replies within 7 days, after App Review) and `CUSTOMER_FEEDBACK`. The replacement for reminders is **utility message templates** pre-approved by Meta. https://developers.facebook.com/documentation/business-messaging/messenger-platform/send-messages
- **Meta Business Extension** — a ready pop-up that connects portfolio, Page, Instagram, Pixel, catalogue; manages the Page call-to-action button; turns on Messenger as a support channel. Needs a Business-type app under a verified business and an Integration Review. https://developers.facebook.com/docs/facebook-business-extension/fbe/overview
- **Instagram «Book» action button** — only through Instagram's listed booking partners; no arbitrary URL. The Facebook Page «Book now» offers Facebook's own appointments tool or a listed partner and no URL field (seen 2026-12-16, #10873); own link goes on «Sign up», «Learn more» or «Contact us».
- **Graph API versions** — https://developers.facebook.com/docs/graph-api/changelog/versions

## 3. Decisions this file proposes (ratified with the PR)

1. **Ownership follows the Meta account owner.** A teacher's Instagram is the teacher's (`IPlatformOwned`, `PlatformActorId`); a space's Page / Instagram is the space's (`ITenantOwned`). They never share tokens or data (as Pattern A/B of TRC-META-SOCIAL-001).
2. **Messenger and Instagram Direct are an inbound channel and a mirror, not the reminder channel.** Reminders stay in «Вхідні», web push, Telegram and SMS (D22-M1, board `MessengersAgg`). Utility templates are a later, separate decision.
3. **Both Page models stay, with different jobs.** The platform Page carries a person's mirror (DEC-167). The space's own Page carries the space's inbound conversations.
4. **A space connects through Facebook Login for Business with a configuration**, the person choosing the Page and the Instagram account. Token: **business system-user token** where granted (survives the admin leaving), else the user token. `business_management` is requested because a portfolio-owned Page is otherwise invisible. Meta Business Extension is the fallback if `business_management` fails review.
5. **A teacher connects Instagram through Instagram Login** (no Page needed).
6. **Not built until asked:** Pixel / Conversions API for spaces (FlowOS's own ads stay in `seo-analytics-attribution.md`, #340; **the Conversions API was asked for on 2026-12-31: DEC-456, [`meta-conversions.md`](meta-conversions.md); the pixel stays out**); auto-posting (replaced by an announcement the person sends). Lead Ads move to the space only.
7. **The rows «Конверсії реклами · Meta», «Бізнес-профіль · Meta», «Імпорт лідів · Meta» and «Messenger» on the space «Інтеграції» give way to one row «Facebook та Instagram»** (its sheet lists what is connected and the features as switches); «Конверсії реклами · Meta» returns as its own row, because it uses another account object and its own terms (DEC-456).

## 4. Pages (each needs an approved board before code — `board-index.md` gate)

| Who | Where | What the person sees | Board |
|---|---|---|---|
| Person | `/settings` → «Сповіщення» → Messenger / Instagram | Unchanged (DEC-167); text says it is a mirror of «Вхідні» | existing `NotifSettings` |
| Teacher | `/settings` → «Викладач» → **«Instagram»** (new category) | Connect / disconnect; the verified handle; the booking link kit (link, QR, per-class links); later: «Повідомлення з Instagram у „Вхідних“» switch | to draw |
| Teacher | `/p/{slug}` | Instagram handle with a verified mark, from the connection (not typed) | edit `PublicProfile` |
| Teacher | class sheet / dock | «Анонс в Instagram»: an image + caption to save or share; publish only after review | to draw |
| Space | `/settings?active=integrations` → «Facebook та Instagram» | Sheet: connected Page name + @handle, who connected and when, state; switches: inbound messages, booking button on the Page, lead import; disconnect | to draw (replaces `IntegrationsMessenger`, `SettingsMessenger` rows) |
| Space | connect errors | «Сторінок не знайдено» with the three causes and what to do, instead of «Facebook відхилив» | to draw |
| Operator | `/platform/integrations` → Meta | Apps and mode, App Review state per permission, Graph version and its expiry, webhook health, platform Page | edit `PlatformIntegrations` |

## 5. Delivery — one epic, one issue per layer group, stacked PRs

| Layer | Content | Meta permissions | Review | Needs a board |
|---|---|---|---|---|
| **L0 Repair** (no review) | Graph `v19.0` → current (one constant, version in config, a test that fails on a version past its expiry date); store the Page **name** and Instagram **username** on `MessengerPageConnection`; split `messenger.no_pages_available` into its causes in the domain; observability of the auto-upgrade | — | no | the error and «connected: <name>» rows — yes |
| **L1 Teacher Instagram** | Instagram Login, `PractitionerInstagramConnection` (`IPlatformOwned`), verified handle on `/p/{slug}`, link kit | `instagram_business_basic` | yes (light) | yes |
| **L2 Space connect v2** | FLfB `config_id`, asset choice, system-user token, `business_management`; migrate the existing connection | `pages_show_list`, `business_management`, `pages_messaging` | yes (hard: screencast, before/after requests) | yes |
| **L3 Inbound to «Вхідні»** | Webhooks `messages` (Page, Instagram) → Conversations (ADR-0025); the sender who is not a FlowOS person is a «контакт Meta» (DEC-402); replies inside 24 h; `HUMAN_AGENT` | `pages_messaging`, `instagram_business_manage_messages` / `instagram_manage_messages` | yes | yes |
| **L4 Lead Ads → space CRM** | DEC-065/066 as written, space only | `leads_retrieval` + Page permissions (verify set when built) | yes | yes |
| **L5 Announcement / publish** | Card to share; publish after review | `instagram_business_content_publish` | yes | yes |

One App Review submission per layer group; L1 and L2 can go together.

## 6. Open (measure before relying on it)

- The empty `/me/accounts`: confirm the cause with Graph API Explorer plus `business_management` on the prod app.
- The Instagram surface of today's connect with `pages_show_list,pages_messaging` — expected not to work.
- Whether `business_management` passes review for FlowOS; whether MBE's Integration Review is open to a booking platform.
- Utility templates: sending from the platform Page on behalf of a space, price, availability in Ukraine.
- Share of spaces with a portfolio-owned Page; share of teachers with Instagram and no Page.
