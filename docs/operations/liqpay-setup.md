# LiqPay — Registration & Key Provisioning Guide

Trace ID: TRC-LIQPAY-SETUP-001
Related: deployment.md, cd-spec.md (secret handling per stage), payments module
Status: Actionable. Grounded in LiqPay docs (liqpay.ua/doc) as of 2026-06.
Verify the portal wording against the live site when you register — UIs drift.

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

Define these settings; supply values per stage from the secret store, never the
repo. Suggested names:

```
LiqPay__PublicKey        = <public_key for this stage>
LiqPay__PrivateKey       = <private_key for this stage>   # SECRET
LiqPay__Sandbox          = true|false                     # true for dev/staging
LiqPay__CallbackUrl      = https://.../api/payments/liqpay/callback
LiqPay__ResultUrl        = https://.../<return page after payment>
LiqPay__ApiVersion       = 3
```

Per-stage secret storage (aligns with cd-spec.md):
- **Local:** gitignored `.env` / user-secrets. Document required names in a
  committed `.env.example` (names only, no values).
- **Staging/Production (cloud, Phase 2):** GitHub Environments secrets per env,
  or the server's secret store — injected at deploy, never in workflow YAML.

`.env.example` additions:
```
LiqPay__PublicKey=
LiqPay__PrivateKey=
LiqPay__Sandbox=true
LiqPay__CallbackUrl=
LiqPay__ResultUrl=
LiqPay__ApiVersion=3
```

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

## Tenancy model — decide before going live (OPEN)

LiqPay keys are per company/shop. Two models:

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

This guide's stage/key mechanics apply to both; model 2 multiplies "one key pair"
into "one pair per tenant" and adds encrypted per-tenant storage + an onboarding
UI. **Pick the model with the payments domain owner before production keys are
provisioned** — it changes where keys live and the verification/trust boundary.

---

## Quick start (dev, today)

1. Register at liqpay.ua, create a company, enable **test mode**.
2. API tab → copy the `sandbox_` **public** and **private** keys.
3. Put them in local `.env` as `LiqPay__PublicKey` / `LiqPay__PrivateKey`,
   set `LiqPay__Sandbox=true`.
4. For callbacks in dev, run a tunnel to expose `localhost`, set
   `LiqPay__CallbackUrl` to the tunnel URL; or skip server callback and poll
   status for now.
5. Use a LiqPay sandbox test card (from their testing docs) to exercise checkout.
6. Confirm your callback handler **verifies the signature** before trusting status.

---

## References (verify against live docs when registering)
- LiqPay documentation: https://www.liqpay.ua/doc
- Checkout API + signing: https://www.liqpay.ua/documentation/en/api/aquiring/checkout/doc
- Partner/agent shop creation: https://www.liqpay.ua/documentation/en/api/partnership/shop_create/doc
- `docs/architecture/deployment.md` — stages, secrets, health
- `docs/operations/telegram-setup.md` — sibling Telegram guide; keep tenancy decisions aligned
