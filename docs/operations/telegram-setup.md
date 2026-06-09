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

| Stage | Bot | Delivery | Public URL | Notes |
|-------|-----|----------|-----------|-------|
| **Local (dev)** | `flowos_dev_bot` | **long polling** (`getUpdates`) | none | works on localhost; no webhook, no tunnel needed |
| **Staging** | `flowos_staging_bot` | **webhook** | `https://staging.<domain>/api/telegram/<secret-path>` | set `secret_token`; restrict to Telegram |
| **Production** | `flowos_bot` | **webhook** | `https://<domain>/api/telegram/<secret-path>` | set `secret_token`; monitor `getWebhookInfo` |

Guidance:
- **Separate bot per stage is mandatory** (see delivery model above). Don't share.
- Local dev can optionally use a tunnel + webhook, but **polling is simpler on
  localhost** and avoids the 409 trap — prefer it for dev.
- When switching a token from webhook→polling, call `deleteWebhook` first
  (otherwise `getUpdates` returns 409 "webhook is active").
- Production: after deploy, the CD step should call `setWebhook` (with
  `secret_token`) as part of release, and `getWebhookInfo` in health-verify.

---

## Step 3 — Required configuration keys (names for the app)

Define these settings; supply values per stage from the secret store, never the
repo. Suggested names (mirrors the LiqPay guide style):

```
Telegram__BotToken        = <token for this stage's bot>   # SECRET
Telegram__Mode            = polling | webhook              # polling=dev, webhook=stage/prod
Telegram__WebhookUrl      = https://.../api/telegram/<secret-path>   # webhook mode
Telegram__WebhookSecret   = <random secret_token>          # SECRET; webhook mode
Telegram__BotUsername     = flowos_dev_bot                 # for building deep links
```

Per-stage secret storage (aligns with cd-spec.md):
- **Local:** gitignored `.env` / user-secrets; names documented in `.env.example`
  (names only, no values).
- **Staging/Production (cloud, Phase 2):** GitHub Environments secrets per env, or
  the server secret store — injected at deploy, never in workflow YAML.

`.env.example` additions:
```
Telegram__BotToken=
Telegram__Mode=polling
Telegram__WebhookUrl=
Telegram__WebhookSecret=
Telegram__BotUsername=flowos_dev_bot
```

---

## Step 4 — Linking a Telegram chat to a FlowOS account

A bot can only message a user who has started it; and you must map a Telegram
`chat_id` to a FlowOS user. The standard, secure pattern is **deep-linking**:

1. In FlowOS (web), generate a short-lived, single-use **link token** for the
   logged-in user; store it server-side mapped to their user id.
2. Show a link/QR: `https://t.me/<Telegram__BotUsername>?start=<link_token>`.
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
- Polling vs webhook in code: both supported by `Telegram.Bot`. Pick by
  `Telegram__Mode` config so dev polls and stage/prod use the hosted webhook
  endpoint — no code change between stages.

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
The studio onboarding flow (to-do — see backlog) needs a per-tenant BotFather setup
guide and a way for the tenant admin to enter/rotate their bot credentials.

---

## Quick start (dev, today)

1. In Telegram, @BotFather → `/newbot` → name "FlowOS (dev)", username
   `flowos_dev_bot` → copy token.
2. Put token in local `.env` as `Telegram__BotToken`, set `Telegram__Mode=polling`,
   `Telegram__BotUsername=flowos_dev_bot`.
3. Run the bot in polling mode locally (no webhook, no tunnel).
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
