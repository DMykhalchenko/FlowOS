# Meta (Facebook & Instagram) Integrations — Setup & Credential Guide

Trace ID: TRC-META-SETUP-001
Related: deployment.md, cd-spec.md (secret handling per stage), liqpay-setup-guide.md,
telegram-setup-guide.md, google-integrations-setup-guide.md, Platform/Identity module
Status: Actionable. Grounded in Meta for Developers docs as of 2026-06.
Verify against the live Meta dashboard when you register — the Meta console UI
changes a few times a year and Graph API ships a new version (~v22 now) quarterly
with ~2-year support windows and frequent breaking changes.

---

## Read this first — scope honestly

Facebook and Instagram are **both Meta**, configured in **one app** on
developers.facebook.com. But "integrate Instagram/Facebook" splits into two very
different cost tiers — be clear which you need before spending time:

**Tier 1 — Social login (easy, realistic).** "Log in with Facebook." Identity
only, scopes `email` + `public_profile`. No Business Verification, minimal review.
Comparable effort to Google sign-in. Instagram does NOT offer a general consumer
"login with Instagram" for identity anymore (see below) — so this tier is
effectively **Facebook Login only**.

**Tier 2 — Instagram content / messaging (hard, often not worth it).** Posting to
Instagram, reading media, managing DMs/comments. This requires:
- An Instagram **Business or Creator** account (personal accounts can't — the
  **Instagram Basic Display API reached end-of-life Dec 2024**; there is no
  consumer Instagram identity/login path anymore).
- **Meta App Review** + **Business Verification** for production (beyond ~25 test
  users).
- Ongoing maintenance against quarterly breaking API changes (industry estimates:
  weeks of build + continuous upkeep).

**Recommendation for FlowOS:** do **Tier 1 (Facebook login) only**, if anything,
and treat Instagram content/posting as **out of scope for MVP**. If studios want
to show an Instagram feed on their public page, a lightweight embed or a
third-party aggregator is far cheaper than a first-party Graph API integration.
Reconsider Tier 2 only when there's a concrete, validated need (e.g. auto-posting
class schedules to a studio's IG) — and budget for review + maintenance.

The rest of this guide covers Tier 1 fully and gives the Tier 2 path in outline so
the decision is informed.

---

## Core concepts (Meta platform)

- Everything lives in a **Meta app** (developers.facebook.com → My Apps). One app
  has an **App ID** (public) and **App Secret** (secret → server-side only).
- An app is configured around **use cases** that determine which APIs/permissions
  are available. For login pick **"Authenticate and request data from users with
  Facebook Login"**.
- **OAuth 2.0** flow (Facebook-flavoured): redirect to Facebook Login with App ID +
  redirect_uri + comma-separated scopes → user approves → `?code=` back →
  exchange for a **short-lived user token** (~1h) → exchange for a **long-lived
  token** (~60 days). For plain login the ASP.NET handler manages this for you.
- **App Review / Business Verification**: standard login scopes (`email`,
  `public_profile`) need little/none; anything sensitive (IG content, messaging,
  pages) needs App Review and a verified Business. Until then only **test users /
  app roles** can use it.
- **Redirect URIs** ("Valid OAuth Redirect URIs") must match exactly, per stage.

---

## Step 1 — Create the Meta app (Tier 1: Facebook login)

1. Go to **developers.facebook.com** → register as a developer (and, for anything
   beyond login, you'll later complete **Business Verification** under a Meta
   Business account).
2. **My Apps → Create App.**
3. Choose the use case **"Authenticate and request data from users with Facebook
   Login"** (this is the identity-only path; other use cases pull in heavier
   products you don't need for login).
4. Name the app (e.g. "FlowOS"), attach a Business portfolio if prompted.
5. In the app dashboard: **Use cases → Facebook Login → Settings** (or add the
   Facebook Login product), and:
   - Set **Valid OAuth Redirect URIs** per stage (Step 3).
   - Under permissions, ensure **`email`** and **`public_profile`** are present
     (default for this use case).
6. From **App settings → Basic**: copy **App ID** and **App Secret**.
7. While in development the app is in **Development mode** — add yourself and
   teammates as **app roles / test users** to sign in before any review.

For **production public login**, switch the app to **Live** mode. Standard
`email`/`public_profile` typically don't require full App Review, but Meta may ask
for Business Verification to flip to Live — verify current requirements in the
dashboard (they tighten over time).

---

## Step 2 — Permissions / scopes

**Tier 1 (login):**
```
public_profile   (name, id, profile picture)
email            (primary email)
```
These are the low-friction scopes. Request only these for sign-in.

**Tier 2 (Instagram content/messaging — only if you commit to it):** uses the
**Instagram API with Instagram Login** or **with Facebook Login for Business**,
with an IG Business/Creator account. Typical permissions:
```
instagram_business_basic           (read profile/media)
instagram_business_manage_messages (DMs)        — requires review
instagram_business_content_publish (publish media) — requires review
pages_show_list / pages_read_engagement (if via linked Facebook Page)
```
All Tier 2 permissions need **App Review + Business Verification** for production.
The Instagram Business Account is found via the linked Facebook Page
(`/{page-id}?fields=instagram_business_account`).

---

## Step 3 — App config per environment (Local / Staging / Production)

Like Google (and unlike Telegram), you can use **one Meta app** with **redirect
URIs per stage**, or separate apps per stage for stricter isolation.

- **(Recommended) One app, redirect URIs per stage** — add localhost, staging,
  prod OAuth redirect URIs to the one app. Note: a single app is either in
  Development or Live mode, so a shared app for dev+prod can be awkward once Live.
- **(Cleaner) Separate Meta app per stage** — e.g. "FlowOS (dev)" in Development
  mode with test users, "FlowOS" Live for production. Avoids the dev/live mode
  clash and isolates secrets. **Preferred** if you go to production.

| Stage | Redirect URI (login callback) | App mode | Notes |
|-------|-------------------------------|----------|-------|
| **Local (dev)** | `http://localhost:8080/signin-facebook` | Development | localhost allowed; test users only |
| **Staging** | `https://staging.<domain>/signin-facebook` | Development/Live | https required |
| **Production** | `https://<domain>/signin-facebook` | **Live** | https; Business Verification likely required to go Live |

App Secret is per-app and handled per cd-spec (no secrets in repo/YAML). Redirect
URIs must match the app's actual callback path exactly.

---

## Step 4 — Required configuration keys (names for the app)

Supply per stage from the secret store, never the repo:

```
Meta__AppId            = <facebook app id>          # public-ish, keep in config
Meta__AppSecret        = <facebook app secret>       # SECRET
Meta__RedirectUri      = https://.../signin-facebook  # must match dashboard exactly
Meta__Scopes           = email,public_profile         # comma-separated (Meta style)
# Tier 2 only (Instagram), if ever:
Meta__Instagram__Enabled = false
```

**`Meta:AppId` and `Auth:Social:Facebook:AppId` are two different keys, and both have to be set.**
`MetaAppOptions` (Messenger page-connect + Graph sends) binds the `Meta` section; `AddSocialProviders`
(Facebook *login*) binds `Auth:Social:Facebook`. Setting one does not populate the other — staging had
neither, which is #3853 for the login half and #3970 for the Messenger half.

**What a missing `Meta:AppId` *or* `Meta:AppSecret` does now (#3970):** `/connect/messenger-page/{surface}/start` refuses in-app
and returns the admin to `/admin/settings?active=messenger&messenger=unconfigured`, and the Messenger
settings category states the reason instead of offering a Connect link. It no longer redirects to Facebook
with an empty `client_id`, which produced «Недійсний ідентифікатор додатка» on Facebook's own domain. So
the absence is now visible in the product — but it is still an absence: no studio can connect a Page until
this key carries the real, Meta-App-Review-approved App ID.

Per-stage secret storage (aligns with cd-spec.md):
- **Local:** gitignored `.env` / user-secrets (`dotnet user-secrets set
  "Authentication:Facebook:AppId" ...`); names documented in `.env.example`.
- **Staging/Production (cloud, Phase 2):** GitHub Environments secrets per env or
  the server secret store — injected at deploy, never in workflow YAML.

`.env.example` additions:
```
Meta__AppId=
Meta__AppSecret=
Meta__RedirectUri=http://localhost:8080/signin-facebook
Meta__Scopes=email,public_profile
Meta__Instagram__Enabled=false
```

---

## Step 5 — SDK / integration notes (.NET 10)

- **Facebook login**: use **`Microsoft.AspNetCore.Authentication.Facebook`**
  (NuGet; current 10.x targets .NET 10). Configure with `AppId` / `AppSecret`; it
  handles the OAuth code exchange and the `signin-facebook` callback:
  ```csharp
  builder.Services.AddAuthentication()
      .AddFacebook(o => {
          o.AppId     = cfg["Meta:AppId"];
          o.AppSecret = cfg["Meta:AppSecret"];
          // o.Scope email, public_profile; o.Fields name,email as needed
      });
  ```
  This is the same shape as the Google sign-in setup — keep both behind
  Platform/Identity.
- **Instagram (Tier 2)**: no first-party Microsoft package; you'd call the Graph
  API over HTTP (or a community wrapper) and manage the short→long-lived token
  refresh (60-day cycle) yourself. Keep it behind a **channel-adapter interface**
  (like the Telegram adapter) in its module, out of the domain. Only build this if
  Tier 2 is committed.
- Architecture fit: Facebook login → Platform/Identity (an external auth provider,
  same as Google). Any Instagram posting → a Marketing/Notifications-adjacent
  channel adapter behind an interface; never let Graph API types into the domain
  (no cross-module leak, ITenantOwned respected).
- Token storage: long-lived tokens / secrets encrypted at rest, per-user/per-tenant;
  treat as personal data under the GDPR stance.

---

## Step 6 — Security checklist

- App Secret + long-lived tokens **server-side only**; never in browser, repo,
  logs. Rotate if leaked.
- Redirect URIs **exact-match**; https everywhere except localhost. Lost https
  scheme behind a proxy → wrong redirect URLs (use Forwarded Headers middleware).
- Validate `state` (CSRF) on the OAuth flow — the ASP.NET Facebook handler does
  this; don't hand-roll.
- Verify the **email permission** is granted (users can decline it; handle the
  missing-email case).
- Request **minimum scopes** (`email,public_profile` for login). Don't add
  Instagram/Pages scopes unless you've committed to Tier 2 and review.
- Plan for **App Review + Business Verification** lead time for anything beyond
  basic login; until then restrict to test users / app roles.
- Store only needed profile fields; tokens encrypted at rest.
- Expect **quarterly breaking API changes** on Graph API — pin the version, watch
  deprecations, budget maintenance (this is the main reason to avoid Tier 2 unless
  necessary).

---

## Tenancy model — decide alongside the other integrations (OPEN)

Same architectural axis as LiqPay / Telegram / Google:

1. **Platform-level (suggested for MVP):** one FlowOS Meta app. Users "log in with
   Facebook" to FlowOS; one App ID/Secret in platform config. Simplest.
2. **Per-studio:** only relevant for **Tier 2** (a studio connecting its own IG
   Business account to auto-post). Even then, the common pattern is *one FlowOS
   app* that individual studios authorize against (each studio grants your app
   access to their IG/Page via OAuth), NOT a separate Meta app per studio. So:
   - Login (Tier 1) → **platform-level**, always.
   - Instagram (Tier 2, if ever) → still one FlowOS Meta app, but store each
     studio's authorized **long-lived token + IG Business account id** per tenant
     (encrypted). This is the "studio connects their Instagram" model.

**Recommendation:** keep the Meta app **platform-level** (like Google). Per-studio
means per-tenant *tokens*, not per-tenant *apps*. Confirm with the Identity/
Marketing domain owner — and only if Tier 2 is actually pursued.

---

## Quick start (dev, Facebook login only, today)

1. developers.facebook.com → My Apps → Create App → use case "Authenticate and
   request data from users with Facebook Login".
2. Name "FlowOS (dev)"; it starts in Development mode. Add yourself as a test user.
3. Facebook Login → Settings → Valid OAuth Redirect URIs:
   `http://localhost:8080/signin-facebook`.
4. App settings → Basic → copy **App ID** + **App Secret**.
5. Local secrets: `dotnet user-secrets set "Meta:AppId" "<id>"` and
   `"Meta:AppSecret" "<secret>"`; set `Meta__Scopes=email,public_profile`.
6. Wire `Microsoft.AspNetCore.Authentication.Facebook`; sign in with your
   test-user account.
7. Do NOT add Instagram/Pages scopes unless/until Tier 2 is committed — they pull
   in App Review + Business Verification.

---

## References (verify against live dashboard when registering)
- Meta for Developers: https://developers.facebook.com
- Create an Instagram app: https://developers.facebook.com/docs/instagram-platform/create-an-instagram-app/
- Instagram Platform overview: https://developers.facebook.com/docs/instagram-platform/
- Facebook Login access tokens: https://developers.facebook.com/docs/facebook-login/guides/access-tokens/
- ASP.NET Core Facebook login: https://learn.microsoft.com/aspnet/core/security/authentication/social/facebook-logins
- `docs/architecture/deployment.md` — stages, secrets, health
- `docs/architecture/meta-integration-blueprint.md` — architecture blueprint (TRC-META-INTEGRATIONS-001, #339)
- `docs/security/social-auth.md` — social auth baseline
- `docs/operations/google-integrations-setup.md`, `docs/operations/liqpay-setup.md` — sibling guides
