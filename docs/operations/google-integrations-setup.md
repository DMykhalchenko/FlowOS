# Google Integrations — Setup & Credential Guide

Trace ID: TRC-GOOGLE-SETUP-001
Related: deployment.md, cd-spec.md (secret handling per stage), liqpay-setup-guide.md,
telegram-setup-guide.md, Platform/Identity + Scheduling + Notifications modules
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

This guide covers all three but treats #1 and #2 as the realistic ones. **Pick the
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

---

## Step 4 — Required configuration keys (names for the app)

Supply per stage from the secret store, never the repo:

```
Google__ClientId          = <oauth client id>             # not secret, but keep in config
Google__ClientSecret      = <oauth client secret>          # SECRET
Google__RedirectUri       = https://.../signin-google      # must match console exactly
Google__Scopes            = openid email profile           # + calendar.events if used
# Calendar (only if used):
Google__Calendar__Enabled = true|false
```

Per-stage secret storage (aligns with cd-spec.md):
- **Local:** gitignored `.env` / user-secrets; the downloaded `client_secret.json`
  stays out of the repo. Document names in `.env.example` (names only).
- **Staging/Production (cloud, Phase 2):** GitHub Environments secrets per env or
  the server secret store — injected at deploy, never in workflow YAML.

`.env.example` additions:
```
Google__ClientId=
Google__ClientSecret=
Google__RedirectUri=http://localhost:8080/signin-google
Google__Scopes=openid email profile
Google__Calendar__Enabled=false
```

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

## Quick start (dev, sign-in only, today)

1. console.cloud.google.com → create project "FlowOS".
2. Google Auth platform → Branding (app name, support email) → Audience: External,
   *Testing* mode, add your Google account as a **test user**.
3. Data Access → add scopes `openid`, `userinfo.email`, `userinfo.profile`.
4. Credentials → Create credentials → **OAuth client ID** → **Web application** →
   add redirect URI `http://localhost:8080/signin-google` → create → copy
   **Client ID** + **Client Secret**.
5. Put them in local `.env` (`Google__ClientId`, `Google__ClientSecret`,
   `Google__RedirectUri`, `Google__Scopes=openid email profile`).
6. Wire `Microsoft.AspNetCore.Authentication.Google`; sign in with your test-user
   account. (No verification needed for these scopes.)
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
