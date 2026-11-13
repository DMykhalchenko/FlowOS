# Meta (Facebook & Instagram) Integrations — Setup & Credential Guide

Trace ID: TRC-META-SETUP-001
Related: deployment.md, cd-spec.md (secret handling per stage), deploy-env-reference.md
(canonical env var names), liqpay-setup-guide.md, telegram-setup-guide.md,
google-integrations-setup-guide.md, Platform/Identity module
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

**Register `/signin-facebook`, not an app route.** The ASP.NET Core Facebook handler owns this
path (its `CallbackPath`); the app's own `/account/facebook-callback` and
`/account/link-facebook-callback` routes never see Facebook's redirect — they only handle what
the handler forwards internally after it completes. Facebook itself only ever needs to know
`/signin-facebook`, and that **one** URI per stage covers both sign-in and account linking — the
handler is shared, so there is nothing extra to register for linking.

**A second, separate set of redirect URIs is needed for Messenger Page connect** (#3709/#3970 —
the studio-admin "Підключити сторінку" flow at `/admin/settings?active=messenger`, distinct from
Tier 1 login above). `MessengerPageConnectEndpoints.StartAsync` redirects to Facebook's own
`/{GraphApiVersion}/dialog/oauth` (`Meta:GraphApiVersion`, default `v25.0`) with `redirect_uri` built by `BuildCallbackUri` — this **is** an OAuth
redirect flow, and Facebook validates that `redirect_uri` against the app's "Valid OAuth Redirect
URIs" exactly like the login flow does, so it needs its own entries, one pair per stage (Facebook
and Instagram are separate callback paths even though they share one Meta app):

| Stage | Redirect URIs (Messenger Page connect) |
|-------|------------------------------------------|
| **Local (dev)** | `http://localhost:8080/connect/messenger-page/facebook/callback`, `http://localhost:8080/connect/messenger-page/instagram/callback` |
| **Staging** | `https://staging.<domain>/connect/messenger-page/facebook/callback`, `https://staging.<domain>/connect/messenger-page/instagram/callback` |
| **Production** | `https://<domain>/connect/messenger-page/facebook/callback`, `https://<domain>/connect/messenger-page/instagram/callback` |

**And one more, for the space's «Facebook та Instagram» connect through Facebook Login for Business** (Meta v2 L2,
#10243, `MetaBusinessConnectEndpoints`, `/settings?active=integrations`): one callback, no surface in the path, because
one consent connects the Page and the Instagram account linked to it.

| Stage | Redirect URI (Facebook Login for Business connect) |
|-------|------------------------------------------|
| **Local (dev)** | `http://localhost:8080/connect/meta/callback` |
| **Staging** | `https://staging.<domain>/connect/meta/callback` |
| **Production** | `https://<domain>/connect/meta/callback` |

`BuildCallbackUri` derives `<domain>` from the incoming request's scheme+host unless
`Meta:OAuthRedirectBaseUrl` is set, in which case it overrides the base outright — check which
applies on the target deployment before registering a URI, since a value here that no longer
matches what the app actually sends is indistinguishable, from Facebook's side, from never having
registered anything: both fail with the same generic "domain not included in the app's domains"
error, regardless of `base_domains`/App Domains being correct (#5664). Missing this half — set up
`/signin-facebook` but never these — is a normal thing to miss precisely because it reads like
"the same redirect URI as login," and it is not.

---

## Step 4 — Required configuration keys (names for the app)

Two DIFFERENT features read two DIFFERENT config sections — setting one does not populate the
other. Staging once had neither set, which is #3853 for the login half below and #3970 for the
Messenger half.

**Facebook login (this guide, Tier 1)** — bound by
`PlatformInfrastructureExtensions.AddSocialProviders`, which reads the `Auth:Social:Facebook`
section:

```
Auth__Social__Facebook__AppId      = <facebook app id>
Auth__Social__Facebook__AppSecret  = <facebook app secret>       # SECRET
```

The canonical name, kind and per-stage storage for every deploy variable — this one included —
lives in [`deploy-env-reference.md`](deploy-env-reference.md); set it there rather than
restating the name elsewhere. Local dev: `dotnet user-secrets set "Auth:Social:Facebook:AppId"
"<id>"` (and `AppSecret`).

There is no `Auth:Social:Facebook:RedirectUri` or `:Scopes` key: the callback path is fixed by
the ASP.NET Core Facebook handler (**`/signin-facebook`** — see *Redirect URI* below, not an app
route) and the scopes (`email`, `public_profile`) are hardcoded in `AddSocialProviders`, not
configurable.

**Messenger Page connect / Graph API sends** (a separate feature, #3970 — not Tier 1 login)
reads the `Meta` section instead, bound by `MetaAppOptions`:

```
Meta__AppId      = <facebook app id>          # same Meta app as login, different config key
Meta__AppSecret  = <facebook app secret>       # SECRET
```

`MetaAppOptions` itself has no `RedirectUri`/`Scopes`/`Instagram__Enabled` fields, but this IS an
OAuth redirect flow (`MessengerPageConnectEndpoints.StartAsync` opens Facebook's `/dialog/oauth`,
same as login) — see *A second, separate set of redirect URIs* in Step 3 for the callback paths
that must be registered on the app. Its base is read directly off `IConfiguration`, not through
`MetaAppOptions`:

```
Meta__OAuthRedirectBaseUrl = <optional — overrides the auto-detected scheme+host, e.g.
                               https://staging.<domain>>
```

**A teacher's own Instagram — Instagram API with Instagram Login** (Meta v2 L1, #10243, `PractitionerInstagramConnectEndpoints`,
`/connect/instagram/*`, scope `instagram_business_basic` only):

```
Meta__InstagramAppId     = <Instagram app id>       # Meta app → Instagram → API setup with Instagram login — NOT Meta__AppId
Meta__InstagramAppSecret = <Instagram app secret>   # SECRET — likewise the Instagram one, not Meta__AppSecret
```

Register `https://<domain>/connect/instagram/callback` (and the staging host's) under that product's **Business login settings →
OAuth redirect URIs**; it is built from the same `Meta__OAuthRedirectBaseUrl` as the other Meta callbacks. Either value empty: the door
refuses in-app (`/settings?place=teach&instagram=unconfigured`). Nothing is stored but the confirmed Instagram user id and @username —
the short-lived token is used once to read `/me` and dropped.

**Facebook Login for Business configuration** (Meta v2 L2, #10243, [`meta-integration-v2.md`](../architecture/meta-integration-v2.md) §3.4):

```
Meta__BusinessLoginConfigId = <configuration id>   # not a secret; Meta app → Facebook Login for Business → Configurations
```

Create the configuration on the Meta app that serves Messenger (prod: FlowOS Messaging) with token type **System-user access
token**, assets **Pages** and **Instagram accounts**, and the permissions `pages_show_list`, `pages_messaging`, `business_management`
(L3 adds the messaging permissions of Instagram). With the id set, `/connect/meta/start` sends `config_id` (and
`override_default_response_type=true`, which Meta requires for a system-user token in the code flow) instead of a scope list, and the
connection records `token_grant = BusinessSystemUser` when `/debug_token` reports `SYSTEM_USER`. Unset, the connect still works with
`scope=pages_show_list,pages_messaging,business_management` and a token derived from the admin's own user token (`token_grant = User`):
portfolio-owned Pages become visible, but the connection depends on that admin keeping their role.

Unset by default: `BuildCallbackUri` falls back to the current request's own scheme and host, which
is correct as long as the deployment terminates TLS (or forwards `X-Forwarded-Proto`, as staging's
Cloudflare Tunnel does — #3345) and the Host header the app sees is the public domain. Set this key
only when neither holds. Tier 2 (Instagram) has no implementation to configure beyond this shared
callback registration (see *Tier 2* above).

**What a missing `Meta:AppId` *or* `Meta:AppSecret` does now (#3970):** `/connect/messenger-page/{surface}/start` refuses in-app
and returns the admin to `/admin/settings?active=messenger&messenger=unconfigured`, and the Messenger
settings category states the reason instead of offering a Connect link. It no longer redirects to Facebook
with an empty `client_id`, which produced «Недійсний ідентифікатор додатка» on Facebook's own domain. So
the absence is now visible in the product — but it is still an absence: no studio can connect a Page until
this key carries the real, Meta-App-Review-approved App ID.

---

## Step 5 — SDK / integration notes (.NET 10)

- **Facebook login**: use **`Microsoft.AspNetCore.Authentication.Facebook`**
  (NuGet; current 10.x targets .NET 10). Configure with `AppId` / `AppSecret`; it
  handles the OAuth code exchange and the `signin-facebook` callback:
  ```csharp
  builder.Services.AddAuthentication()
      .AddFacebook(o => {
          o.AppId     = cfg["Auth:Social:Facebook:AppId"];
          o.AppSecret = cfg["Auth:Social:Facebook:AppSecret"];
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
5. Local secrets: `dotnet user-secrets set "Auth:Social:Facebook:AppId" "<id>"` and
   `"Auth:Social:Facebook:AppSecret" "<secret>"` (see `deploy-env-reference.md` for the
   full name and per-stage storage).
6. `AddSocialProviders` registers the Facebook scheme automatically once those two keys are
   present; sign in with your test-user account.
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
