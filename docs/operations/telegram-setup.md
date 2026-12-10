# Telegram Bot — Registration & Token Provisioning Guide

Trace ID: TRC-TELEGRAM-SETUP-001
Related: deployment.md, cd-spec.md (secret handling per stage), liqpay-setup-guide.md,
Notifications module, personas (Telegram as a channel adapter)
Status: Actionable. Grounded in core.telegram.org/bots docs as of 2026-06.
Verify wording against the live BotFather flow when you register — UIs drift.

---

## What Telegram gives you

Telegram bots are created and managed through **@BotFather** (Telegram's official
bot, blue verified checkmark). BotFather issues, per bot:
- **Bot token** — a string like `123456789:AAExampleTokenxxxxxxxxxxxxxxxx`. This is
  the *only* credential. It authenticates every Bot API call. **Anyone with the
  token fully controls the bot** → server-side only, never committed, never logged,
  never in client code.

There is no separate public/secret pair (unlike LiqPay). One token = full control.
You interact with Telegram over an HTTPS interface (the Bot API), base
`https://api.telegram.org/bot<token>/<method>`.

---

## Delivery model — the crux of the per-stage story

A bot receives updates (messages, button taps) in one of **two mutually exclusive**
ways. This decides how stages differ, so read before provisioning:

**Long polling (`getUpdates`)** — the bot repeatedly asks Telegram for updates.
- No public URL needed → works on `localhost`. Ideal for **local dev**.
- Telegram **rejects concurrent `getUpdates` on the same token**: two processes
  polling one token → `409 Conflict`. **One token cannot be polled from two places
  at once.**

**Webhook (`setWebhook`)** — you register an HTTPS URL once; Telegram POSTs each
update to it.
- Needs a public HTTPS endpoint on port 443/80/88/8443. Right for **staging/prod**.
- Scales across instances (stateless), no polling loop.
- Verify authenticity with **`secret_token`**: set it on `setWebhook`; Telegram
  then sends header `X-Telegram-Bot-Api-Secret-Token` on every call — reject if it
  doesn't match. (Also keep the webhook path secret, e.g. include the token/UUID.)

**Critical consequence — one token per running environment.** Because a token can
have only one active webhook AND can't be polled concurrently, **dev, staging, and
production must each have their OWN bot/token.** You cannot safely share one bot
across stages — staging setting a webhook would steal updates from production, and
local polling would 409 against a stage's webhook. This is the Telegram equivalent
of LiqPay's per-stage keys.

---

## Step 1 — Create a bot with BotFather

Do this **once per environment** (dev, staging, prod → three bots).

1. Open Telegram, search **@BotFather** (confirm the blue verified checkmark) →
   `/start`.
2. Send `/newbot`.
3. Set a **name** (display name, e.g. "FlowOS (dev)").
4. Set a **username** — must be unique, end in `bot` (e.g. `flowos_dev_bot`,
   `flowos_staging_bot`, `flowos_bot`). Stage-suffix the non-prod ones.
5. BotFather returns the **token** — copy it immediately into your secret store.
6. Recommended BotFather config per bot:
   - `/setdescription`, `/setabouttext`, `/setuserpic` — profile.
   - `/setcommands` — the bot's command list (e.g. `start`, `bookings`, `help`).
   - `/setprivacy` — **leave Privacy Mode ON** (default) unless the bot must read
     all group messages. For a notifications/DM bot, ON is correct and safer.
7. Repeat `/newbot` for each stage (or use `/token` to regenerate, `/revoke` to
   invalidate a leaked token).

> No business verification needed (unlike LiqPay). A bot can send messages only to
> users who have started it (or to groups it's added to) — see account linking.

---

## Step 2 — Bot/token per environment (Local / Staging / Production)

Map to the stages from `deployment.md`. Code never hard-codes the token or the
delivery mode — both come from per-stage config/secrets (`cd-spec.md`: no secrets
in repo or workflow YAML).

| Stage | Bot model | Delivery | Webhook base (`Telegram:WebhookBaseUrl`) | Notes |
|-------|-----------|----------|------------------------------------------|-------|
| **Local (dev)** | per-studio (connect in admin) | webhook via tunnel (or polling for a quick debug loop) | `https://<your-tunnel-host>` (or unset → request host) | webhook needs a reachable public base, e.g. a tunnel |
| **Staging** | per-studio | **webhook** | `https://staging.<domain>` (live: `https://staging.mykhalchenko.org`) | app builds + registers the webhook on bot connect |
| **Production** | per-studio | **webhook** | `https://<domain>` | same; monitor `getWebhookInfo` |

The full webhook URL is **not** set by hand. On bot connect (Step 3) the app builds
it as `{Telegram:WebhookBaseUrl}/telegram/webhook/{webhookToken}` — a per-studio
opaque `webhookToken` — and calls `setWebhook` with a per-studio `secret_token`
(verified via the `X-Telegram-Bot-Api-Secret-Token` header on every inbound call).

Guidance:
- **Separate bot/token per tenant per stage** — the token lives in the studio's
  `TelegramBotConfig` (DB), never shared across studios or stages.
- `Telegram:WebhookBaseUrl` is the **only** app-level Telegram setting; set it per
  stage so connect builds the right public URL. If unset, the app falls back to the
  inbound request host.
- The webhook path must be reachable by Telegram — see **Access bypass** below.
- When switching a token webhook→polling for local debugging, call `deleteWebhook`
  first (else `getUpdates` returns 409 "webhook is active").

### Access bypass (staging/prod behind Cloudflare Access)

The app is fronted by Cloudflare Access, but Telegram's servers cannot pass an
Access login. Add **Bypass** policies for these paths, or Telegram POSTs are blocked:
- `<host>/telegram/webhook` — the per-studio webhook endpoint (covers
  `/telegram/webhook/{webhookToken}`).
- `<host>/api/telegram/miniapp/auth` — the Mini App `initData` auth exchange.

The bypass only removes the Access gate — authenticity is still enforced by the app
(per-studio `secret_token` on the webhook; `initData` validation against the bot
token for the Mini App). Staging `staging.mykhalchenko.org` already has these bypass
apps configured.

---

## Step 3 — Configuration: one app setting vs per-studio credentials

The implemented model is **per-studio bots** (see Tenancy below), so bot
credentials are **not** app config — they live per tenant in the DB. There is
exactly one app-level Telegram setting:

```
Telegram__WebhookBaseUrl = https://staging.mykhalchenko.org   # per stage; public base for webhook URLs
```
- Delivery: host `.env` → compose `${Telegram__WebhookBaseUrl}` passthrough, recorded in the
  SOPS-encrypted `secrets/<stand>.sops.env` in the private `flowos-ops` repo (not this one — see
  `deploy-env-reference.md`), decrypted at `deploy run`. Never in workflow YAML — this project has
  no GitHub Actions.
- If unset, the app derives the base from the inbound request host (works, but pin
  it explicitly for staging/prod).

**Per-studio credentials (NOT in config / `.env`)** — a studio admin connects their
bot in the FlowOS admin UI (Settings → Telegram → Connect; `POST /admin/telegram/connect`
with the bot token). The app then:
- validates the token, stores `BotToken` + a generated `WebhookToken` +
  `WebhookSecret` in the tenant's `TelegramBotConfig` (DB, `ITenantOwned`, encrypted);
- registers `setWebhook` at `{Telegram:WebhookBaseUrl}/telegram/webhook/{WebhookToken}`
  with that `secret_token`.

So the bot token is entered once per studio by its owner and never appears in repo,
`.env`, compose, or logs. `.env.example` therefore needs only:
```
Telegram__WebhookBaseUrl=
```

---

### Platform bot webhook — single instance, no connect flow, register by hand

Everything above is the **per-studio** bot. The **platform** bot (`Telegram:PlatformBot`,
ADR-0005/#4823) is different in one way that matters here: it is FlowOS-operated, one
instance, with no studio-facing "connect" action — so there is no handler that ever calls
`setWebhook` for it the way `ConnectTelegramBotHandler` does for a studio's bot. Registering
it is a **manual operator step**, done once per stand (and again whenever `WebhookToken` or
the bot token is rotated):

```
curl "https://api.telegram.org/bot<PlatformBot:BotToken>/setWebhook" \
  -d "url=<Telegram:WebhookBaseUrl>/telegram/platform-webhook/<PlatformBot:WebhookToken>" \
  -d "secret_token=<PlatformBot:WebhookSecret>"
```

**One platform bot per stand, never shared** (flowos-ops#3328). Telegram keeps one webhook per
bot, so two stands on one token take it from each other: prod's Telegram sign-in went to staging
on 2026-12-09. Each stand has its own bot, with its own `Telegram__PlatformBot__BotToken`,
`BotUsername`, `WebhookToken` and `WebhookSecret` in its own store: prod `@flowos_verification_bot`,
staging `@flowos_staging_bot`. A staging value reaches the host `.env` through
`flowos secrets set … --stand staging --confirm`. A commit straight to `secrets/staging.sops.env`
does not reach the host (flowos-ops#3338). Recreate the stand after either.

This was lost silently once already (#5399): after a prod promotion made Telegram the
only sign-in door besides social login, the webhook was found unregistered days later,
with no error anywhere — the endpoint answers `200 OK` to every request including an
unregistered/misrouted one (see `PlatformTelegramWebhookEndpoints`), so a reachability
probe against it proves nothing about registration.

Since #5399, `/health/deep` runs `platform-telegram-webhook`
(`PlatformTelegramWebhookHealthCheck`): it calls `getWebhookInfo` and compares the
registered URL against `{Telegram:WebhookBaseUrl}/telegram/platform-webhook/{WebhookToken}`
for **this** stand, going `Degraded` — never silently passing — when it is unregistered,
the API call fails, or the registered URL points at a different stand entirely. Check
`/health/deep` (or the platform bot row there) after any prod promotion, token rotation,
or `WebhookBaseUrl` change, rather than assuming the manual step was remembered.

---

## Step 4 — Linking a Telegram chat to a FlowOS account

A bot can only message a user who has started it; and you must map a Telegram
`chat_id` to a FlowOS user. The standard, secure pattern is **deep-linking**:

1. In FlowOS (web), generate a short-lived, single-use **link token** for the
   logged-in user; store it server-side mapped to their user id.
2. Show a link/QR: `https://t.me/<studio-bot-username>?start=<link_token>` (the
   studio's own bot username, from its `TelegramBotConfig`).
3. User taps it → Telegram opens the bot and sends `/start <link_token>`.
4. The bot receives the `start` payload, looks up the link token, and binds that
   Telegram `chat_id` to the FlowOS user (then invalidates the token).
5. Now FlowOS can send that user reminders by `chat_id`.

Notes:
- `start` payload is limited (~64 chars, `A-Za-z0-9_-`) — use an opaque random
  token, not raw user data.
- Make link tokens short-lived and single-use; never put the FlowOS user id or any
  PII directly in the deep link.
- Store `chat_id` per user (and per tenant if multi-tenant) so sends are targeted.

---

## Step 5 — SDK / integration notes (.NET 10)

- Primary library: **`Telegram.Bot`** (NuGet) — the most popular .NET client, wraps
  the full Bot API; recent versions target modern .NET (8+ recommended; works on
  .NET 10). Note the v22 migration guide if adapting older snippets.
- Alternatives: `Telegram.BotAPI` (very complete, tracks Bot API 10.x),
  `TelegramBot.NET` (ASP.NET-Core-controller-style handlers). For a notifications
  channel adapter, `Telegram.Bot` is the safe default.
- Architecture fit: Telegram is a **channel adapter** (per personas), not a core
  domain. Keep it behind an interface in the Notifications module — the domain
  emits a "notify user X" intent; the Telegram adapter resolves `chat_id` and
  sends. This keeps it swappable and out of the domain (no cross-module leak).
- Runtime delivery is **webhook** (per-studio): the app dispatches inbound updates
  by the `{webhookToken}` path to the owning tenant's `TelegramBotConfig`. Polling
  (`Telegram.Bot` supports it) is only a manual local-debug aid, not the wired path.

---

## Step 6 — Security checklist

- Bot token **server-side only**; never in client code, browser, repo, or logs.
  Treat like a password; `/revoke` in BotFather immediately if leaked.
- **Webhook**: always set and verify `secret_token` (header
  `X-Telegram-Bot-Api-Secret-Token`); use a secret/unguessable webhook path; HTTPS
  only (TLS 1.2+).
- **Separate bot/token per stage** — never point staging at production's bot.
- Keep **Privacy Mode ON** unless there's a concrete need to read all messages.
- Deep-link tokens: short-lived, single-use, opaque (no PII).
- Rate-limit and validate inbound updates; log failed secret-token checks.
- Respect Telegram's send limits (≈30 msg/sec overall, ≈1 msg/sec per chat) —
  queue/throttle broadcast-style notifications.
- Store only what's needed (`chat_id`, link state); treat `chat_id` as personal
  data under the project's GDPR stance.

---

## Tenancy model — DECIDED: per-studio bots

**Resolved.** The current implementation chose **model 2 — per-studio bots**. Each
tenant has its own `TelegramBotConfig` entity (stored encrypted per tenant) with its
own `BotToken`, `WebhookToken`, and `WebhookSecret`. The webhook router
(`/telegram/webhook/{webhookToken}`) dispatches to the correct tenant by the opaque
webhook path token.

This is the practitioner-first "white-label" model: each studio registers its own
bot. The decision is encoded in the domain model; `TelegramBotConfig` is
`ITenantOwned`. See `docs/architecture/telegram-bot-runtime.md` for the runtime
architecture and `docs/adr/0005-telegram-channel-adapter-architecture.md` for the
ADR.

Stage mechanics: "one token per stage" becomes "one token per tenant per stage".
The tenant admin enters/rotates their bot credentials via the admin connect flow
(Settings → Telegram → Connect; `POST /admin/telegram/connect`), which stores them
in the studio's `TelegramBotConfig` and registers the webhook. What remains on the
backlog is a polished per-tenant BotFather onboarding guide for studio owners.

---

## Quick start (dev, today)

1. In Telegram, @BotFather → `/newbot` → name "FlowOS (dev)", username
   `flowos_dev_bot` → copy token.
2. Set `Telegram__WebhookBaseUrl` to your local tunnel host (webhook needs a public
   base); leave it unset only if testing against the request host.
3. Connect the bot in the admin UI (Settings → Telegram → Connect) and paste the
   token — it is stored per-studio in the DB, never in `.env`. The app registers the
   webhook automatically.
4. Test account-linking: generate a link token in FlowOS, open
   `https://t.me/flowos_dev_bot?start=<token>`, confirm the bot binds your
   `chat_id` to your FlowOS user.
5. Send yourself a test reminder by `chat_id`.
6. Before any webhook work, confirm `getWebhookInfo` shows no webhook (so polling
   won't 409).

---

## References (verify against live docs when registering)
- Telegram Bot API: https://core.telegram.org/bots/api
- BotFather / features (deep linking): https://core.telegram.org/bots/features#deep-linking
- Webhook guide: https://core.telegram.org/bots/webhooks
- Telegram.Bot (.NET): https://github.com/TelegramBots/Telegram.Bot · https://telegrambots.github.io/book/
- `docs/architecture/deployment.md` — stages, secrets, health
- `docs/architecture/telegram-bot-runtime.md` — runtime architecture (webhook processor, update routing)
- `docs/adr/0005-telegram-channel-adapter-architecture.md` — tenancy + adapter ADR
- `docs/operations/liqpay-setup.md` — sibling payments guide
