# LiqPay — Registration & Key Provisioning Guide

Trace ID: TRC-LIQPAY-SETUP-001
Related: deployment.md, cd-spec.md (secret handling per stage), payments module
Status: Actionable. Grounded in LiqPay docs (liqpay.ua/doc) as of 2026-06.
Verify the portal wording against the live site when you register — UIs drift.

**Two separate configurations exist, and this guide covers both — do not treat
either as "the" LiqPay config:**

1. **Platform billing** (`PlatformBilling__LiqPayPublicKey` /
   `__LiqPayPrivateKey` / `__ServerCallbackUrl`) — the platform's **own** LiqPay
   merchant, the account studios/practitioners pay their FlowOS Pro subscription
   INTO. Bound from `PlatformBillingOptions`, section `PlatformBilling`. This is
   the configuration a fresh stand actually needs to charge subscriptions.
2. **Per-tenant studio connections** — a studio connects its own LiqPay merchant
   through a `PaymentProviderConnection` row created in the UI (Settings),
   encrypted in the database. `LiqPay__PrivateKey` / `LiqPay__PublicKey` config
   keys exist only as the **Development/Demo fallback** used when no such row
   exists yet — see the warning in Step 3.

`docs/operations/deploy-env-reference.md` is the authoritative key-name
reference; where this guide and that file disagree, the reference wins.

---

## What LiqPay gives you

LiqPay (PrivatBank's acquiring service) issues, **per shop/company**, a pair:
- **public_key** — your company's public identifier in LiqPay. Safe to expose
  client-side (it travels in the checkout payload).
- **private_key** — secret API access key. **Server-side only. Never ship to the
  browser, never commit, never log.**

Every API request is signed:
`signature = base64( sha1( private_key + data + private_key ) )`
where `data = base64( json_payload )`. (LiqPay docs also describe a sha3-256
variant for newer flows; the .NET SDKs use the sha1 scheme — match whatever your
chosen SDK implements. API `version` is currently `3`.)

These two keys are everything the app needs to create checkouts and verify
callbacks. There is no separate "client secret" beyond this pair.

---

## Sandbox / test vs live — how stages differ

LiqPay supports two ways to run non-production payments. **This is the crux of
the dev/staging/prod key story**, so read carefully:

**Option A — `sandbox=1` flag on your LIVE keys.**
Add `"sandbox": "1"` to the checkout payload. The transaction runs through the
sandbox: no real money moves, and the result status comes back as `sandbox`
instead of `success`. Same key pair as production, behaviour switched by a flag.

**Option B — dedicated sandbox keys (prefix `sandbox_`).**
When test mode is enabled on the account, LiqPay exposes a separate key pair
whose public_key and private_key begin with `sandbox_`. These only ever run test
transactions regardless of the flag.

**Recommendation for FlowOS:** treat the `sandbox` behaviour as **per-environment
config, not hard-coded**. Whichever option you use, the rule is: the *code* reads
keys + a `sandbox` boolean from configuration; the *environment* decides the
values. That way dev/staging force sandbox and only production runs live, with no
code change. (See stage table below.)

**How platform billing actually enforces this (#3211):** the mechanism isn't a
`sandbox` config bit read by the app — it's `PlatformBilling__AllowSandboxSuccess`,
a bool gating whether a LiqPay callback reporting a `sandbox` status is allowed
to activate a real subscription. Staging defaults it `true` so the flow can be
exercised end-to-end with sandbox keys; **production pins it `false` in the
compose file itself**, not merely as a default, so a host `.env` cannot turn it
on. This is what actually makes a sandbox key pair on prod harmless — it can
never complete a purchase, regardless of what keys are configured.

---

## Step 1 — Register & create a company/shop

1. Go to **https://www.liqpay.ua** → sign up / log in (LiqPay account is tied to
   a PrivatBank / Privat24 business identity; full live payouts require completing
   business verification — you can get sandbox keys before that).
2. Create a **company** (a.k.a. shop). Fill the company name, site URL, and
   description. (An account name is required before it can process payments.)
3. Open the company's **API** tab. This is where **Public key** and **Private
   key** are shown.
4. If you want test keys: enable **test mode** on the account/company — the API
   section then offers the `sandbox_`-prefixed key pair (Option B). Otherwise you
   will use the live keys with `sandbox=1` (Option A).
5. (Optional, recommended) On the API tab set:
   - **Server → Server notification URL** — your callback endpoint (per stage).
   - **Trusted IP** — restrict API to your server IPs once you have stable egress
     IPs (staging/prod). Leave empty for local dev.

> Multi-tenant note: LiqPay keys are **per company/shop**. Decide your model
> before going live — see "Tenancy model" at the end. For MVP the simplest is a
> single FlowOS-owned merchant (platform collects, settles to studios out-of-band).

---

## Step 2 — Keys per environment (Local / Staging / Production)

Map keys to the stages from `deployment.md`. Code never hard-codes keys or the
sandbox flag — both come from per-stage config/secrets (`cd-spec.md`: no secrets
in repo or workflow YAML).

| Stage | Keys to use | `sandbox` | Callback URL | Trusted IP |
|-------|-------------|-----------|--------------|------------|
| **Local (dev)** | sandbox keys (Option B) OR live keys forced `sandbox=1` (Option A) | `1` (forced) | a tunnel (e.g. cloudflared/ngrok) → `localhost` callback, or skip server callback and poll status | empty |
| **Staging** | sandbox keys, OR live keys with `sandbox=1` | `1` (forced) | `https://staging.<domain>/api/payments/liqpay/callback` | staging egress IP(s) |
| **Production** | LIVE keys | `0` | `https://<domain>/api/payments/liqpay/callback` | prod egress IP(s) |

Guidance:
- **Safest setup:** create the company in **test mode first**, get `sandbox_`
  keys, wire dev + staging to those. Complete business verification, get LIVE
  keys, wire **only production** to them with `sandbox=0`. This makes it
  impossible for a misconfigured non-prod env to touch real money even if the
  flag were wrong.
- Force `sandbox=1` in dev/staging in code based on environment, as a belt-and-
  suspenders guard, even when using `sandbox_` keys.
- Local callbacks: LiqPay's server→server callback can't reach `localhost`
  directly. Either use a tunnel that gives a public HTTPS URL, or in dev rely on
  client redirect + a manual/polled status check instead of the server callback.

---

## Step 3 — Required configuration keys (names for the app)

**These are the two configurations from the top of this guide. Every key below
is one the code actually reads — verified against `src` on 2026-08-21, not
just against this guide's own prose.**

### Platform billing (`PlatformBillingOptions`, section `PlatformBilling`)

This is what a fresh stand needs so FlowOS Pro subscriptions can be charged at
all:

```
PlatformBilling__LiqPayPublicKey    = <public_key for the platform's own LiqPay company>
PlatformBilling__LiqPayPrivateKey   = <private_key>                                # SECRET
PlatformBilling__ServerCallbackUrl  = https://<domain>/platform/billing/callback
```

`PlatformBilling__AllowSandboxSuccess` is also read from this section — see the
sandbox rule below. Empty `LiqPayPublicKey`/`LiqPayPrivateKey` are tolerated at
bind time (the app boots unconfigured) and throw a typed error only when a
charge is actually attempted — see `docs/operations/deploy-env-reference.md`
for the full row.

### Per-tenant studio connections — Development/Demo fallback only

A studio's own LiqPay merchant is normally connected through the UI (Settings)
and stored encrypted as a `PaymentProviderConnection` row, never through
config. Two config keys exist solely as a **Development and Demo fallback**,
read by `PaymentProviderCredentialResolver` when a tenant has no connection row
yet:

```
LiqPay__PrivateKey   = <sandbox private_key>   # SECRET, Development/Demo only
LiqPay__PublicKey    = <sandbox public_key>    # Development/Demo only
```

**`PaymentProviderCredentialResolver` refuses this fallback outright on
Staging and Production** (throws `payment.provider_not_connected` before the
config is even consulted, regardless of what these keys hold) — a studio on
those stands must connect through the UI. Putting a stand credential into
`LiqPay__PrivateKey`/`LiqPay__PublicKey` on staging or prod does nothing: it
will never be read. This has already happened once — a LiqPay sandbox private
key was placed there on both stands, where it sat inert while making the
stand look wired for payments (#4303).

**No other `LiqPay:*` / `LiqPay__*` key is read anywhere in `src`.** Earlier
revisions of this guide also named `LiqPay__Sandbox`, `LiqPay__CallbackUrl`,
`LiqPay__ResultUrl` and `LiqPay__ApiVersion` — none of those are consulted by
any code path today; do not provision them.

Per-stage secret storage (aligns with cd-spec.md):
- **Local:** gitignored `.env` / user-secrets.
- **Staging/Production:** the server's SOPS secret store — injected at deploy,
  never in workflow YAML or the repo.

---

## Step 4 — SDK / integration notes (.NET 10)

- LiqPay has no official .NET SDK, but the API is trivial (two base64+hash steps)
  and community packages exist:
  - NuGet `LiqPay` package, and `liqpay-dotnet` (JTOne123) which exposes
    `LiqPayClient(publicKey, privateKey)` with an `IsCnbSandbox` flag and
    checkout-form / request helpers.
  - Official SDKs for PHP/Python/Node exist as reference for the exact
    signing/payload contract.
- Given the project's "no unneeded dependencies / understand what we run" stance,
  consider implementing the thin client in-house: build `data` = base64(JSON),
  `signature` = base64(sha1(private + data + private)), POST to
  `https://www.liqpay.ua/api/3/checkout` (or render the auto-submit form).
  It's ~30 lines and avoids trusting an unmaintained package with key handling.
- **Callback verification is mandatory:** on the server→server callback, recompute
  the signature from the received `data` and your `private_key` and compare before
  trusting any payment status. Reject on mismatch. This is the single most
  important security step — without it, anyone can forge a "success".

---

## Step 5 — Security checklist (from LiqPay best practices)

- Private key **server-side only**; never in client code, browser, repo, or logs.
- **Always verify the callback signature** before acting on a payment result.
- HTTPS/TLS 1.2+ on both your site and the callback endpoint.
- Restrict API by **Trusted IP** once egress IPs are stable (staging/prod).
- Rate-limit payment-creation requests; log failed signature validations.
- Validate amount, currency, order_id, description before signing.
- Store amounts as integer minor units internally (kopecks) — convert at the edge
  (matches the UI pattern: display UAH, store kopecks).
- Production uses LIVE keys with `sandbox=0`; everything else forces `sandbox=1`.

---

## Tenancy model — both shipped

LiqPay keys are per company/shop. Two models, both implemented (not an open
decision any more — see the top of this guide):

1. **Platform merchant (simplest, suggested for MVP):** one FlowOS-owned LiqPay
   company. The platform receives payments; settlement to studios/practitioners
   is handled out-of-band (manual or a separate payout flow). One key pair, in
   platform-level config. Studios never see LiqPay keys.
2. **Per-studio merchants:** each studio registers its own LiqPay company and
   connects its own keys (stored per-tenant, encrypted). Money goes directly to
   the studio; FlowOS never holds funds. More aligned with the practitioner-first
   "you keep 100%" stance, but needs secure per-tenant key storage, an onboarding
   flow, and possibly LiqPay's agent/partner scheme (`agent_shop_create` API
   exists for programmatically creating sub-merchants under a partner group).

Model 1 is **platform billing** (`PlatformBilling__*`, Step 3 above) — one
FlowOS-owned company, config-bound. Model 2 is the **per-tenant studio
connection**, created in the UI and stored encrypted per tenant; the
`LiqPay__PrivateKey`/`LiqPay__PublicKey` config keys are only its
Development/Demo fallback, never its production path.

---

## Quick start (dev, today)

1. Register at liqpay.ua, create a company, enable **test mode**.
2. API tab → copy the `sandbox_` **public** and **private** keys.
3. For platform billing (subscriptions): put them in local `.env` as
   `PlatformBilling__LiqPayPublicKey` / `PlatformBilling__LiqPayPrivateKey`.
   For the per-tenant Payments fallback: `LiqPay__PublicKey` / `LiqPay__PrivateKey`
   (Development/Demo only — see Step 3).
4. For callbacks in dev, run a tunnel to expose `localhost`, set
   `PlatformBilling__ServerCallbackUrl` to the tunnel URL + `/platform/billing/callback`;
   or skip the server callback and poll status for now.
5. Use a LiqPay sandbox test card (from their testing docs) to exercise checkout.
6. Confirm your callback handler **verifies the signature** before trusting status.

---

## References (verify against live docs when registering)
- LiqPay documentation: https://www.liqpay.ua/doc
- Checkout API + signing: https://www.liqpay.ua/documentation/en/api/aquiring/checkout/doc
- Partner/agent shop creation: https://www.liqpay.ua/documentation/en/api/partnership/shop_create/doc
- `docs/architecture/deployment.md` — stages, secrets, health
- `docs/operations/telegram-setup.md` — sibling Telegram guide; keep tenancy decisions aligned
