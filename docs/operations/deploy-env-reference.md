# Deploy Environment Reference — every variable, explicit

Trace ID: TRC-DEPLOY-001 (operations companion)
Status: Canonical inventory of the environment variables the deployed stack consumes, as of June 2026.
**Source of truth = the code** (what the web app actually reads) and the compose files (what is
forwarded into the container). The per-integration setup guides below describe how to obtain each
value; where their suggested key names differ from what the code reads, **this table wins** (drift
noted). **Secrets never go in THIS repo** — it ships verbatim on the open-core release
(#1080). A stand's values live on the host in `.env`, recorded in the SOPS-encrypted
`secrets/<stand>.sops.env` (#1229) — which lives in the **private `flowos-ops` repo**
(`secrets/{prod,staging}.sops.env`, flowos-ops#1332), not here; `.gitignore` blocks `secrets/` in
this checkout, so a store cannot be tracked here even by accident. Decrypted with `sops -d` before
`podman-compose up`. GitHub/Cloudflare secret managers do **not** fit (Actions-only / Workers-only).
The store is a **record**, not an apply path: placing a value on a host is still a manual edit —
flowos-ops#1358 is the verb that will replace it. Runbook: flowos-ops
`docs/runbooks/deploy-and-secrets.md`.

Convention: env-var form uses `__` for the .NET config `:` separator (`Auth__Jwt__SigningKey` ⇄ `Auth:Jwt:SigningKey`).

---

## Consumed by the web container (forwarded by compose.staging/prod)

> **A variable this table omits does not fail — it arrives EMPTY.** Compose substitutes the empty
> string for anything nothing supplies, the container starts, and the feature that needed it is
> simply off with nothing said at runtime. That is how `PlatformBilling__*` and `Meta__*` stayed
> un-deployed for months under green deploys (flowos-ops#1123). `scripts/check-env-parity.py` in
> flowos-ops compares a stand's compose against a template and fails on the gap; `${VAR:-}` counts
> as no default there, because an empty default is the same silence with a colon in it — and worse
> than unset, since a value present in the environment beats what `appsettings.json` would supply.

| Env var | Kind | Read by | Notes |
|---|---|---|---|
| `POSTGRES_PASSWORD` | secret | db + connection strings | required; `POSTGRES_USER`/`POSTGRES_DB` default to `flowos` |
| `ConnectionStrings__Platform` / `__Integrations` | derived | EF DbContexts | built from `POSTGRES_*` in compose — do not set by hand |
| `Auth__Jwt__SigningKey` | secret | `Auth:Jwt` | empty ⇒ JWT scheme off |
| `Auth__Jwt__Issuer` / `Auth__Jwt__Audience` | setting | `Auth:Jwt` | |
| `Auth__Social__Google__ClientId` / `__ClientSecret` | secret | `Auth:Social` | Google sign-in (see google-integrations-setup.md) |
| `GoogleOAuth__ClientId` / `__ClientSecret` | secret | `GoogleOAuth` (bound identically in Integrations and Practitioner Infrastructure) | A **different** Google Cloud OAuth client from `Auth__Social__Google__*` above — this one backs the two Calendar-connect flows (`IntegrationsGoogleConnectEndpoints` Pattern A, `PractitionerGoogleCalendarConnectEndpoints` Pattern B), not sign-in. Empty ⇒ both connect endpoints redirect back to their own settings tab with `...=unconfigured` rather than sending an empty `client_id` to Google (#3970 lineage). **Undocumented anywhere before #5791** — the reason nobody registered the redirect URIs below on staging. |
| `GoogleOAuth__RedirectBaseUrl` | setting | `IntegrationsGoogleConnectEndpoints.BuildCallbackUri` / `PractitionerGoogleCalendarConnectEndpoints.BuildCallbackUri` (read off `IConfiguration` directly, not bound through `GoogleOAuthOptions`) | Optional override for the scheme+host both Calendar-connect endpoints build their `redirect_uri` from — same shape as `Meta__OAuthRedirectBaseUrl` below: empty ⇒ falls back to the current request's own scheme+host, correct only when the deployment terminates TLS itself or forwards `X-Forwarded-Proto`/`Host` faithfully. **Whatever value this resolves to on a stand must be registered, byte-for-byte, as an Authorized redirect URI on the `GoogleOAuth` client** — `<base>/connect/integrations/google-calendar/callback` and `<base>/connect/practitioner-google-calendar/callback` (google-integrations-setup.md § *Calendar Connect callback URIs*). A value set here without the matching console registration reproduces the exact `redirect_uri_mismatch` #5791 reported, past every FlowOS surface that could explain it. |
| `Zoom__ClientId` / `Zoom__ClientSecret` | setting / secret | `ZoomOptions` (`Zoom`) | The Zoom app (user-managed OAuth, Z1 #10373): a teacher connects their own Zoom through `/connect/practitioner-zoom/start`. Empty ⇒ «Підключити Zoom» answers «not configured». The callback `<base>/connect/practitioner-zoom/callback` must be on the app's OAuth allow list (zoom-integrations-setup.md). The Development and Production tabs of the Marketplace app have SEPARATE credentials. |
| `Zoom__WebhookSecretToken` | secret | `ZoomOptions.WebhookSecretToken` | Z3 (#10375, DEC-411): the app's Event Subscription Secret Token (Marketplace → the app → Access). Verifies every delivery to `/webhooks/zoom` and answers Zoom's endpoint validation; empty ⇒ the endpoint answers 503. The path needs a Cloudflare Access bypass (zoom-integrations-setup.md). |
| `Release__Integrations__Zoom` | setting | `ReleaseFlags.IntegrationsZoom` | The Zoom room, personal links and attendance. On at staging, off in production and demo until the staging walk is recorded (flowos-ops#2749). |
| `Auth__Social__Facebook__AppId` / `__AppSecret` | secret | `Auth:Social` | Facebook sign-in (see meta-integrations-setup.md) |
| `Media__Store` | setting | `Media:Store` | `filesystem` (default) or `r2` |
| `Media__R2__ServiceUrl` / `__BucketName` / `__AccessKeyId` / `__SecretAccessKey` | secret | `Media:R2` | R2 media store (#1197); ServiceUrl = account endpoint, no bucket suffix |
| `Privacy__Export__Store` | setting | `Privacy:Export:Store` | `filesystem` (default) or `r2` — the store for assembled **data-export** packages (#4617). A separate port and bucket from `Media__*` above, because a personal dossier expires and is collected where an avatar is durable (owner ruling on #4539). **Set it on any container stand:** nothing mounts a volume at the filesystem adapter's root (measured on staging: the web container's only mounts are `/var/flowos/media` and `/var/flowos/dp-keys`), so an archive written there is gone on the next recreate while the person's download link stays live for the rest of its seven days. The app refuses to start if the four secrets below are filled and this is not `r2`. |
| `Privacy__Export__R2__ServiceUrl` / `__BucketName` / `__AccessKeyId` / `__SecretAccessKey` | secret | `Privacy:Export:R2` | R2 data-export store (#4617); same account endpoint shape as `Media__R2__*`, its own bucket — `flowos-data-export` on staging, `flowos-prod-data-export` on prod, the same unprefixed-is-staging convention `Media__R2__BucketName` follows. The key is a **dedicated token per stand, scoped to that stand's export bucket only** (#4657): the reason this is a separate port and bucket at all is that a personal dossier and an avatar do not belong to the same blast radius, and reusing the media credentials puts them back in one. Startup fails fast if `Privacy__Export__Store=r2` and any of the four is missing. |
| `Signing__Artifacts__Store` | setting | `Signing:Artifacts:Store` | `filesystem` (default) or `r2` — the store for verified signed documents (`.p7s`, #5363), which are durable legal evidence. **Set it to `r2` on any container stand:** nothing mounts a volume at the filesystem adapter's root, so an artefact written there is gone on the next recreate while `SignatureProof.ArtifactStorageRef` still says it exists. The app refuses to start if the four secrets below are filled and this is not `r2`. |
| `Signing__Artifacts__R2__ServiceUrl` / `__BucketName` / `__AccessKeyId` / `__SecretAccessKey` | secret | `Signing:Artifacts:R2` | R2 signed-artefact store (#5363); its own bucket and a dedicated token scoped to it, with **no lifecycle expiry** (evidence is never collected). Startup fails fast if `Signing__Artifacts__Store=r2` and any of the four is missing. |
| `LiqPay__PrivateKey` | secret | `PaymentsInfrastructureExtensions` | LiqPay signing; empty ⇒ LiqPay unconfigured (liqpay-setup.md) |
| `Monobank__Token` | secret | `PaymentsInfrastructureExtensions` | Monobank invoices; empty ⇒ unconfigured |
| `PlatformBilling__Provider` | setting | `PlatformBillingOptions` (`PlatformBilling`) | #5031 — the acquirer platform billing runs through (signer + callback verifier + charge transport, selected together). Empty ⇒ `liqpay`. **Two names are registered**: `liqpay` and, since #5162, `monobank` — which is the one platform billing actually runs through after the owner's 2026-09-05 ruling, LiqPay having refused the merchant activation on 2026-09-03. A name nobody registered **refuses to boot** (`platform.billing.provider_not_supported`) rather than falling back to the default, because falling back would bill through LiqPay on a stand whose runbook says otherwise and the only symptom would be money in the wrong merchant account. Forwarded by the staging and prod composes since flowos-ops#1658, so a host `.env` now reaches the container and the refusal above can actually fire; before that it bound empty whatever the `.env` said — the same gap flowos-ops#1123 closed for the credentials. The demo stand forwards no `PlatformBilling__*` variable at all and does not bill. **Forwarding is necessary and NOT sufficient:** a forwarded key that the stand's secrets store does not declare still arrives as an empty string, with nothing reporting it (flowos-ops#1806 found this variable among 42 such on staging; the prod count is unmeasured rather than zero). See ADR-0020. |
| `PlatformBilling__LiqPayPublicKey` / `__LiqPayPrivateKey` | secret | `PlatformBillingOptions` (`PlatformBilling`) | The platform's **own** LiqPay merchant credential — the account studios pay their FlowOS Pro subscription INTO (#3180c). Distinct from `LiqPay__PrivateKey` above, which is the per-tenant client→studio Payments context; keeping platform billing separate from studio client payments is an `AGENTS.md` rule, not a preference. Empty is tolerated at bind time and throws a typed error only when a charge is attempted, so an unconfigured stand boots and fails at the charge rather than at start. Forwarded by both composes since flowos-ops#1123 — before that it appeared in no compose file, no `.env.example` and no secrets store, so the platform's own revenue path could not work in any deployed environment. |
| `PlatformBilling__MonobankToken` | secret | `PlatformBillingOptions` (`PlatformBilling`) | #5162 — the platform's **own** Monobank acquiring token (`X-Token`), the credential studios' subscription payments land under. One secret, not a pair: Monobank authenticates a server call by this header and signs its callbacks with its OWN key, which is **fetched at runtime** (`api/merchant/pubkey`) rather than configured — so there is no Monobank counterpart to `__LiqPayPrivateKey` and its absence is not a missing row. Distinct from the per-tenant client→studio Monobank credential in the Payments module, for the same `AGENTS.md` reason the LiqPay pair is. Empty is tolerated at bind time and throws `platform.billing.provider_not_configured` only when a charge is attempted. |
| `PlatformBilling__MonobankApiBaseUrl` | setting | `PlatformBillingOptions` | #5162 — the Monobank API root, default `https://api.monobank.ua/`. Its own value rather than reusing `__ApiBaseUrl` (which is LiqPay's server-API root): both acquirers can be configured on one stand, the selection decides which is used, and a shared field would make a switch between them silently point one at the other's host. |
| `PlatformBilling__ServerCallbackUrl` | setting | `PlatformBillingOptions` | Absolute public URL the CONFIGURED acquirer POSTs the **authoritative** charge result to — the app's `/platform/billing/callback`. Empty ⇒ the acquirer has nowhere to report the outcome, so a payment can be taken with the platform never learning it happened. Per-stand, hence deployed rather than defaulted. |
| `PlatformBilling__AllowSandboxSuccess` | setting | `PlatformBillingOptions` | #3211 — may a LiqPay **sandbox** callback activate a real subscription? Staging defaults `true` so the flow can be exercised end-to-end. **Prod pins `false` in the compose file itself**, not as a default, so a host `.env` cannot turn it on. Spelled out in both places rather than left empty: it binds to a `bool`, and an empty string fails the bind at startup. |
| `Meta__AppId` / `Meta__AppSecret` | secret | `MetaAppOptions` (`Meta`) | The one shared FlowOS Meta app (DEC-064), so these are platform-level and never per-tenant. Without them `MessengerPageConnectEndpoints` refuses the connect flow. `AppSecret` signs POST bodies (DEC-065). Forwarded by both composes since flowos-ops#1123. |
| `Meta__WebhookVerifyToken` | secret | `MetaAppOptions` | The value FlowOS picks when configuring the webhook subscription; Meta echoes it back on the one-time GET handshake (`hub.verify_token`) before it will deliver any POST, so an empty value fails Meta's verify handshake and no inbound message ever arrives. It proves nothing about a delivered payload — that is `AppSecret`'s job. |
| `Meta__OAuthRedirectBaseUrl` | setting | `MessengerPageConnectEndpoints.BuildCallbackUri` (`Meta:OAuthRedirectBaseUrl` — read off `IConfiguration` directly, not bound through `MetaAppOptions`) | Optional override for the scheme+host `redirect_uri` is built from when a studio admin connects a Messenger Page. Empty (the default) ⇒ falls back to the current request's own scheme and host, which is correct only when the deployment terminates TLS itself or forwards `X-Forwarded-Proto` (as staging's Cloudflare Tunnel does — #3345) and the Host header the app sees is already the public domain. This value must match, byte-for-byte, a URI actually registered on the Meta app's "Valid OAuth Redirect URIs" — a mismatch here and an unregistered URI produce the identical generic Facebook error, so this is not a value to set "to be safe" without also registering it (#5664, meta-integrations-setup.md §Step 3). |
| `Meta__BusinessLoginConfigId` | setting | `MetaAppOptions.BusinessLoginConfigId` (`Meta`) | Meta v2 L2 (#10243): the Facebook Login for Business configuration the space's «Facebook та Instagram» connect (`/connect/meta/start`) sends as `config_id`, so the connection carries the space portfolio's system-user token. Empty (the default) ⇒ the connect falls back to `scope=pages_show_list,pages_messaging,business_management` and a token derived from the admin's own user token. Not a secret. How to create it: meta-integrations-setup.md §Step 4. Forwarded by the staging/prod composes in flowos-ops. |
| `Meta__InstagramAppId` / `Meta__InstagramAppSecret` | setting / secret | `MetaAppOptions.InstagramAppId` / `InstagramAppSecret` (`Meta`) | Meta v2 L1 (#10243): the Instagram app id and secret of the Meta app (Instagram → API setup with Instagram login) — a different pair from `Meta__AppId` / `Meta__AppSecret`. A teacher's «Підключити Instagram» (`/connect/instagram/start`) refuses in-app while either is empty. Its callback `<base>/connect/instagram/callback` must be registered on that product. How to set: meta-integrations-setup.md §Step 4. Needs forwarding by the staging/prod composes in flowos-ops. |
| `Telegram__WebhookBaseUrl` | setting | `TelegramAdminEndpoints` | public base URL for webhook registration |
| `GoogleMaps__BrowserApiKey` | secret | `GoogleMaps:BrowserApiKey` | Platform-owned **browser** key, HTTP-referrer-restricted to FlowOS domains (google-integrations-setup.md → *Maps Platform*). Drives the public studio map (#3518) and gates its `frame-src`; also required if — and only if — `Geo__SuggestionProvider=google`. Empty ⇒ the map does not render. Never use this key for Geocoding/Directions (server-side, IP-restricted — see the blueprint's key posture). |
| `Geo__SuggestionProvider` | setting | `Geo:SuggestionProvider` | Address-suggestion backend in Studio Settings (#3529): `photon` (**default** — keyless, OpenStreetMap) or `google` (needs the key above). Any other value, including `none`, switches suggestions **off** rather than falling back. **Since #3537 the `photon` path runs SERVER-side** (`/geo/suggest`), so it opens **no** CSP host at all — the browser only ever calls us. `google` still runs in the browser (its SDK loads into our origin and cannot be proxied without a server-side Places key), so it alone opens `script-src` + `connect-src`. |
| `Geo__Photon__BaseUrl` | setting | `Geo:Photon:BaseUrl` | Photon endpoint, default `https://photon.komoot.io`. The public instance is **fair-use with no SLA** — point this at a self-hosted or paid instance for production volume. Since #3537 this is read **server-side only** and never reaches the browser or the CSP; a path in the value is used as given. Repeated identical queries are served from an in-process cache (6 h), so the fair-use budget is ours to spend rather than each browser's. |
| `Platform__Admins__0`, `__1`, … | setting | `PlatformAdminSeeder` (`Platform:Admins`) | Email addresses granted `PlatformAdmin` — the `platform.admin` policy behind `/platform/legal`, where the Privacy Policy and Terms are amended (#3567). Read on **every boot**, deliberately outside the migration block, so a restart with `FLOWOS_APPLY_MIGRATIONS=false` still grants. **Grants only — it never revokes**: removing an address here does not take the role away (a config file has no audit trail, and an unmounted secret would otherwise silently demote every administrator). An address that matches no account yet is logged and skipped, and granted on a later boot once that person registers. Empty/unset ⇒ nobody can amend a legal document without a deploy. |
| `Email__Host` | setting | `EmailOptions` (`SmtpEmailSender`) | SMTP host. **Empty ⇒ the entire email channel is off**, and off is silent by design in one direction only: the notification dispatcher deliberately leaves its queue pending rather than burning retries on a config that has not arrived (`EmailNotificationDispatchWorker`), while password reset logs at **Error** and reports failure to its caller (#3640). Every transactional message the product sends — password reset, and every `NotificationChannel.Email` notification, which is the ONLY channel that can reach a practitioner at all (Telegram delivery refuses a non-client recipient, #2671) — depends on this one value. **Staging (#3676, 2026-08-10): set, via Brevo** (`smtp-relay.brevo.com`) — domain `mykhalchenko.org` authenticated with Brevo (SPF/DKIM/DMARC in Cloudflare). Values live in `flowos-ops` `secrets/staging.sops.env` — the sentence here said the opposite until FlowOS#4300, and it was the FlowOS-side half of two repos contradicting each other; both stand stores moved to that repo in flowos-ops#1357 because this one goes public (#1080). Applied to the VPS via the manual-deploy recipe below. |
| `Email__Port` / `Email__UseSsl` | setting | `EmailOptions` | default `587` / `true` |
| `Email__User` / `Email__Password` | secret | `EmailOptions` | omit both for an unauthenticated relay; `User` empty ⇒ no credentials are sent |
| `Email__FromAddress` / `Email__FromName` | setting | `EmailOptions` | default `no-reply@flowos.ua` / `FlowOS`. The from-address must be one the SMTP provider accepts as a sender, or every message is rejected at the door with a valid-looking config. |
| `Email__ReplyToAddress` | setting | `EmailOptions` | **No default, deliberately (#4142)** — a monitored mailbox is an operational commitment, not a config guess, and `FromAddress` being `no-reply@` is why a fabricated one would be the same broken promise one header lower. Set it to a mailbox a **person reads**: it is the only affordance the ВІДМОВА letter has (a declined privacy request has no self-service remedy, so the mood forbids a CTA by rule). Unset ⇒ no `Reply-To` on any letter, and the ВІДМОВА postscript falls back to «з вами зв'яжеться людина», which promises nothing of the reader. The header and that copy are chosen by one call (`EmailLetterReplyTo`), so they cannot disagree. A malformed value is declined by `EmailLetterReplyTo` (no header, fallback copy, one warning logged) rather than reaching the sender, which would treat it as a permanent failure and drop the notification unrecoverably. **Value: `contacts@flowos.in.ua`** (owner, 2026-08-17). Verified in DNS that day: zone on Cloudflare, MX → Cloudflare Email Routing, SPF `include:spf.brevo.com include:_spf.mx.cloudflare.net`, both Brevo DKIM selectors (`brevo1`/`brevo2._domainkey`) resolving, DMARC `p=none`. **Brevo authentication is about the FROM address, not this one** — `Reply-To` needs no SPF/DKIM alignment; what it needs is a routed mailbox, which is Cloudflare Email Routing's side, and **MX proves the domain accepts mail, never that this address is routed**. That second half was measured separately (Zenbook, 2026-08-17, Cloudflare API): zone `011055703578752cb32761d132a6a5cf`, Email Routing `ready`/enabled, a literal rule `contacts@flowos.in.ua → forward → flowos.admin@gmail.com` **enabled**, destination verified 2026-08-16. It proves Cloudflare accepts and forwards, and that someone once verified the destination — **it does not prove a person reads what arrives**, which is the whole point of the address and the one thing no API can answer. **Operational trap on that zone:** a catch-all rule exists with `action=drop`, currently **disabled** — while it stays off, mail to an unknown address gets an honest 550; switch it on and every letter to an undeclared address vanishes silently instead of bouncing. The passthrough lives in both deploy composes (flowos-ops#1177) — without it the value never reaches the container and the letter keeps the fallback copy with nothing logged. |
| `Email__RecipientPolicy__Enabled` | setting | `EmailRecipientPolicyOptions` (`RecipientPolicyEmailSender`) | **#8027, owner decision 2026-10-18.** Default `false`: the stand writes to everybody (production). `appsettings.Staging.json` sets it `true`; a test pins that the base file and `appsettings.Production.json` do not. With it on, a letter outside the allowed domains and mailboxes is NOT sent: it is logged (recipient and subject, never the body) and settles in the sink, and the call reports success so the queue does not retry it. |
| `Email__RecipientPolicy__AllowedDomains__0` … | setting | same | Whole domains that may receive a letter (exact, case-insensitive: a subdomain or a look-alike is not allowed). Staging: `demo.flowos.ua`, in `appsettings.Staging.json`. |
| `Email__RecipientPolicy__AllowedAddressesCsv` | setting | same | The mailboxes that may receive a letter, comma-, semicolon- or whitespace-separated — **the owner's and the testers' addresses, in the stand's host `.env` and never in the repository** (a test fails if a settings file lists any). Empty ⇒ only the allowed domains. |
| `Email__RecipientPolicy__SinkHost` / `__SinkPort` | setting | same | The SMTP catch-all that takes every held-back letter so a person can look at it (staging: the `mailpit` service of the stand's compose, port `1025`, no credentials, no TLS). Unset ⇒ the letter is logged and goes nowhere else. |
| `TurboSms__ApiKey` | secret | `TurboSmsOptions` (`TurboSmsSender`) | DEC-117's SMS reserve channel (#5147) — TurboSMS confirmed as provider by owner ruling, 2026-09-05. **Empty ⇒ `ISmsSender.IsConfigured` is false and `SendPhoneVerificationCodeHandler` throws `auth.sms_provider_not_configured` rather than minting a code nobody can receive** — unlike Email above, there is no queue to leave pending: an OTP send is synchronous, so an unconfigured provider fails the request loudly and immediately. Bearer-token auth against `TurboSms__BaseUrl` (default `https://api.turbosms.ua/`), matching the same shape `Email__Host` has for `SmtpEmailSender`. **Not set on any stand as of 2026-09-07, and that is a live outage, not a pending nicety**: DEC-121 made the phone the account key and the only door, so an unset key means nobody can sign in at all — measured on staging, where the door answers «Не вдалося надіслати код підтвердження. Спробуйте ще раз.» (`MapOtpErrorCode` collapses `auth.sms_provider_not_configured` into the same `otp_send_failed` copy a transient failure gets, so the outage reads as a blip to the person AND to the operator). **Filing the credential is not sufficient on its own**: until flowos-ops#1897 the three stand composes carried no `TurboSms__*` passthrough at all, so a key placed in the env file would never have reached the container and `IsConfigured` would have stayed false with nothing logged — the same trap `Email__ReplyToAddress` hit (flowos-ops#1177). The passthrough now exists on prod and staging, and both stands' `required-env.txt` assert the key, so `flowos stand drift` is red until it is filed rather than silent. The demo stand is deliberately excluded — it carries none of the sibling delivery variables either. |
| `TurboSms__Sender` | setting | `TurboSmsOptions` | The alphanumeric sender id shown as the message's "from" — **must be pre-registered with TurboSMS before it will accept a send under that name**, exactly as `Email__FromAddress` needs its domain authenticated with Brevo first: an unregistered value is refused at the PROVIDER (`response_code != 0`), not here. |
| `TurboSms__BaseUrl` | setting | `TurboSmsOptions` | default `https://api.turbosms.ua/`. Overridable for a non-prod stand, same reasoning as `Geo__Photon__BaseUrl`. |
| `Studios__ReferenceTenant__HostName` / `__StreetAddress` / `__Telephone` / `__FounderBio__Intro` / `__FounderBio__MedicalEducation` / `__FounderBio__ClinicalExperience` / `__FounderBio__YogaPath` / `__Content__SpaceIntro` / `__Content__SpaceSubscriptionsNote` / `__Content__FirstVisitIntro` / `__Content__PriceList` | secret | `ReferenceTenantOptions` (`Studios:ReferenceTenant`) | #4871 moved the «Синтез» reference studio's real-world facts — host name, address, phone, founder bio, price list — out of source and into this section, `Required` at bind time, because they name and describe a real third party rather than a synthetic fixture. **Read only by the `reference` seed profile** (`SyntezStudioComposition`), which is what staging runs. **Empty ⇒ the seed scenario throws `syntez.reference_tenant_fact_missing:<Field>` on the first missing key**, and `SeedRunner` swallows that exception and moves on — the stand comes up green with an incomplete reference studio and the only trace is the container's own log (FlowOS#5353). **Not forwarded by either compose file until flowos-ops#5353's fix** — the same `Email__ReplyToAddress` / `TurboSms__*` trap: a value placed in the host env or SOPS store never reached the container regardless. Personal data of a third party by design (#4871's own reasoning) — the values themselves belong in `flowos-ops` `secrets/staging.sops.env`, never in this repo. |
| `Account__BaseUrl` | setting | `AccountEndpoints` | Absolute origin used to build the password-reset link (#3640). Unset ⇒ the incoming request's own scheme+host, which is correct in ordinary deployments and **wrong behind a proxy that rewrites `Host`** — the link is followed by a person, so a wrong origin here is a dead link in someone's inbox rather than a failed request anyone sees. |
| `Seo__BaseUrl` | setting | `PublicOrigin` (#7293): sitemap/robots/IndexNow, canonical/OG/JSON-LD, profile and studio links, calendar-feed and payment-return URLs, letters | public site base URL. One resolver — `Account__BaseUrl` first, then this, then (only when neither is set) the origin of the current request. Unset on a dev machine ⇒ links carry whatever host the process was reached on (e.g. `host.containers.internal:5000`). |
| `Seo__IndexNow__Key` | setting | `IndexNowOptions` (#5628) | The IndexNow key, which pushes a changed URL to Bing and Yandex instead of waiting to be crawled. **Public by design, not a secret** — the protocol proves domain control by having the site serve the key at `https://<host>/<key>.txt`, which this app does from this value. Must be 8–128 hexadecimal characters; anything else is treated as ABSENT rather than submitted, because the API answers 422 for a malformed key and a 422 per publish is a broken feature that looks like a working one everywhere except the response. **Empty ⇒ the whole feature is inert**: the key endpoint is not mapped at all and the submitter returns before any HTTP call — that is a normal state, not a misconfiguration, and it is what makes this safe to deploy before a key exists. **Per-stand, never copied**: a key copied from production to staging would let staging announce URLs for the production host. Requires `Seo__BaseUrl` to be set, since the announcement needs an absolute URL and the outbox worker has no request to take a host from. **Do NOT add this to `required-env.txt`** — that file is a deploy GATE, and a key listed there before the account and the key exist fails the stand's deploy rather than raising an alert. |
| `Seo__IndexNow__Endpoint` | setting | `IndexNowOptions` (#5628) | Defaults to `https://api.indexnow.org/indexnow`. Overridable so a stand can point at a stub, and because the protocol lets any participating engine's endpoint accept on behalf of all of them. |
| `Observability__OtlpEndpoint` | setting | OTel exporter | **One endpoint, all three signals** — traces and metrics from the OTel SDK plus logs from Serilog's own OTLP sink (`ObservabilityExtensions`), so whatever it points at must speak OTLP gRPC for all of them. Defaults to the staging `aspire-dashboard` service (#2099); unset/empty ⇒ **no OTLP export at all, silently**. **Production points at its own collector** (`http://otelcol:4317`) since flowos-ops#1154, which fans the stream out to Prometheus and Loki behind Grafana — prod ran with this **empty** until then, fully instrumented with nothing listening. |
| `Observability__OtlpApiKey` | secret | OTel exporter | sent as the `x-otlp-api-key` header; must match `ASPIRE_DASHBOARD_OTLP_API_KEY` below. **Empty on production, deliberately**: that collector publishes no host port, so it is reachable only on the compose network, and a key nothing verifies reads as auth without being any. |
| `ASPIRE_DASHBOARD_BROWSER_TOKEN` | secret | `aspire-dashboard` service | frontend login token (Dashboard:Frontend:AuthMode=BrowserToken); generate with e.g. `openssl rand -base64 32` |
| `ASPIRE_DASHBOARD_OTLP_API_KEY` | secret | `aspire-dashboard` service | OTLP ingestion key (Dashboard:Otlp:AuthMode=ApiKey); must match `Observability__OtlpApiKey` above; generate with e.g. `openssl rand -base64 32` |
| `CLOUDFLARE_TUNNEL_TOKEN` | secret | cloudflared service | the tunnel connector token |
| `GRAFANA_ADMIN_PASSWORD` | secret | `grafana` service (**prod only**) | Written `${GRAFANA_ADMIN_PASSWORD:?…}` — prod's compose **refuses to start** without it. The only variable in either stand that cannot fail silently, and worth knowing as the pattern the rest could adopt (flowos-ops#1154). |
| `GRAFANA_ADMIN_USER` / `GRAFANA_ROOT_URL` | setting | `grafana` service (**prod only**) | Both carry real defaults in the compose file; set them only to override. |
| `GRAFANA_ANALYTICS_DB_PASSWORD` | secret | `grafana` service (**prod only**) | Read-only Postgres role behind the analytics dashboards. |
| `FLOWOS_ALERT_TELEGRAM_BOT_TOKEN` / `__CHAT_ID` / `__THREAD_ID` | secret | alerting (**prod only**) | Where provisioned Grafana alert rules deliver (flowos-ops#1126/#1127). The chat and thread ids are internal identifiers — named here, valued in the host's own env, never in a tracked file. |
| `Analytics__Gtm__ContainerId` | setting | GTM container | Empty ⇒ no GTM snippet is emitted. Only the prod compose declares the variable; staging gets its own container from `appsettings.Staging.json`, so both stands are tagged — which container feeds which GA4 property is in `docs/architecture/seo-analytics-attribution.md` → *GA4 / GTM Topology*. |
| `FLOWOS_PROVISION_SYNTEZ` | one-shot | `SyntezProductionProvisioner` (**prod**) | Off unless set to `1`/`true`/`yes`; anything else — including a typo — is off, because the safe answer to "write to production?" is no (#4328). Set it for ONE deploy, then take it away. |
| `FLOWOS_PROVISION_SYNTEZ_HOST_EMAIL` | setting | `SyntezProductionProvisioner` (**prod**) | The account the studio is provisioned onto. It must ALREADY exist, registered through `/account/register` — the provisioner never creates an account and no password is written in this repo. On with no email set, the boot throws rather than provisioning nothing quietly. |

**`FLOWOS_PROVISION_SYNTEZ` is not seeding, and it is not `FLOWOS_SEED_PROFILE`** (#4328). Seeding is
hard-blocked in Production and that guard is right — synthetic data must never reach real tenants. This
writes ONE real studio, «Синтез», because the product has no door for three facts its launch needs: a
studio's name and slug are derived from the account's email at registration with no rename, and the
booking gate (`Tenant.BookingOpensAtUtc`) has no admin surface at all. The run is idempotent — a restart
tops up rather than duplicating — but leave the flag on and every boot re-runs it, so take it off at the
next `flowos stand apply` (which owns the prod `.env`, flowos-ops#1332). Applying a compose/env change to
prod is the owner's call and does not ride the merge: auto-deploy syncs the image only, not the env
(flowos-ops#1082).

`DataProtection:KeyPath`, `Media:Filesystem:RootPath`, `Media:Upload`, `Security:AllowedOrigins`
have working defaults in `appsettings.json` and need no env override (the key/media paths are
**persisted via named volumes** — #1228).

## Consumed by the tool on the host (NOT the container)

| Env var | Kind | Used by |
|---|---|---|
| `R2_ACCOUNT_ID` / `R2_ACCESS_KEY_ID` / `R2_SECRET_ACCESS_KEY` / `R2_BACKUP_BUCKET` | secret | Nightly `pg_dump` → R2 cron (see `deployment.md`). Separate from `Media__R2__*`. |
| `SOPS_AGE_KEY_FILE` | secret path | `sops -d secrets/<stand>.sops.env` decrypt + `sops` edit, run from a `flowos-ops` checkout. Points at the age private key; host-only. |
| `FLOWOS_IMAGE_TAG` / `FLOWOS_APPLY_MIGRATIONS` | runtime | pass via env override at deploy time — `FLOWOS_IMAGE_TAG=... FLOWOS_APPLY_MIGRATIONS=true podman-compose up -d` |
| `DevSeed__StudioOwner__Email` / `__Password` | dev secret | local/demo seed only — never staging/production |

## Ready-to-use dotenv (for the host `.env`, or `flowos-ops` `secrets/<stand>.sops.env`)

```dotenv
POSTGRES_PASSWORD=
Auth__Jwt__Issuer=
Auth__Jwt__Audience=
Auth__Jwt__SigningKey=
Auth__Social__Google__ClientId=
Auth__Social__Google__ClientSecret=
GoogleOAuth__ClientId=
GoogleOAuth__ClientSecret=
GoogleOAuth__RedirectBaseUrl=
Auth__Social__Facebook__AppId=
Auth__Social__Facebook__AppSecret=
Media__Store=r2
Media__R2__ServiceUrl=https://<account-id>.r2.cloudflarestorage.com
Media__R2__BucketName=flowos-media
Media__R2__AccessKeyId=
Media__R2__SecretAccessKey=
Privacy__Export__Store=r2
Privacy__Export__R2__ServiceUrl=https://<account-id>.r2.cloudflarestorage.com
Privacy__Export__R2__BucketName=flowos-data-export
Privacy__Export__R2__AccessKeyId=
Privacy__Export__R2__SecretAccessKey=
Signing__Artifacts__Store=r2
Signing__Artifacts__R2__ServiceUrl=https://<account-id>.r2.cloudflarestorage.com
Signing__Artifacts__R2__BucketName=<signed-artifacts-bucket>
Signing__Artifacts__R2__AccessKeyId=
Signing__Artifacts__R2__SecretAccessKey=
LiqPay__PrivateKey=
Monobank__Token=
PlatformBilling__LiqPayPublicKey=
PlatformBilling__LiqPayPrivateKey=
PlatformBilling__MonobankToken=
PlatformBilling__ServerCallbackUrl=
Meta__AppId=
Meta__AppSecret=
Meta__WebhookVerifyToken=
Telegram__WebhookBaseUrl=
Seo__BaseUrl=
Seo__IndexNow__Key=
Observability__OtlpEndpoint=
Observability__OtlpApiKey=
ASPIRE_DASHBOARD_BROWSER_TOKEN=
ASPIRE_DASHBOARD_OTLP_API_KEY=
CLOUDFLARE_TUNNEL_TOKEN=
# Postgres backup → R2 (host tool, not the container):
R2_ACCOUNT_ID=
R2_ACCESS_KEY_ID=
R2_SECRET_ACCESS_KEY=
R2_BACKUP_BUCKET=
```

## Setup guides (how to obtain each value)

- Payments: [`liqpay-setup.md`](liqpay-setup.md) · LiqPay keys per stage.
- Payments: Monobank token — from the merchant cabinet.
- Telegram: [`telegram-setup.md`](telegram-setup.md) · bot tokens are **per-studio in the DB**, not a deploy var; only `Telegram__WebhookBaseUrl` is deploy config.
- Google sign-in: [`google-integrations-setup.md`](google-integrations-setup.md).
- Zoom beta app (Z0): [`zoom-integrations-setup.md`](zoom-integrations-setup.md) — `Zoom__*` key names are reserved there and land in this table with the layer that first reads each one.
- Google Calendar connect (Integrations + Practitioner): [`google-integrations-setup.md`](google-integrations-setup.md) § *Calendar Connect callback URIs* — a separate `GoogleOAuth` client from sign-in above, #5791.
- Meta (Facebook) sign-in: [`meta-integrations-setup.md`](meta-integrations-setup.md).

## Known drift to reconcile (docs vs code)

The setup guides predate the current wiring and suggest some key names the code does **not** read.
Use the names in the table above; treat the guides' names as aspirational until reconciled:
- LiqPay guide lists `LiqPay__PublicKey/Sandbox/CallbackUrl/ResultUrl/ApiVersion` — for the per-tenant client→studio context the code still reads only `LiqPay__PrivateKey` (the checkout `public_key` is a template placeholder). Do **not** read those guide names as the platform-billing ones: `PlatformBilling__LiqPayPublicKey/__LiqPayPrivateKey/__ServerCallbackUrl` are a different credential for a different payer, and the similarity is exactly why they were missed.
- Telegram guide lists `Telegram__BotToken/Mode/WebhookUrl/WebhookSecret/BotUsername` — code reads `Telegram__WebhookBaseUrl`; bot tokens are per-studio (DB).
- The guides' "GitHub Environments secrets" note is superseded by host `.env` / SOPS (#1229).

Google/Meta login are reconciled (#3853): both guides now name only `Auth__Social__Google__*` /
`Auth__Social__Facebook__*` and point here as the source of truth instead of restating the names.
