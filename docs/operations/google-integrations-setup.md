# Google Integrations — Setup & Credential Guide

Trace ID: TRC-GOOGLE-SETUP-001
Related: deployment.md, cd-spec.md (secret handling per stage), deploy-env-reference.md
(canonical env var names), liqpay-setup-guide.md, telegram-setup-guide.md,
Platform/Identity + Scheduling + Notifications modules
Status: Actionable. Grounded in Google Cloud / Identity docs as of 2026-06.
Verify wording against the live Cloud Console when you register — the console
reorganized the OAuth screens under "Google Auth platform" (Branding / Audience /
Data Access) and UIs keep drifting.

---

## Which Google integrations FlowOS might use

"Google integrations" is several distinct things. Decide which you actually need
before configuring — each adds scope, review burden, and a credential to manage:

1. **Google Sign-In (OAuth login)** — let studios/practitioners/students log in
   with a Google account. Identity only; lowest-sensitivity scopes
   (`openid email profile`). Most likely first use.
2. **Google Calendar sync** — push class schedules / bookings into users' Google
   Calendars, or read availability. Needs Calendar scopes (sensitive → may require
   Google verification). Maps to the Scheduling/Booking domain.
3. **Gmail / Workspace email send** — transactional email via Gmail API. Usually
   NOT recommended; a dedicated transactional provider (or SMTP) is simpler and
   avoids restricted-scope verification. Listed for completeness; prefer not to.

4. **Google Maps Platform** — the embedded studio map, address autocomplete with
   lat/lng capture, near-me search, and directions (Epic #3516). **This one is not
   OAuth at all** — it is an API key, and it is the only item here with no consent
   screen, no scopes and no verification. See *Maps Platform — API key* below.

This guide covers all four; #1, #2 and #4 are the realistic ones. **Pick the
minimum** — Google rewards least-privilege with fewer review hurdles.

> Note: the Google Drive you already use (docs store, via the Claude integration)
> is an end-user OAuth grant, NOT something FlowOS-the-product needs to configure.
> This guide is about credentials FlowOS itself holds.

---

## Core concepts (shared by all three)

- Everything lives in a **Google Cloud project**. One project can hold multiple
  OAuth clients and enabled APIs.
- **OAuth consent screen** (now under **Google Auth platform → Branding /
  Audience / Data Access**): defines app name, support email, authorized domains,
  and the **scopes** you request. Required even for sign-in.
  - **User type**: *Internal* (only your Google Workspace org) vs *External*
    (any Google account). FlowOS is customer-facing → **External**.
  - **Sensitive / restricted scopes** (Calendar, Gmail) trigger a **Google
    verification process** before public use. Plain sign-in (`email profile
    openid`) does not. Plan time for verification if you use Calendar/Gmail.
- **OAuth 2.0 Client ID + Client Secret**: the credential FlowOS uses. Type
  **"Web application"** for a server-side web app (Blazor). **Client secret is a
  secret** → server-side only, never in repo/browser/logs; supports rotation.
- **Authorized redirect URIs**: must match EXACTLY (scheme, host, path) or you get
  `redirect_uri_mismatch`. These are per-environment (localhost vs staging vs prod).
- **Enable the specific API** (Calendar, etc.) in the project's API Library — the
  OAuth client alone isn't enough; the API must be turned on.

---

## Step 1 — Create the Google Cloud project & consent screen

1. Go to **console.cloud.google.com** → create a project (e.g. "FlowOS").
   (One project can serve all stages; environments differ by OAuth client +
   redirect URIs, see Step 3.)
2. **Google Auth platform → Branding**: set app name, user support email,
   developer contact, app logo, and **authorized domains** (your production
   domain).
3. **Audience**: choose **External**. While developing, the app is in *Testing*
   mode — add your own Google accounts as **test users** so you can sign in before
   verification.
4. **Data Access (scopes)**: add the **least-sensitive scopes** that work:
   - Sign-in only: `openid`, `.../auth/userinfo.email`, `.../auth/userinfo.profile`.
   - Calendar (only if needed): see Step 2 scope table.
5. If you use sensitive scopes (Calendar/Gmail) and go public, **submit for
   verification**. Until verified, only test users can grant consent (an
   "unverified app" warning shows otherwise).

---

## Step 2 — Enable APIs & choose scopes (least privilege)

Enable only what you use, in **APIs & Services → Library**.

**Google Sign-In** — no extra API to enable beyond the OAuth client; scopes:
```
openid
https://www.googleapis.com/auth/userinfo.email
https://www.googleapis.com/auth/userinfo.profile
```
These are NOT sensitive → no Google verification needed. This is the easy path.

**Google Calendar** — enable **Google Calendar API**; pick the narrowest scope:

| Scope | Access | Use |
|-------|--------|-----|
| `.../auth/calendar.events` | view+edit events on user's calendars | push/he manage class bookings as events (likely) |
| `.../auth/calendar.events.readonly` | read events | read-only availability |
| `.../auth/calendar.freebusy` | availability only | conflict-check without reading details (most private) |
| `.../auth/calendar.readonly` | read all calendars | broad read |
| `.../auth/calendar` | full access | avoid unless necessary |

Prefer `calendar.events` (or `freebusy` for availability) over full `calendar`.
All Calendar scopes are **sensitive** → verification required for public use.
Request **incrementally** — only ask for Calendar when the user clicks
"Add to calendar"/"Connect calendar", not at sign-in.

**Gmail send** (discouraged): enable Gmail API, scope
`.../auth/gmail.send` is **restricted** → heavier verification + possible security
assessment. Prefer a transactional email provider/SMTP instead.

---

## Step 3 — OAuth clients per environment (Local / Staging / Production)

Map to the stages from `deployment.md`. Unlike Telegram (separate bot per stage)
and like LiqPay, you can use **one Cloud project** but you need **redirect URIs
per stage**. Two valid approaches:

- **(Recommended) One OAuth client, multiple redirect URIs** — add localhost,
  staging, and prod redirect URIs to a single Web-application client. Simple; one
  client_id/secret. Fine when one team controls all stages.
- **Separate OAuth client per stage** — distinct client_id/secret for dev/staging/
  prod. Cleaner blast-radius isolation (rotate/revoke one stage without touching
  others). Preferred if you want strict separation.

| Stage | Redirect URI (sign-in callback) | Notes |
|-------|----------------------------------|-------|
| **Local (dev)** | `http://localhost:8080/signin-google` (or your callback path) | localhost is allowed for OAuth; http ok for localhost only |
| **Staging** | `https://staging.<domain>/signin-google` | https required |
| **Production** | `https://<domain>/signin-google` | https required; domain must be an authorized domain |

Whichever approach, the **client secret is per-client** and handled per cd-spec
(no secrets in repo/YAML). Redirect URIs must match the app's actual callback path
exactly.

**Register `/signin-google`, not an app route.** The ASP.NET Core Google handler owns this path
(its `CallbackPath`); the app's own `/account/google-callback` and
`/account/link-google-callback` routes never see Google's redirect — they only handle what the
handler forwards internally after it completes. Google itself only ever needs to know
`/signin-google`, and that **one** URI per stage covers both sign-in and account linking — the
handler is shared, so there is nothing extra to register for linking.

### Calendar Connect callback URIs — a SECOND, separate registration (#5791)

Calendar sync (#3173/#4416) shipped after this guide was first written and uses its **own** OAuth
client/config section (`GoogleOAuth`, Step 4 below) — **not** `Auth:Social:Google` above, and not
the `/signin-google` URI. It has two connect surfaces, each with its own callback path that must be
registered separately:

| Surface | Callback path (append to the same per-stage base as `/signin-google` above) |
|---|---|
| Pattern A — tenant/studio calendar sync (`IntegrationsGoogleConnectEndpoints`) | `/connect/integrations/google-calendar/callback` |
| Pattern B — practitioner's own calendar (`PractitionerGoogleCalendarConnectEndpoints`) | `/connect/practitioner-google-calendar/callback` |

Both read the exact `redirect_uri` they send from `GoogleOAuth:RedirectBaseUrl` when set, falling
back to the incoming request's own scheme+host otherwise (`BuildCallbackUri` in each endpoint
file) — same fallback shape as `/signin-google`, and the same failure mode: whatever value it
resolves to on a given stage must be on that OAuth client's "Authorized redirect URIs" list, or
Google answers `redirect_uri_mismatch` on its own domain with nothing in FlowOS to explain it.
**This is exactly what #5791 found on staging**: `https://staging.mykhalchenko.org/connect/integrations/google-calendar/callback`
was never added, because until this section existed nothing named it as something to register —
this guide predated the feature. **Register both callback paths above, for every stage that has a
`GoogleOAuth` client configured, before relying on either connect flow.**

---

## Step 4 — Required configuration keys (names for the app)

Bound by `PlatformInfrastructureExtensions.AddSocialProviders`, which reads the
`Auth:Social:Google` section — **not** a `Google` section:

```
Auth__Social__Google__ClientId      = <oauth client id>
Auth__Social__Google__ClientSecret  = <oauth client secret>       # SECRET
```

The canonical name, kind and per-stage storage for every deploy variable — this one included —
lives in [`deploy-env-reference.md`](deploy-env-reference.md); set it there rather than
restating the name elsewhere. Local dev: gitignored `.env` / `dotnet user-secrets set
"Auth:Social:Google:ClientId" "<id>"` (and `ClientSecret`); the downloaded `client_secret.json`
itself stays out of the repo either way.

There is no `Auth:Social:Google:RedirectUri`, `:Scopes` or `:Calendar:Enabled` key: the redirect
URI is fixed by the handler's `CallbackPath` (`/signin-google`, above) and the sign-in scopes
(`openid`, `email`, `profile`) are hardcoded in `AddSocialProviders`, not configurable.

**Calendar sync (Step 2) is a separate `GoogleOAuth` section**, bound in both the Integrations and
Practitioner Infrastructure projects from the same config keys:

```
GoogleOAuth__ClientId          = <oauth client id>            # can be the SAME Cloud project as sign-in, a DIFFERENT OAuth client
GoogleOAuth__ClientSecret      = <oauth client secret>         # SECRET
GoogleOAuth__RedirectBaseUrl   = <optional scheme+host override>
```

Without the first two, both Calendar-connect endpoints redirect back to their own settings tab with
`...=unconfigured` rather than sending an empty `client_id` to Google. See the *Calendar Connect
callback URIs* section above for which paths must be registered against this client, and
`deploy-env-reference.md` for the canonical per-stand storage.

---

## Step 5 — SDK / integration notes (.NET 10, Blazor)

- **Sign-in**: use the standard ASP.NET Core Google authentication
  (`Microsoft.AspNetCore.Authentication.Google`) — configure with `ClientId` /
  `ClientSecret`, it handles the OAuth code flow and the `signin-google` callback.
  This is the simplest path for "log in with Google".
- **Calling Google APIs (Calendar)**: use the official Google .NET client —
  `Google.Apis.Auth.AspNetCore3` (provides `IGoogleAuthProvider`,
  `RequireScopesAsync`, incremental consent) + `Google.Apis.Calendar.v3`. The
  auth provider yields a short-lived `GoogleCredential` per request — **don't store
  it**; persist the long-term **refresh token** server-side (encrypted) if you need
  offline access (e.g. background calendar sync).
- Architecture fit: Google sign-in belongs to **Platform/Identity**; Calendar sync
  is a **Scheduling**-adjacent concern and should sit behind an interface (a
  calendar-port the Scheduling module emits to), like the Telegram channel adapter
  — keep Google SDK types out of the domain (no cross-module leak, ITenantOwned
  respected).
- Token storage: refresh tokens are credentials → encrypted at rest, per-user
  (and per-tenant if multi-tenant). Treat as personal data under the GDPR stance.

---

## Step 6 — Security checklist

- Client secret + refresh tokens **server-side only**; never in browser, repo,
  logs. Use client-secret **rotation** if one leaks (add new, migrate, disable old).
- **Least-privilege scopes**; request sensitive ones (Calendar) **incrementally**
  at point of use, not at sign-in.
- Redirect URIs **exact-match**, https everywhere except localhost.
- Keep the downloaded `client_secret.json` out of the repo (gitignore).
- Validate the `state` parameter (CSRF) and the `id_token` signature/audience on
  sign-in (the ASP.NET Google handler does this for you — don't hand-roll).
- Store only needed profile fields; refresh tokens encrypted at rest.
- Plan for **Google verification** lead time if using Calendar/Gmail publicly;
  until then restrict to test users.

---

## Tenancy model — decide alongside payments & Telegram (OPEN)

Same architectural axis as LiqPay keys and the Telegram bot:

1. **Platform-level (simplest, suggested for MVP):** one FlowOS Cloud project +
   OAuth client. All sign-in flows through FlowOS's Google client; users grant
   consent to "FlowOS". Calendar events are written via FlowOS's app identity using
   each user's own refresh token. One credential set in platform config.
2. **Per-studio:** each studio brings its own Google project/client (white-label
   "sign in / calendar by studio"). Far more management (per-tenant client_id/
   secret, encrypted, plus each needs its own verification) and rarely worth it.
   Almost certainly NOT needed — Google integrations are a good place to stay
   platform-level even if payments/Telegram go per-studio.

**Recommendation:** keep Google integrations **platform-level** regardless of the
LiqPay/Telegram decision — per-studio Google projects add disproportionate
verification/management cost. Confirm with the Identity/Scheduling domain owner.

---

## Address suggestions do NOT need Google at all (#3529 — read this before buying a key)

**Owner decision, 2026-08-02: a Maps key was judged not worth its cost**, so Studio Settings address
suggestions default to **Photon** — komoot's open-source geocoder over OpenStreetMap data. It needs no
key, no account and no billing card, and it is live by default:

```
Geo__SuggestionProvider = photon          # default; `google` switches to the section below
Geo__Photon__BaseUrl    = https://photon.komoot.io
```

Two things worth knowing before choosing between them:

- **Photon is stronger on security, not just cheaper.** It is a plain `fetch` against a JSON endpoint,
  so the CSP opens `connect-src` only — no third-party script executes in the FlowOS origin. The Google
  path requires `script-src` as well, because the Maps JS API loads and runs Google-served code here.
- **Photon's public instance is fair-use with no SLA.** Fine for current volume; for production traffic,
  self-host Photon or use a paid instance and point `Geo__Photon__BaseUrl` at it. That is a config
  change, not a code change.

Google remains the better ranker for some queries, and switching to it is one setting plus the key
below. Everything else — what a selection stores, what free text does, the menu, the invariants — is
identical either way. **Attribution follows the provider automatically** (© OpenStreetMap contributors
vs Powered by Google); do not hardcode one.

The **embedded map** on the public studio page (#3518) is a separate feature with its own gate and
still needs the Google key below. Suggestions and the map are independent — you can have either alone.

---

## Maps Platform — API key (the one credential here that is NOT OAuth)

Everything else in this guide is a per-user OAuth grant, because the resource
(a mailbox, a calendar) belongs to a specific Google account. Maps has no such
resource: Maps JS/Embed, Places, Geocoding and Directions are stateless calls
billed to a Google Cloud project and identified by an **API key**. So there is no
consent screen, no scope list, and no verification step — and correspondingly, the
key **is** the security boundary. Owner ruling and the full rationale:
`docs/architecture/google-integration-blueprint.md` → *Maps Platform Key Posture*.

### Get the key (Google Cloud Console)

1. console.cloud.google.com → the **FlowOS** project (same project as sign-in).
2. **Billing must be enabled on the project.** Maps Platform refuses to serve
   without it — an unbilled project returns an error the user sees on the page,
   not a quiet degradation. There is a recurring free monthly credit that covers
   development volume comfortably; the card is required regardless.
3. **APIs & Services → Library** → enable exactly what is in use today:
   - **Maps Embed API** — the public studio map (#3518).
   - **Places API (New)** — address autocomplete in Studio Settings (#3519).
   - **Maps JavaScript API** — the loader the autocomplete widget runs on.

   Do **not** enable Geocoding or Directions on this key yet; they are server-side
   and take a *different*, IP-restricted key (#3520 / #3522).
4. **APIs & Services → Credentials → Create credentials → API key.**
5. Open the new key → **Application restrictions → Websites** and add the FlowOS
   origins, nothing else:
   - `https://flowos.org/*` (and any other production hostname)
   - the staging hostname
   - `http://localhost:5000/*` for local development
6. **API restrictions → Restrict key**, and tick only the three APIs from step 3.
7. Copy the key. Name it something like `flowos-browser-maps` so the next person
   can tell it apart from the server key that will follow.

### Why shipping this key to the browser is fine

It is a **browser** key and it is meant to be public — the referrer restriction is
what protects it, not secrecy. Any page can read it from the HTML; only a request
whose `Referer` is a FlowOS origin is served. That is also exactly why the
server-side APIs must never reuse it: **Geocoding and Directions do not support
referrer restrictions at all**, so a browser-exposed key calling them would be
usable by anyone who copied it. Those get a separate IP-restricted key.

### Configure it

| Where | How |
|---|---|
| Local dev | `GoogleMaps__BrowserApiKey=...` in your local `.env`, or `dotnet user-secrets set "GoogleMaps:BrowserApiKey" "..."` |
| Staging / production | `GoogleMaps__BrowserApiKey` in the SOPS-encrypted env file, per `docs/operations/deploy-env-reference.md` |

`appsettings.json` ships it **empty on purpose** — do not commit a key there.
Empty means both features are simply off: the public map does not render, the
address row is a plain text field, and the CSP names no Google address (`frame-src` keeps only the
players of YouTube and Vimeo, #14085; `script-src`/`connect-src` are not widened). So an environment with no key is not
broken, it is unconfigured — and nothing on screen advertises a missing feature.

### Verify it works (the key is the only part that cannot be tested without one)

After setting it, restart the app and check both consumers:

- Public map: open `/s/syntez/classes` — the map renders only for a tenant that
  has a **street address**; in the dev seed that is `syntez` alone.
- Autocomplete: `/admin/settings?active=studio` as the studio owner, type at least
  3 characters into **Вулиця та номер будинку** — suggestions appear under the
  field with a *Powered by Google* credit. Picking one fills the city and stores
  coordinates (`platform.tenants.latitude/longitude`); typing over it by hand
  clears them again.
- If suggestions never appear, open the browser console: a rejected key reports
  `RefererNotAllowedMapError` (fix the website restrictions) or
  `ApiNotActivatedMapError` (enable Places API (New)). A CSP violation there
  instead means the key is set but the app was not restarted.

---

## Quick start (dev, sign-in only, today)

1. console.cloud.google.com → create project "FlowOS".
2. Google Auth platform → Branding (app name, support email) → Audience: External,
   *Testing* mode, add your Google account as a **test user**.
3. Data Access → add scopes `openid`, `userinfo.email`, `userinfo.profile`.
4. Credentials → Create credentials → **OAuth client ID** → **Web application** →
   add redirect URI `http://localhost:8080/signin-google` → create → copy
   **Client ID** + **Client Secret**.
5. Put them in local `.env` or user-secrets as `Auth__Social__Google__ClientId` /
   `Auth__Social__Google__ClientSecret` (see `deploy-env-reference.md`).
6. `AddSocialProviders` registers the Google scheme automatically once those two keys are
   present; sign in with your test-user account. (No verification needed for these scopes.)
7. Add Calendar later, incrementally, only when a feature needs it — and budget
   for verification before going public with it.

---

## References (verify against live console when registering)
- Google Auth platform / consent: https://developers.google.com/workspace/guides/configure-oauth-consent
- OAuth for web server apps: https://developers.google.com/identity/protocols/oauth2/web-server
- OAuth scopes list: https://developers.google.com/identity/protocols/oauth2/scopes
- Calendar API scopes: https://developers.google.com/workspace/calendar/api/auth
- .NET auth provider: https://cloud.google.com/dotnet/docs/reference/Google.Apis/latest/Google.Apis.Auth.AspNetCore3.IGoogleAuthProvider
- `docs/architecture/deployment.md` — stages, secrets, health
- `docs/architecture/google-integration-blueprint.md` — architecture blueprint (TRC-GOOGLE-INTEGRATIONS-001, #338)
- `docs/security/social-auth.md` — social auth baseline
- `docs/operations/liqpay-setup.md`, `docs/operations/telegram-setup.md` — sibling guides

---

## Audit 2026-11-12 (G0) — what the Google Cloud console says, read-only

Read in the console by a person's signed-in browser session, project `flowos-503815`, on 2026-11-12. Nothing was changed: no secret, scope, URI or setting. Every line is what the console showed that day; it decays, so re-read before relying on it.

| Area | What the console shows |
|---|---|
| Branding | Verified and shown to users (verification center). App name `FlowOS`, home page on `flowos.in.ua`. The old finding that the consent screen shows a domain instead of the name (#4508/#4511) no longer holds. |
| Audience | **In production**, user type **External**, OAuth user cap **2 / 100** — the cap applies while a requested sensitive scope is unapproved. |
| Data access — registered scopes | One sensitive scope: `calendar.events` («View and edit events on all your calendars»). Non-sensitive list empty (sign-in scopes are not listed), restricted list empty. The justification field is 988 / 1000 characters; a demo-video link is present. |
| Verification of data access | **Under review** by Google's Trust and Safety team. Passed: homepage requirements (reviewed 5 Nov 2026), branding guidelines (5 Nov), request minimum scopes (28 Aug). **Open, 2 items** — see below. |
| OAuth clients | Two web clients: `flowos-prod` (created 16 Aug, last used 12 Nov) and `flowos-staging` (created 10 Aug, last used 9 Nov). No client for local development or the demo stand. |
| Redirect URIs | Each client carries the same three paths on its own host: `/signin-google`, `/connect/practitioner-google-calendar/callback`, `/connect/integrations/google-calendar/callback` — matching the two connect endpoints and the sign-in handler in the code. The registration gap of #5791 is closed on both clients. JavaScript origins: none. |
| Client secrets | Each client has **two enabled secrets** (created 2 Sep and 9 Sep); the console warns that more than one raises the risk. Which of the two the running app uses was not checked that day; it was checked on 2026-12-09, see «Console and secrets, 2026-12-09» at the end. |

### What Google is waiting for — the two open items

1. **Privacy policy requirements** (last reviewed 5 Nov 2026). The policy: does not state with whom Google user data is shared, transferred or disclosed; does not specify data-protection mechanisms for sensitive data; does not say how long Google user data is kept or how it is deleted. All three are changes to the public privacy policy text, not to the product.
2. **App functionality** (last reviewed 28 Aug 2026). The demo video does not sufficiently demonstrate the app's functionality. The console's own advice for recording it: use a staging environment or a separate test project rather than deploying the unverified scope to production traffic.

Both items are the owner's to resolve; Google continues the review once they are, by reply on the email thread with Trust and Safety.

### Not checked in this pass

The calendar connect on production with an ordinary account (lesson of #5629); the text of the live privacy policy; the content of the demo video; which of the two secrets is in each stand's configuration; why both clients show a warning mark in the list (answered 2026-12-09, see the last section); enabled APIs and their quotas; Search Console ownership of the domain; the console's Settings page.

### Walk of the practitioner calendar connect on staging, 2026-11-12 (pattern B, in progress)

Account: a review account (DEC-401) given a teacher role (yoga, a public page, Kyiv). Seen so far: `/settings?active=google-calendar` shows «Google Календар — Стан: Не підключено — Підключити», and the link goes to Google with `scope=calendar.events` only, `access_type=offline`, `prompt=consent`, the staging client and the registered `/connect/practitioner-google-calendar/callback` — no `redirect_uri_mismatch`. Google's account chooser names the app «FlowOS» with its logo (branding verified). **Finding:** the list of settings categories on `/settings` for this teacher shows only the «Акаунт» group; the «Google Календар» category is reachable by its direct address but is not in the list. The consent itself and everything after it (callback, connected state, disconnect, reconnect) are not yet walked.

**Result of the walk (staging, same day).** Consent given by the owner on the Google screen; the callback exchanged the code (`oauth2.googleapis.com/token` answered 200) and redirected with `gcal=connected`; the settings page then showed «Підключено» with a «Від'єднати» action. Not yet walked: disconnect, reconnect, an expired or revoked token.

**Finding — pattern B pushes nothing for a teacher with no studio.** A class was then created by that teacher (yoga, tomorrow 20:00, an address, no space): the calendar shows it, and the staging log shows **no** call to the Google Calendar API afterwards. The reason is in the code, not in the connection: `SlotInstructorAssignedPractitionerCalendarSyncHandler` returns at once when the slot's `TenantId` is null (venue-less slot, #4952/DEC-109), because the whole push path looks the instructor up in a studio roster. So the independent teacher — the person pattern B exists for under the person-first model — gets a connected calendar that never receives a class. A pattern-B push for a studio-less slot needs its own path, keyed by the practitioner and not by a tenant. Measured on one class on staging; a class in a studio was not compared.

**Second finding, same class creation.** The log carries an error from `BookingOpenedStudioAnnouncementHandler` — «Outbox message … carries no readable TenantId/SlotId; announcement ClassScheduled cannot be composed» — for the same studio-less class. Not a Google matter; recorded because the cause is the same missing tenant.

**Disconnect (staging, same day).** «Від'єднати» answers «Google Календар від'єднано», the state returns to «Не підключено», and the log shows `POST oauth2.googleapis.com/revoke` answered 200 — the token is revoked at Google and not only forgotten locally. Reconnect starts the same redirect (`prompt=consent`, so Google asks again); its result is the next line.

**Reconnect (staging, same day).** After the revoke the same redirect asked for consent again, the code exchange answered 200 and the page showed «Підключено» — the connect, disconnect, reconnect cycle of pattern B works end to end on staging. Still not walked: a revoked or expired token on a connected account, pattern A (the studio calendar, which has no settings surface yet — #7978), and any of this on production.

### Sensitivity of the v2 scopes, read in the console 2026-11-13 (G3, #10257)

Read-only, on «Data access → Add or remove scopes», filtered by `calendar`, nothing saved. Google marks `calendar.app.created` («Make secondary Google calendars, and see, create, change, and delete events on them»), `calendar.freebusy` («View your availability in your calendars») and `calendar.events.freebusy` («See the availability on Google calendars you have access to») with **no lock** — they are non-sensitive. `calendar.events` (the scope registered today), `calendar.events.owned`, `calendar.events.readonly`, `calendar.readonly`, `calendar.calendars` and `calendar.settings` carry the lock. **Consequence for the decision:** the secondary-calendar «FlowOS» with `calendar.app.created` + `calendar.freebusy` needs no sensitive-scope verification at all; the open verification items (privacy text, demo video) stay for the scopes that remain sensitive until the connection is moved off `calendar.events`. Not yet measured: whether a non-sensitive-only app still shows the unverified-app screen for the 100-user cap (it does not for non-sensitive scopes per Google's documentation — a claim to confirm on staging after the scope change).

### Scope decision for the personal calendar, 2026-11-13 (G3 layer 2, #10257)

A new connection (pattern B, `/connect/practitioner-google-calendar`) asks for `calendar.app.created` and `calendar.freebusy` instead of `calendar.events`. After the callback FlowOS creates a secondary calendar «FlowOS» on the person's account (`PractitionerIntegration.FlowOsCalendarId`) and writes classes only there; availability is read as free/busy from the primary calendar, so no event title, attendee or place is ever readable. A connection made earlier keeps `calendar.events` and the primary calendar (`UsesAppCalendar = false`) — nothing is migrated without the person's own reconnect; reconnecting (which already asks for consent again) moves it. A sync record remembers the calendar its event was written to (`GoogleCalendarId`, null = primary), so a cancel after the move still deletes from the right place. Pattern A (the studio's shared calendar, `/connect/integrations/google-calendar`) is unchanged and still asks for `calendar.events`; moving it is not part of G3. **For the console:** add `calendar.app.created` and `calendar.freebusy` to «Data access» (both non-sensitive); `calendar.events` stays while pattern A and older connections use it.

**Correction to the finding of 2026-11-12 above (G3 layer 3, #10257).** The «Google Календар» category is not missing from the settings list: since the menu owns the role groups (D52), the plain `/settings` list shows only the account group by design, and the teacher's categories are listed under `/settings?place=teach` (`SettingsList.TeachPlaceRows`, board `SettingsPlaceTeach` shows the row) — reached from «Меню → Викладаю → Налаштування». The live check of that path with the review account is part of the staging walk that follows the deploy. The booked-class «Додати в календар» (Google link and `.ics`, board `BookedSheetSaveAsCalendar`) was built in #9239 and needs no new layer.

**Privacy policy (same layer).** `privacy-policy.uk.md` / `.en.md` now name the two new scopes and the secondary calendar, say that older connections and the studio's shared calendar still use `calendar.events`, carry the Google API Services User Data Policy Limited Use statement, and say that the «FlowOS» calendar stays in the person's Google account after disconnect while the stored tokens and the busy ranges are deleted. **Found while writing it:** `PractitionerCalendarBusyBlockRepository.ReplaceWindowAsync` replaces only the window from «now» forward, so busy ranges that have already passed are never purged until the connection is revoked — the text does not promise a shorter retention than that. A purge of past ranges is a separate, small change.

### Walk of the personal calendar v2 on staging, 2026-11-13 (G3, #10257)

Build `847e2d616` on staging, review account `google.review` (a teacher with no studio), reconnected by the owner on the Google consent screen after disconnecting the older connection; the two scopes `calendar.app.created` and `calendar.freebusy` were registered in «Data access» first (both non-sensitive; saving asked to confirm that it updates the pending verification request, and it was confirmed). Read from the web container's log: the callback exchanged the code (`oauth2.googleapis.com/token` 200) and `POST /calendars` answered 200 — the secondary calendar «FlowOS» was created right after the callback; the pull job's availability read is `POST /freeBusy` 200; a class created by the teacher with no studio (Yoga, 14 Nov 02:00, an address) produced `POST /calendars/<FlowOS calendar>/events` 200, and cancelling it `DELETE …/events/<id>` 204 on the same calendar — nothing was written to `primary`. The settings category «Google Календар» is listed under `/settings?place=teach` and shows «Підключено». **Not seen by me:** the consent screen itself (the owner clicked it) and the calendar as Google shows it to the person; **still open for G3:** the demo video on staging and the single verification submission (owner).

### Scope decision for the studio's shared calendar, 2026-11-13 (G3b, #10278)

Owner decision: no sensitive scope. A new studio connection (pattern A, `/connect/integrations/google-calendar`) asks for `openid` and `calendar.app.created` only. After the callback FlowOS creates a secondary calendar «FlowOS» on the account (`ExternalAccount.FlowOsCalendarId`, `UsesAppCalendar = true`) and writes the studio's classes only there; the health probe pings that calendar. A sync record remembers the calendar its event went to (`TenantCalendarSyncRecord.GoogleCalendarId`, null = primary), so update and cancel go to the right place. A connection made before G3b keeps `calendar.events` and the primary calendar (`UsesAppCalendar = false`) until the studio reconnects; an event written before a reconnect is not migrated, and its update or cancel after the reconnect can fail with the new token. The privacy policy (uk, en) now says the studio's calendar uses `calendar.app.created` and that no scope the platform asks for is sensitive.

**For the console (owner):** after the build with G3b is on production and no one needs the old grants, remove `calendar.events` from «Data access» (saving asks to confirm that it updates the pending verification request), so the registered list holds only non-sensitive scopes, and record the state of the verification request here. Until the staging walk below is done, this is not recorded as done.

### Finding from the first walk on staging, 2026-11-13 (G3b, #10278)

A space administrator connected the studio calendar on staging: the code exchange answered 200 and `POST /calendars` 200 created «FlowOS» (`external_accounts`: `is_connected`, `uses_app_calendar`, calendar id stored). A class created afterwards produced **no** Google call and no `tenant_calendar_sync_records` row. Cause, read from the staging database and the code: `integrations.tenant_integrations` was empty — nothing in `src/` ever created a `TenantIntegration` (only tests did), and `ActivateTenantCalendarSyncHandler` has no caller (#7978, the settings switch, is not built), so every sync handler returned at its first line, and a disconnect found no integration to disable. The studio calendar (pattern A) had therefore never synced end to end. Fix: connecting Google/CalendarSync now creates and activates the `TenantIntegration` (a reconnect re-activates it, a degraded one recovers); the settings row stays as the board shows it («Підключено» / «Відключити») with no extra switch, so #7978's switch is no longer needed for the sync to work. A connection made before this fix has no integration row until it is connected again.

### Walk of the studio calendar on staging (G3b)

*To be filled in after the deploy:* space administrator account, consent screen shows only the non-sensitive permission, `POST /calendars` 200, `POST …/events` 200 on a class, `DELETE …/events/<id>` 204 on its cancel, nothing written to `primary`.

### Business Profile API access request (G4, #10258)

The Business Profile APIs give a new Cloud project **zero quota until Google approves an access request**, and approval takes weeks, so the request is filed before any code. The owner files it from the Cloud project (`flowos-503815`) through Google's Business Profile API access form; an agent cannot file it and does not hold the account. Draft of what it says (every line below is a fact about FlowOS or a plan the architecture file already records; nothing here is filed yet):

- **Who:** FlowOS, a platform where a space (studio, a place a teacher rents or runs) and its teachers keep a public page, a schedule and bookings. A space owner connects **their own** Business Profile; FlowOS never reads or writes a profile its owner did not connect.
- **Use:** (1) on the owner's confirmation, copy the profile's **name, address and phone** onto the space's FlowOS page; (2) set the profile's booking link to the space's FlowOS page `https://flowos.in.ua/s/{slug}`; (3) later, show the profile's reviews on that page. Scope requested: `business.manage`, only for these calls.
- **Not done:** no posting on the owner's behalf, no bulk access to profiles the owner did not connect, no resale of the data. Imported fields stay on the space page until the owner changes or removes them, and disconnecting deletes the stored tokens.
- **Where it is shown:** `Налаштування → Інтеграції → Бізнес-профіль Google` and the row «Взяти з Google» on the space page contacts sheet (boards `IntegrationsGoogleBusiness*`, `SpaceEditSocialGoogle`).

**Reference of the filed request: _not filed — the owner records the date and the reference here._** Google's stated conditions (profile verified for 60+ days, a clear use case) are checked against the profile the owner files from, which this file does not know.

**Open until measured:** whether Place Actions accepts a FlowOS link as the booking link, and whether the API terms allow keeping the copied name, address and phone on the space page (Maps/Business Profile terms on storing copied data — the import only copies after the person confirms). Record the result of both here when they are known.


### Connecting the space's Business Profile — what the console needs (G4 layer 2, #10258)

`/connect/integrations/google-business/start` asks for `openid` and `https://www.googleapis.com/auth/business.manage`, `access_type=offline`, `prompt=consent`; the callback is `/connect/integrations/google-business/callback` and stores the tokens as `ExternalAccount` (Google / `BusinessProfile`) and activates a `TenantIntegration`, the same shape as the studio calendar. Both legs answer 404 until `Release.Integrations.GoogleBusinessProfile` is on (on at staging; off in production until Google approves the API access request). **For the console (owner), before the staging walk:**

1. Add `https://<staging host>/connect/integrations/google-business/callback` (and the production one when the flag goes on) to «Authorized redirect URIs» of each OAuth client — Google answers `redirect_uri_mismatch` otherwise (the lesson of #5791).
2. Enable the Business Profile APIs for the project and add `business.manage` to «Data access». **It is a sensitive scope**, so it joins the verification request; until it is approved a non-test user sees the unverified-app screen and the 100-user cap applies. Record here what the console shows when it is added.

**Not walked:** the connect with a real Google account and a real profile (the API quota is zero until the access request is approved, so even a connected profile cannot be read yet). The endpoints are covered with a fake token exchange (`IntegrationsGoogleBusinessConnectEndpointTests`).

### Import and the booking link (G4 layer 3, #10258)

What the code does once a profile is connected (all behind `Release.Integrations.GoogleBusinessProfile`):

- **Read:** `GoogleBusinessProfileClient` calls Account Management (`accounts`), then Business Information (`{account}/locations?readMask=name,title,storefrontAddress,phoneNumbers`) for the first location; an expired token is refreshed once (`GoogleBusinessProfileService`). The sheet «Взяти з Google» offers **name, address, phone** — the space has no opening-hours or website field, so those two are not imported (owner question open since PR #10346). Each field is a switch; only the chosen ones are written, through the same commands the space settings use. Taking the address clears the old pin and the address note (a pin on a new street would be wrong).
- **Booking link:** right after the connect callback, `POST mybusinessplaceactions.googleapis.com/v1/{location}/placeActionLinks` with `placeActionType=APPOINTMENT` and `https://<public origin>/s/{slug}`. Best effort: if Google refuses (zero quota, no profile), the connection stands and settings say the link was not changed (`booking=failed`).
- **Result of the two open questions — NOT recorded yet.** Whether Place Actions accepts a FlowOS link as an appointment link, and whether Google's terms allow keeping the copied name/address/phone on the page, can only be answered after Google approves the API access request. The REST shapes above follow Google's reference and are pinned by `GoogleBusinessProfileClientTests` against a scripted handler, **not** against the live API. Record the outcome here after the first call with real quota.

### Meet links — what is built and what is not (G5, DEC-406, #10259)

Layer 2 added to `IGoogleCalendarAdapter` two calls that nothing uses yet: `InsertEventWithMeetAsync` (the event is created with `conferenceData.createRequest`, type `hangoutsMeet`, `conferenceDataVersion=1` in the URL) and `GetMeetUrlAsync` (only the `conferenceData` field of the event). The link is read from the `video` entry point once the conference status is `success`; while it is `pending` the insert returns the event with no link (creation is asynchronous), and the link is read later. A refusal keeps its HTTP status (`GoogleCalendarApiException`) so a caller can fall back to a plain event. Pinned by `GoogleCalendarMeetAdapterTests` against a scripted handler.

**Not verified — the point of this layer:** whether the non-sensitive scope `calendar.app.created` lets an event in the app-created calendar carry `conferenceData`. Google's scope page describes it as «make secondary calendars, and see, create, change and delete events on them» and says nothing about conferences; the create-events guide names no scope for it either (it uses `calendar`). The only answer is one real call: connect a teacher account on staging (scopes `calendar.app.created`, `calendar.freebusy`), create an online class once the wiring layer is in, and record here the status Google returns. **If it refuses (403), the item goes back to the owner** — a broader scope would be a sensitive one (DEC-406 item 2); it is not added on the agent's own.

### Meet on `calendar.app.created` — measured 2026-11-14 (G5, DEC-406, #10259)

The question the adapter layer left open is answered by a real call. Google OAuth Playground, scope `calendar.app.created` only (a consent screen showing just «create secondary calendars and manage events on them»), the account `flowos.admin`, Calendar API v3 called from the browser with that token:

| Call | Result |
|---|---|
| `POST /calendars` («FlowOS Meet probe») | 200 |
| `POST …/events?conferenceDataVersion=1` with `conferenceData.createRequest` (`hangoutsMeet`) | **200, status `success` at once**, one `video` entry point on `meet.google.com`, a `conferenceId` |
| `GET …/events/{id}?fields=id,conferenceData` | 200, same, `success` |
| plain event, then `PATCH …?conferenceDataVersion=1` with the Meet request | **200, `success`** — a Meet can be added to an event that already exists |
| full-resource `PUT` of that event (no `conferenceData`, no `conferenceDataVersion` — what the class push does on every change) | 200, **the conference is kept, the same `conferenceId`** |
| `DELETE /calendars/{id}` | 204 (the probe calendar is gone); the playground grant was revoked (200) |

So **the non-sensitive scope is enough** — no sensitive scope is needed for Meet links — and the creation was synchronous here (the adapter still handles `pending`). Not measured: what a student who is not invited meets in the room (needs a second account) — the Calendar response does not carry the room's access setting. That is the second question of the owner («надо смотреть») and stays for the staging walk. One account, one day: re-read before relying on it.


### Walk of the Google Meet link on staging (G5, DEC-406, #10259, layer 5)

**First run, 2026-11-14 (build `4f462cae0`, the first design — class saved as a draft, then a worker).** What was seen, and why the design changed:

- Preconditions read from the container: build `4f462cae0` deployed; `Release__Integrations__GoogleMeetLink` and `…GoogleBusinessProfile` both `true`.
- The wizard lives at `/admin/schedule/new`, **not** `/practitioner/events/new` (that is the flat form for a class with no studio, which has no Meet and asks for Pro for «Онлайн»). The earlier checklist named the wrong route.
- `google.review` (a teacher with **no tenant**, `AspNetUsers.tenant_id` null) was shown no Meet choice: the wizard loads it only for a person with a tenant and saves only classes with a tenant. A teacher with no space does not reach the wizard at all — not covered by this feature (decided separately).
- With a host that has a space and a Google connection (connect: the callback exchanged the code, `POST /calendars` 200 created the calendar «FlowOS»): step «Де» → «Онлайн» showed **the two-way choice, «Google Meet» selected by default, no link field, the note**; switching to «Своє посилання» showed the field «Адреса посилання» and back again showed the note. As the boards.
- **«Створити заняття» with Google Meet failed**: first back to step 1 asking for a discipline (the final pass asks for one even for what would be a draft), then, with a discipline, «Сталася неочікувана помилка» — the log: `23514 … violates check constraint "ck_schedule_slots_online_link"`. The database refuses an online class with no link **even as a draft** (`(format IN ('Online','Hybrid')) = (meeting_link IS NOT NULL)`), contradicting the domain comment. Nothing was created. This is why the link is now made before the class (design note §2, DEC-406's amendment).

**Second run — to be filled in after the revision is deployed.** It proves what no test covers: the real insert with Meet, the class created with the link, the event recorded as synced, and the one unmeasured fact — what a student who is not invited meets in the room. Nothing below is recorded as done until it was seen.

**Before it starts (read each, do not assume):** the flag `Release__Integrations__GoogleMeetLink` is **off at staging by the owner's word until this walk is recorded** — it is switched on for the walk only (an environment override on the stand) and the result is written here before it is left on; the build contains the revision (`flowos status` → «staging deploy» at or after its merge commit); `Release__Integrations__GoogleMeetLink` is `true` in the container (`ssh flowos podman exec flowos_web_1 printenv Release__Integrations__GoogleMeetLink`); a **host with a space** is signed in at staging and has Google connected (`/settings?place=teach` → «Google Календар» «Підключено»); and a second Google account that is neither the host's nor invited exists for step 7.

| # | Do | Expect | Record |
|---|---|---|---|
| 1 | `/admin/schedule/new`, a title, a discipline, one day, step «Де», «Онлайн» | the two-way choice, **Google Meet selected**, no link field, the note «Посилання створимо в Google Календарі, коли ви збережете заняття. Воно з'явиться в занятті.» | screenshot 390 and 1440, light and dark |
| 2 | Pick the instructor (the person who has Google connected) and finish with «Створити заняття» | within a few seconds the class is created and the person lands on the schedule; **booking is open** | seconds it took |
| 3 | The class's page as the host | the class is online; **no link text on the page** unless the join window is open (DEC-163) | what is shown |
| 4 | The host's Google Calendar, calendar «FlowOS» | **one** event for the class with a Google Meet link | the count of events for the class: must be 1 |
| 5 | Wait 10–15 s (two drain ticks) and read the calendar again | still **one** event (the class's own push inserted under the same event id and got 409, read as «already made») | the count again — a sanity check only, the id makes a second event impossible |
| 6 | Book the class as a student; open the booked sheet in the join window (move the class to start in 25 minutes beforehand if needed) | the join link appears and opens Google Meet | what the student sees |
| 7 | **Open the Meet link in the second Google account (not invited, not the host)** | **the unmeasured fact:** does it ask to join (the host admits) or walk in? write the exact screen text | decides whether the wizard carries a line about it |
| 8 | «Чернетка» instead of «Створити» with Google Meet | a **draft** is created carrying the link; one event in the calendar; publishing it later adds **no** second event | the counts |
| 9 | Choose «Своє посилання», paste a link, finish | the class carries the pasted link; **no Google event is made** | the calendar unchanged |
| 10 | Disconnect Google for the host, start a class | the choice is locked with «Щоб створювати посилання Google Meet, підключіть Google Календар у налаштуваннях.» and «Своє посилання» is the only way | screenshot |
| 11 | Failure path: with Google connected, revoke the app's access at myaccount.google.com/permissions, then finish a class with Google Meet | **no class is created**; one line says the link could not be made and offers «Своє посилання»; no orphan event | the line, the calendar |
| 12 | A **series** (two or more days) online | no Google Meet choice, the link field alone | screenshot |
| 13 | A class for an instructor not linked to a platform identity, Google Meet chosen | one line says the instructor must be linked; nothing is created | the line |

**Read from the web container's log** (`ssh flowos podman logs --since 15m flowos_web_1`), never invent them: `POST …/calendars/<id>/events?conferenceDataVersion=1` 200 for the insert (the link itself is never logged); `403`/`400` on it for a refusal; `DELETE …/events/<id>` 204 when a created event was taken back out. Count events in the calendar by eye, not from the log.

**Passes when:** steps 2–5 end with one class carrying a link, one event, still one after publishing and after two drain ticks; step 7 is written down in the room's own words; steps 9–13 behave as written; no log line carries a link. **Fails and goes back to the owner when:** Google answers 403 on the insert; the event is made twice; a class is created with no link or a link with no class; an event is left behind by a refused or failed save.

**Not covered:** a teacher with no space, the cleanup of an event when a class is deleted later, a series, production (the flag is off there).

**Second run — recorded 2026-11-14 (staging, build `06b28cdc6`, flag `true` in the container; host with a space, Google connected as the host's account).** Only what was seen is written here.

| Step | Seen |
|---|---|
| 2 | A class «Оп давай давай» (online, 18 Nov 15:00) was created with «Google Meet»; the create call to Google took 0.9 s (`POST …/events?conferenceDataVersion=1` → 200). Seconds to the schedule page: not recorded. |
| 4 | In the host's Google account the class has a **Meet event in one calendar «FlowOS»** (with «Присоединиться в Google Meet», the link not copied here) **and a second event, without Meet, in another calendar also named «FlowOS»**. The Meet event has the class's own id (`f77c6bd2…` = the class id), recorded Synced in `practitioner_calendar_sync_records` 0.1 s before the second insert. |
| 5 | After the first minutes no further write to the Meet calendar: the Meet event is **one**, not two. |
| log | No `meet.google` text in the container log. |

**The second event is not a duplicate of the Meet event, and the owner accepted it as it is (2026-11-14).** It is made by the studio-level Google Calendar sync (`SyncSessionToCalendarCommand`, the tenant's connection), a separate feature that existed before the Meet link, into the studio's calendar; it carries no link (DEC-163). The account of this walk holds both calendars, so the person sees the class twice; that is a property of having both connections in one Google account, not of the Meet order. Two calendars with the same name «FlowOS» in one account is noted as a naming question, not a defect of this walk. The criterion «one event in the calendar «FlowOS»» is therefore read as «one Meet event, and no second event of the personal sync».

**Step 7 — what a person who is not invited meets (2026-11-14).** The Meet link was opened from the Calendar event in the browser pane, signed in as `flowos.admin@gmail.com` — an account that is neither the host nor on the event. The pre-join screen read «Готовы присоединиться?» with the single button **«Присоединиться»**, and no «Попросить о присоединении» — that is, a signed-in account that merely has the link is offered to **join directly, with no admission by the host**. Not pressed: nothing was joined, no request was sent. Not measured: a person who is **not signed in to Google** at all, and whether the host's own Workspace/organisation settings change this (the host here is a personal Gmail account). This is the observed fact the owner asked for («надо смотреть», DEC-406 answer 2); whether the wizard carries a line about it, and a board for it, is the owner's decision.

**Step 1 (seen in the wizard on staging, 2026-11-14):** under «Онлайн» the two-way choice «Своє посилання | Google Meet» with **Google Meet selected**, no link field, the note «Посилання створимо в Google Календарі, коли ви збережете заняття. Воно з'явиться в занятті.» Screenshots at 390/1440 and in both themes: not taken.

**Step 8 — «Чернетка» with Google Meet (staging, 2026-11-14, class «Walk step 8 draft», 24 Nov 15:00).** The draft was created online carrying a link; the only Google write was one `POST …/events?conferenceDataVersion=1` to the host's Meet calendar, and the sync record is Synced under the class's id. The host's account showed **one** Meet event for it. **Publishing the draft («Відкрити») made no further write to the Meet calendar** — no second Meet event, no 409 needed; the only write was the studio-level sync's event in the other calendar (no Meet), the same accepted pair as in the first class. Result: one Meet event before and after publishing.

**Step 9 — «Своє посилання» (staging, 2026-11-14, class «Walk step 9 own link», 25 Nov 15:00).** The class was created online carrying the pasted link, no conference was requested (no `conferenceDataVersion` on any call). **The checklist's expectation «no Google event is made» did not hold literally:** two ordinary inserts followed, one to the studio-level sync's calendar and one — `POST …/events` without a Meet request — to the host's own calendar «FlowOS», because the personal calendar push (`SlotInstructorAssigned`) syncs every class of a connected, linked instructor, with or without Meet (unchanged behaviour, not part of this change). So the step is read as «**no Meet link is made by FlowOS for a class with its own link**», which held; the sentence in the table is left as written so the difference stays visible.

**Step 12 — a series (staging, 2026-11-14).** With «Онлайн» chosen on a Tuesday repeating for 4 weeks, step «Де» shows **no** «Своє посилання | Google Meet» choice, only the field «Посилання на зустріч». Nothing was saved.

**Step 13 — an instructor not linked to a platform identity, Google Meet chosen (staging, 2026-11-14, instructor «Василь Присів», 26 Nov 15:00).** On «Створити заняття» the page showed one line at the top, «Щоб створити посилання Google Meet, ведучий має бути підключений до FlowOS. Оберіть «Своє посилання».» **Nothing was created** (no class in the database, no write to Google in the log).

**A defect seen on the way, not in this feature:** twice the wizard fell to «Щось пішло не так» when the «Далі» key was pressed faster than the next step drew (the log: `JSException: Unable to focus an invalid element`, from a server-side focus call on an element that had already left the page). It did not reproduce when each step was given a few seconds. It is the wizard's, not Meet's; it is reported to the owner, not fixed here.

**Step 3 — the class as the host sees it (staging, 2026-11-14, «Оп давай давай», 18 Nov 15:00).** The class's sheet in the schedule shows the title, start, length, places and the chips «Відкрито запис» and «Викладач недоступний»; the class is marked online in the list. **No link text and no link in the page's markup** — no `meet.google` string and no external anchor — as DEC-163 requires outside the join window. The chip «Викладач недоступний» is not about the link and was not looked into here.

**Step 6 — the student's join link (staging, 2026-11-14, «Оп давай давай»).** A student booked the class; to open the join window the class was moved by the host from 18 Nov 15:00 to 14 Nov 15:25 (Kyiv), 28 minutes ahead. The student reported, in the owner's words, that the join button was there and the Meet could be joined. The button's exact wording and the room's screen were **not** written down by the person who looked, so only that is recorded; a screenshot of the sheet is not attached. The move wrote one update to the studio sync's calendar and none to the host's Meet calendar — that calendar's event still carries the old time (the personal push has no reschedule on a moved class; not part of this change, noted).

**Step 10 — Google disconnected for the host (staging, 2026-11-14, done at the owner's word).** In `/settings?place=teach&active=google-calendar` «Від'єднати» answered «Google Календар від'єднано.» and the state read «Не підключено». In the wizard, step «Де», «Онлайн»: **«Своє посилання» is selected and the only usable way, the «Google Meet» segment is greyed**, under it the line «Щоб створити посилання Google Meet, підключіть Google Календар у налаштуваннях.», the field «Адреса посилання» below. Nothing was saved. **The host's Google connection on staging is now off** and stays so until the owner connects it again (a fresh Google consent, which only the owner gives); the flag line in the stand's `.env` was left on.

**Step 11 — the failure path with Google's access revoked: not walked, by the owner's decision (2026-11-14).** It needs the host's connection restored with a fresh Google consent and then revoked again at myaccount.google.com/permissions — two consents only the owner can give — and the owner chose to record it as not walked. What stands in its place is the code's own refusal path (a refused or failed Google call creates nothing, shows one line and takes an already-made event back out), covered by `GoogleMeetClient` and seen once on staging in step 13 for an unlinked instructor; **the case of a revoked grant itself was never observed.**

**The walk is closed with this record.** Walked and recorded: 1, 2–5, 3, 6, 7, 8, 9, 10, 12, 13. Not walked: 11 (owner's decision). Left for the owner: whether the wizard carries a line about who can join by the link (step 7), and the staging stand's flag line (`Release__Integrations__GoogleMeetLink=true` in the stand's `.env`, added for this walk; the Google connection of the host is off, see step 10). Steps 10 and 11 change the host's Google connection (disconnect, revoke the app's access) and need a fresh consent afterwards, which only the owner can give — they are left to the owner's word. The flag stays on at staging, pinned in the stand's `.env`, until they are recorded; `Closes #10259` goes on the PR that records them.

### Console and secrets, 2026-12-09 (#10254, #10593, #10582)

Read and changed in the owner's signed-in console session (project `flowos-503815`), on production and staging web containers read with masked values (last four characters only; no value printed). What each line rests on is stated, because the console decays and a line about a stand is only as old as its read.

**Which secret each stand holds.** Production (`flowos-prod`): `GoogleOAuth__ClientSecret` and `Auth__Social__Google__ClientSecret` both end `…KOSc` (created 9 Sep); the client id in the container matches `flowos-prod`. Staging (`flowos-staging`): both end `…JVu1` (created 9 Sep); client id matches `flowos-staging`. The other secret of each client (`…3ZNa` on prod, `…q4EI` on staging, both created 2 Sep) is not held by either stand.

**Why the clients show a warning mark.** The console's text: more than one secret increases security risks; disable and delete the old secret once the app is verified to use the new one. Both clients had two enabled secrets, which is the whole cause.

**What was done, with the owner's go.** The two unused secrets were **disabled, not deleted** (reversible with «Enable» on the row). After that the staging stand exchanged an authorization code with `…JVu1` and Google answered 200 (`POST oauth2.googleapis.com/token`). Not re-read afterwards: whether the warning mark has left the client list; whether production still signs in and connects (its container holds the enabled secret, but no production sign-in or connect was run after the change). Deleting the two disabled secrets is not done.

**Data access.** `calendar.events`, the only sensitive scope, was removed from «Data access» and the confirmation «Saving will update your verification request» was accepted. The registered list now holds only `business.manage`, `calendar.app.created` and `calendar.freebusy` — all three listed by the console as non-sensitive, including `business.manage`, which an earlier section of this file calls sensitive (the console's own classification is what the list shows today). Verification Center then read «Verification is not required since your app is not requesting any sensitive or restricted scopes», and Google mailed that the verification request had been cancelled (it follows from the removal). Audience: **In production**, **External**, user cap 2 / 100. Branding stays verified.

**Privacy policy.** The live `/privacy` (v4, 13 Nov) carries the section «Дані користувача Google» and its 25 sentences match `privacy-policy.uk.md` at the production build of that day (searched by the start of each sentence, not a character diff; the English version was not compared). It does not name `business.manage`; earlier connections keep `calendar.events`, which the policy says.

**Walk of the personal calendar on staging, teacher account.** The request carried exactly `calendar.app.created` and `calendar.freebusy`. Log (UTC): `POST oauth2.googleapis.com/token` 200, `POST …/calendar/v3/calendars` 200, `POST …/freeBusy` 200; after «Від'єднати», `POST oauth2.googleapis.com/revoke` 200 and «Google Календар від'єднано.» on the page. The wording of Google's consent screen was seen by the owner only.

**Not walked.** The personal-calendar connect on production with a non-developer account. The studio calendar was reported working on production by the owner; no log was read for it, and the staging walk of the studio calendar (the «To be filled in» section above) is still empty.
