# Zoom Integration — Beta App Setup & Credential Guide (Z0)

Trace ID: TRC-ZOOM-INTEGRATIONS-001
Related: `docs/architecture/zoom-integration.md` (the design, sections 2, 5, 6), `google-integrations-setup.md` (the shape this file follows), `deploy-env-reference.md` (canonical env var names), DEC-163, DEC-232, DEC-364, DEC-406
Status: Actionable for the **owner**; no FlowOS code reads any of this yet — layer Z1 (#10373) is the first code that does.
Scope list checked against Zoom's published scope documentation on **2026-11-14**. Zoom renames scopes and moves screens; verify against the live Marketplace *Scopes* picker when you create the app, and record any name that differs (see *What to record back*).

---

## What this is

A **Zoom general app, user-managed OAuth, in beta** — created by the owner in their own Zoom account. Each teacher authorises FlowOS to act on **their own** Zoom account (the connection belongs to the person, `IPlatformOwned`, no `TenantId` — design decision 1). A beta app needs **no Zoom app review**; review belongs to the later *Publish* layer and is out of scope here. Zoom's limit on how many users may authorise a beta app is **not yet measured** — record it (design section 6).

Not requested, on purpose: **recordings** (`recording:read` — Z4 is a separate owner decision) and anything admin-wide the layers below do not use. A scope not in the table is a scope not to add.

---

## Scopes — each with the layer that needs it

Granular names are the ones Zoom lists for the endpoint; take them from the Marketplace *Scopes* picker, not from memory.

| Layer | Scope (granular) | What FlowOS does with it | Source of the name |
|---|---|---|---|
| Z1 | `meeting:write:meeting` | create the meeting when the class is saved (`POST /users/{userId}/meetings`) | Zoom granular-scopes list (*Create a meeting*) |
| Z1 | `meeting:delete:meeting` | remove the meeting when the class cannot be created, or is cancelled | Zoom granular-scopes list (*Delete a meeting*) |
| Z1 | `user:read:user` | read the host's plan, **Licensed or Basic** (`GET /users/me`, field `type`: 1 Basic, 2 Licensed) | Zoom's *Get a user* reference, 2026-11-14 (granular `user:read:user`, `user:read:user:admin`; classic `user:read`) |
| Z1 | `meeting:read:list_meetings` | recover from an unknown create outcome: list the host's upcoming meetings and find the agenda token (DEC-410) | Zoom's *List meetings* reference, 2026-11-14 |
| Z2 | `meeting:write:registrant` | add a student as a registrant on booking (Licensed hosts only) | Zoom granular-scopes list (*Add a meeting registrant*) |
| Z2 | `meeting:delete:registrant` | remove the registrant on cancellation, so the personal link stops working | Zoom granular-scopes list (*Delete a meeting registrant*) |
| Z3 | event subscription `meeting.participant_joined`, `meeting.participant_left`; scope `meeting:read:participant` | who was in the room and for how long, on every plan (DEC-411) | Zoom's *event reference* for both events, 2026-11-14: «Granular Scopes: `meeting:read:participant`, `…:admin`, `…:master`». The meeting's host must be a user of the account, or of an account that installed the app |
| Z3 | `report:read:list_meeting_participants:admin` | the participant report, **only for a host on Pro or higher** | Zoom granular-scopes list (*Get meeting participant reports*) |

The classic scopes (`meeting:write`, `meeting:read`, `user:read`, `report:read:admin`) are what the design document names; use the granular ones above and keep the two lists in step if Zoom ever offers only one.

**Not requested:** `recording:read` and every `cloud_recording:*` scope (Z4), `meeting:read:list_registrants` (nothing in Z2 lists registrants; add only if Z3 matching proves it needs to — and then record why here), any `:master` or `:admin` variant not named in the table above.

> `meeting:write:meeting` has a 100-creations-per-day limit per host (design section 2). That is a Zoom limit on the teacher's account, not a FlowOS setting.

---

## URLs to register

Same convention as `google-integrations-setup.md`: placeholders for the stage's public base, never a literal address in this file. `<domain>` is the stage's own base URL as it appears in the stage's `RedirectBaseUrl`; staging is `https://staging.<domain>`, production is `https://<domain>`. https everywhere; Zoom does not accept an `http` redirect except for `localhost` while developing.

| Stage | OAuth redirect URL (add to the app's *OAuth allow list*) | Z3 webhook endpoint (Event Subscriptions) |
|---|---|---|
| **Local (dev)** | `http://localhost:8080/connect/practitioner-zoom/callback` | not reachable by Zoom — use a tunnel only if a Z3 walk needs it |
| **Staging** | `https://staging.<domain>/connect/practitioner-zoom/callback` | `https://staging.<domain>/webhooks/zoom` |
| **Production** | `https://<domain>/connect/practitioner-zoom/callback` | `https://<domain>/webhooks/zoom` |

- The callback path follows the existing person-owned connect endpoint (`/connect/practitioner-google-calendar/callback`) and the `BuildCallbackUri` shape. **These two paths are reserved by this file: Z1 and Z3 must implement exactly them, or this file changes in the same PR.** A mismatch is Zoom's `Invalid redirect URL` on Zoom's own page, with nothing in FlowOS to explain it (the `redirect_uri_mismatch` failure of #5791).
- The webhook endpoint must answer Zoom's URL validation challenge (`endpoint.url_validation`) and every delivery must be verified against the app's **Secret Token** (`x-zm-signature` over `x-zm-request-timestamp`) before it is read. The exact header and challenge shapes are taken from Zoom's webhook reference when Z3 is built, not from this file.
- **One Zoom app, redirect URLs and one webhook endpoint per stage** is the recommended shape (as for Google). A Zoom app has one Event Subscription URL per app, so if staging and production must both receive events, use two apps — decide this when Z3 starts, and say so here.

**Z3 — the Access bypass (owner, Cloudflare).** Zoom's servers cannot pass a Cloudflare Access login, so `/webhooks/zoom` needs a **Bypass** policy on each stand that receives Zoom events, exactly as `telegram-setup.md` § *Access bypass* does for `/telegram/webhook`. The bypass only removes the Access gate: every delivery is still verified against the Secret Token before it is read (DEC-411). Without it the Event Subscription cannot be saved — Zoom validates the URL first.

---

## Configuration keys (names for the app)

Names only — no values, no ids, no secrets in any tracked file. They are **reserved here and will be added to `deploy-env-reference.md` by the layer that first reads each one**, with their per-stage storage:

```
Zoom__ClientId             = <app client id>                 # stored in the secrets store, per stage
Zoom__ClientSecret         = <app client secret>             # SECRET — server-side only
Zoom__WebhookSecretToken   = <event subscription secret token>   # SECRET — Z3 only
Zoom__RedirectBaseUrl      = <optional scheme+host override> # same role as GoogleOAuth__RedirectBaseUrl
```

Without `ClientId` and `ClientSecret` the connect row must say Zoom is not configured rather than send an empty `client_id` to Zoom (the behaviour of the Google connect endpoints). Access and refresh tokens are **per person, encrypted at rest, deleted on disconnect** (design decision 1; Z1 definition of done) — they are never deploy configuration.

---

## Owner creation checklist

1. Sign in at the Zoom App Marketplace with the owner's Zoom account → **Develop → Build App**.
2. Choose **General app**; set **user-managed** OAuth (each teacher authorises their own account), **not** account-level and not Server-to-Server.
3. Name and short description in the product's words; company and developer contact; **no publishing**. Leave the app unpublished — a beta app is shared by the *Add app* link and needs no review.
4. **OAuth allow list / redirect URLs**: add the staging and production callback URLs from the table above (and the localhost one for a local walk).
5. **Scopes**: add exactly the Z1 and Z2 rows of the table; add the Z3 rows when Z3 starts. Where the table says *confirm in the picker*, write down the name the picker shows.
6. **Event Subscriptions** (Z3, later): the webhook endpoint from the table, events `meeting.participant_joined` and `meeting.participant_left`; copy the **Secret Token**.
7. Put the **Client ID** and **Client Secret** into the secrets store under the key names above, per stage. Never into a chat, an issue or a file in a repository.
8. Add the first teachers to the beta (the *Add app* link or the allowed-user list — whichever the screen offers) and count how many it allows.

---

## What to record back

Add these to this file (or to the issue the finding belongs to) once the app exists, so the next layer starts from a measurement:

- the exact granular scope names the picker offered, for every row marked *confirm in the picker* — and the Z3 events' scope in particular;
- Zoom's **limit on users of a beta app**, and what the *Add app* mechanism actually is on today's screens (design section 6);
- how many of the first teachers have a **Licensed** Zoom (design section 6 — decides how much of Z2 they will ever see);
- whether Event Subscriptions are available to a **user-managed** app on a Basic host, and which payload fields arrive (design section 6 — decides what Z3 can promise on Basic);
- the date these were recorded and the Marketplace screen they came from.

### Recorded 2026-11-14 — the app created (#10372, by the owner, with the agent driving the Marketplace screens)

Marketplace → *Build App* → **General app**, **User-managed**, in the **Development** tab (app id not recorded here; it is in the owner's Marketplace). Two agreements were accepted by the owner personally (the API License and Terms of Use; the Marketplace Terms of Use) — nothing was accepted on their behalf.

- **OAuth redirect URL** (development): the staging callback, `https://staging.mykhalchenko.org/connect/practitioner-zoom/callback`. **OAuth allow list**: the staging callback and the production one, `https://flowos.in.ua/connect/practitioner-zoom/callback`. **Strict mode for redirect URLs: on**; subdomain check off. No localhost entry (add it when a local walk needs one).
- **Scopes added — six, and the picker showed each one under exactly this name:** `meeting:write:meeting` («Create a meeting for a user»), `meeting:delete:meeting` («Delete a meeting»), `user:read:user` («View a user» — so the row marked *confirm in the picker* is **confirmed**), `meeting:read:list_meetings` («View a user's meetings»), `meeting:write:registrant` («Add a registrant to a meeting»), `meeting:delete:registrant` («Remove a meeting's registrant»). The page then read «Ready for local test».
- **Z3, seen but not added:** a search for «participant» lists `meeting:read:participant` («View a meeting's participant») and `meeting:read:participant_feedback`, besides webinar ones; the scope the `meeting.participant_joined/left` events need is still not stated on any page — decide when Z3 starts, from the Event Subscriptions screen. No event subscription was configured (Z3).
- **Still open:** the beta's user limit and how the first teachers are added (nothing about it on the screens walked); the app name shown on Zoom's consent page was not set; the Client ID and Client Secret are on the *Basic information* page and were **not** read into any file or chat — the owner copies them to the secrets store as `Zoom__ClientId` / `Zoom__ClientSecret`.
- **A development app can only be authorised by users of the owner's own Zoom account** until it is shared; whether the free account of the walk can authorise it is exactly what the walk's step 1 measures.

The **Client ID** goes to the secrets store; this file records only that it was done, and when.

---

## Security checklist

- Client secret, Secret Token and every person's refresh token **server-side only**; never in the browser, a repository, a log or an issue. Rotate the client secret in the Marketplace if it leaks (add new, migrate, remove old).
- Least privilege: only the table's rows. A new scope needs a row here, with the layer that needs it, in the same PR as the code that uses it.
- Redirect URLs exact-match; validate the OAuth `state` (CSRF) as the Google connect endpoints do.
- Verify every webhook delivery's signature before reading it; reject a stale timestamp.
- Registering a student sends their **name and e-mail to Zoom** — a consent line is shown before «Записатися» (design decision 5, Z2).
- Beta ≠ production data policy: nothing here lifts the rules for what a Zoom account may be asked to do for a real teacher; the staging walk uses the owner's own accounts first.

---

## Z1 measurements (2026-11-14, #10373 layer 1)

Read from Zoom's own API reference on the day (developers.zoom.us/docs/api/meetings and /users). **Documented, not yet measured on an account** — the Z0 app does not exist yet, so every row says which.

| Question | Answer | Basis |
|---|---|---|
| Does create take a client-chosen id or idempotency key? | **No.** `POST /users/{userId}/meetings` (`me` for a user-managed app) has no such field; the response gives `id`, `uuid`, `join_url`, `start_url`. | documented |
| Rate limit | **100 creations per day per host** (applied to the host `userId`); label LIGHT. | documented |
| Can a meeting carry our own tag? | `agenda`, up to **2,000** characters on create. `tracking_fields` exist but are account-level field definitions — not relied on. | documented |
| Can the host's meetings be listed? | `GET /users/me/meetings?type=upcoming` (also `scheduled`, `upcoming_meetings`, `previous_meetings`, `live`), scope `meeting:read:list_meetings`; label MEDIUM; paged (default 30). Only **scheduled** meetings, unexpired ones; `upcoming*`/`previous_meetings` cover at most 6 months. | documented |
| Does the list return the tag? | **Yes, truncated:** the list item has `agenda`, cut to **250 characters**, plus `created_at`, `id`, `join_url`. The full agenda is from `GET /meetings/{id}`. So the token goes at the **start** of the agenda. | documented |
| Delete | `DELETE /meetings/{meetingId}`, scope `meeting:delete:meeting`; `204`; `occurrence_id` only for a series. `meetingId` must be stored as a 64-bit integer. | documented |
| Plan of the host | `GET /users/me` → `type`: `1` Basic, `2` Licensed, `4` unassigned, `99` none. | documented |
| Two creates in the same second with the same agenda — one meeting or two? | **Not measured.** Expected two. | needs the Z0 app and a real account; recorded here by the staging walk (layer 4) |
| Does a create that timed out still exist on Zoom's side? | **Not measured.** The mechanism (DEC-410 item 3) does not depend on the answer: it lists before it creates again. | needs an account |

The mechanism DEC-410 picks follows from the rows: a request row keyed `(person, PendingSlotId)` written before the call; on an unknown outcome, list upcoming meetings and adopt the one whose agenda starts with `FlowOS <12 hex>`; otherwise create again.

---

## Z1 staging walk — WALKED WITH A FREE ACCOUNT, THE LICENSED HALF OPEN (#10373)

**Status 2026-11-14: walked with a free account (below); the licensed half and steps 4, 5, 7, 8 are open.** It needed the Zoom app of Z0 (the owner creates it, § *Owner creation checklist*), its credentials on the stand, one **licensed** and one **free (Basic)** Zoom account, and `Release__Integrations__Zoom` forwarded to the stand's web container (flowos-ops#2747). Until it is walked and recorded here, the flag stays off in production and #10373 stays open: the create-page order, the OAuth round trip against a real Zoom and the two «not measured» rows of *Z1 measurements* have no real action behind them.

What was done instead, on the dev server with a real Postgres, flags as staging (2026-11-14): the Settings row and sheet in four states at 390 and 1440, a real «Відключити Zoom» (tokens gone from `integrations.zoom_connections`), a real «Підключити» with no Zoom app configured (one line, outcome stripped from the address), the wizard step «Де» in four states at 390 and 1440 in both themes, and a real «Створити заняття» with Zoom picked and an unreadable stored token — nothing created, no request row left, the instructor's connection `Revoked` with its tokens deleted, one line on the page. That last run found and fixed a real defect (the request row was written before the token was read and stayed «in flight»).

**Read before starting:** the wizard is `/admin/schedule/new` (a host with a space; `/practitioner/events/new` is the flat form and has no Zoom). The meeting is made in the Zoom of **the class's instructor**, who must be linked to a platform identity — for «особисто» that is the creator. The choice is offered from the creator's connection and the save checks the instructor's.

| # | Do | Expect | Record |
|---|---|---|---|
| 1 | The instructor, «Налаштування → Викладання → Zoom», «Підключити» | Zoom's consent page, back on «Викладання» with the sheet: «Підключено», the plan in words (paid / free) as Zoom reports it | the plan Zoom says; the scopes the consent page listed (does it match § *Scopes*? the two names marked *confirm in the picker*) |
| 2 | Step «Де» → «Онлайн» | «Своє посилання \| Zoom» (+ «Google Meet» when Google is connected); «Zoom» picked shows the note and, for a paid Zoom, «Особисті посилання учням» on; for a free one the switch off and disabled with the reason | screenshot 390, both accounts |
| 3 | «Створити заняття» with Zoom | within seconds the class exists carrying a real join link; opening it as the host starts a real meeting | seconds it took; the link opens; a `zoom_meeting_requests` row `Created`, one |
| 4 | Press «Створити заняття» twice quickly | one meeting, one request row, one class | what Zoom's meeting list shows |
| 5 | With the connection removed on Zoom's side («Remove app» in the Zoom account), create again | «Zoom більше не приймає доступ…», nothing created; Settings shows «Потрібно підключити знову»; «Підключити знову» restores it | the log line; that no class was made |
| 6 | Create a class as the **free** account | works with one shared link | Zoom's own limits met on a free account (do not assume) |
| 7 | «Відключити Zoom» | row `Disconnected`, both tokens null; the meetings already made stay in Zoom | |
| 8 | The two «not measured» rows of *Z1 measurements* (same agenda twice in one second; a timed-out create that exists) | measured on this account | the answers, written into that table |

### Walked 2026-11-14 on staging — the owner's FREE (Basic) Zoom account

Done by the owner (Zoom consent, stand apply and recreate) and the agent (the clicks in the built-in browser, the reads). Staging was running build `5083869ef7f2`; the web container was recreated at 18:28:55Z with `Release__Integrations__Zoom=true` and both Zoom keys set (lengths 22 and 32, values never read).

| # | Result | Record |
|---|---|---|
| 1 | **Done.** «Налаштування → Викладання → Zoom» → «Підключити» → Zoom's consent page → back on «Викладання» with the sheet «Підключено · безкоштовний акаунт» | The consent page named the app **«General app 233»** (Zoom's default — the app was never named; **rename it before real teachers connect**), carried a BETA badge, and listed exactly the six scopes added — the consent screen's wording: «Delete a meeting», «View a user's meetings», «Create a meeting for a user», «View a user», «Remove a meeting's registrant», «Add a registrant to a meeting». The plan mapping (`GET /users/me` → Basic) worked against a real Zoom. |
| 2 | **Done.** Step «Де» → «Онлайн» offered «Своє посилання \| Zoom»; «Zoom» chosen showed the note and «Особисті посилання учням» **off and disabled** with «Потрібен платний Zoom. Усі отримають одне спільне посилання.» | As the board `EventWhereOnlineZoomBasic`. |
| 3 | **Done, as a DRAFT («Чернетка»), not published** (a published test class would be public content — the owner can publish one). The class was created carrying a real join link. | One `zoom_meeting_requests` row `Created` with a meeting id and a join link on `us05web.zoom.us`, **written and completed within the same second** (18:31:25Z, so under a second to Zoom and back); the class's id equals the request's key and its link equals the meeting's link; Zoom's own «My Meetings» lists exactly **one** meeting with the class's title, 09:00–10:00 PM, with Start. Whether the link then opens a meeting for a student was not tried (that is Z2/Z3 territory and a second person). |
| 4 | Not done (no double press). The idempotency is covered by tests and showed once here: one click, one meeting, one row. | |
| 5 | Not done: needs «Remove app» in the Zoom account. The same path was exercised locally with an unreadable token (nothing created, connection revoked, one line). | |
| 6 | **Found: Zoom's own limit on a free account — «meetings of up to 40 minutes each».** The test class is 60 minutes; Zoom says the Basic plan allows 40. The page shows it in Zoom's «Schedule a Meeting» banner. | A product question for the owner: what a Basic host is told in the wizard about a class longer than 40 minutes. Not decided here. |
| 7 | Not done. | |
| 8 | Not measured (the two rows of *Z1 measurements*). | |

**Still open for the walk:** step 1–3 with a **licensed** account (personal-links switch on, the paid plan in words); steps 4, 5, 7, 8. The test draft and its Zoom meeting are on staging and in the owner's Zoom; both can be deleted.

**Left for the owner:** how many of the first teachers have a licensed Zoom, the beta app's user limit (§ *What to record back*).

## Z3 — how the webhook Secret Token reaches staging (measured 2026-11-14, #10375)

The Secret Token (Marketplace → the app → Access) is `Zoom__WebhookSecretToken`: it goes into the stand's encrypted store and is forwarded to the `web` container by the compose file (flowos-ops#2750). Until it is set the endpoint answers **503**, never open — which is also the quick check that it is not there yet.

What was measured on staging, in order, because each step looks like the last one:

1. The token in the store and `apply-stand-env.sh --apply` put it into the host's `.env` (a non-empty value there).
2. The container still had it empty: the host's `compose.staging.yaml` did not yet name the key, and a recreate reads that file.
3. A deploy run that only changes stand configuration builds and pushes the stand-config image (`stand-config-*` steps) and does **not** apply it to the stand. The compose file on the host changes with the next deploy that carries a product merge (`staging-config`), or by `flowos stand apply`.

So after a config-only merge: wait for the next product deploy, then recreate `web` and `cloudflared`, then expect **401/400** (not 503) to an unsigned POST — and only then save the Event Subscription in Zoom.

## Z3 — participant events: NOT DELIVERED in the staging walk (2026-11-14, #10375)

The Event Subscription was saved on the app (Development tab: webhook, events «Participant/Host joined meeting» and «Participant/Host left meeting», endpoint `/webhooks/zoom` on staging). Zoom's endpoint validation **passed** — one request, answered 200 — so the Secret Token, the route and the Cloudflare path are right. `meeting:read:participant` is in the app's scope list.

Then, with a FREE Zoom account as host and a class created by FlowOS (a meeting FlowOS made, so the request row exists), these were tried, and **after each the endpoint log showed no further request to `/webhooks/zoom` and `integrations.zoom_participant_events` stayed empty**:

| Try | Result |
|---|---|
| the host joins the meeting from the browser (Zoom web client, inside the room) | no delivery |
| the owner disconnects and connects Zoom again in FlowOS (a fresh consent, after the scope existed), and the host joins again | no delivery |
| a second participant joins as a guest while the host is in the room, then both leave | no delivery |

What this does and does not say: the endpoint was not rejecting anything (nothing reached it, so there is no signature or status to read); it does not say Zoom never delivers participant events to this app on any plan. Open, unmeasured: whether the unpublished app (the API log lists it as a draft) is delivered events only after a step not taken here; whether a licensed host's meetings are; whether delivery is delayed beyond the ~15 minutes watched. **Which fields a free host's events carry, and whether `registrant_id` is among them, are therefore still unmeasured** — Z3 layers 2 and 3 (matching through the registrant, the pre-set «Хто прийшов») cannot be validated against a real Zoom until an event arrives.
