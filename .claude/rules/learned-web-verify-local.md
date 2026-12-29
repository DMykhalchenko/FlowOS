---
paths:
  - "src/Web/**"
  - "docs/ui/**"
  - ".claude/skills/verify/**"
---

# Learned gotchas — the local stand: seed, scratch rows, start-up

Trace ID: TRC-PROC-LEARNED-RULES-001

What makes a local walk lie; probes and staging are in `learned-web-verify.md`. Same entry contract as `learned-gotchas.md`.

## Entries

### A scratch SQL probe fails on a guessed column: Identity tables are PascalCase, module tables snake_case
- **Cause / check:** `column "email" does not exist` (`"AspNetUsers"."Email"`), `b.client_id` (a booking has `subject_id` + `subject_kind`), `status<>'Cancelled'` (the enum is an integer). `\d <table>` before the query; heredoc through `podman exec -i`. · 2026-12-29 · Tesseract

### A scripted card sale and phone sign-up on a local stand stop silently in three places
- **Cause / check:** the card is refused unless the studio has Pro and its LiqPay key does not start `flowos_placeholder_`; a made-up pair works with a POSTed, signed `/payments/callback`. The phone field prefixes +380 on key typing: set `.value` whole. Smooth scroll never ends in headless Chrome: scroll `instant`.
- 2026-11-29 · Brushka

### A local dev server has the release flags OFF; staging has them ON
- **Cause / check:** a local server showed no rail at 1440 and a wrong claim reached a PR; `appsettings.Staging.json` → `Release` turns 25 flags on; before a 1440 / menu / calendar measurement flatten it into `Release__<Group>__<Key>=true` env vars (`.claude/skills/verify`, `staging-flags.js`) and say in the PR which flag state the numbers are from.
- 2026-11-11 · Brushka

### The shared local database holds rows encrypted with lost DataProtection keys, so every demo seed fails there
- **Cause / check:** `/embed/s/demo-stand` answers «Сервіс тимчасово недоступний», the log says `Seed scenario … failed`, `key {…} was not found in the key ring`: the ring is `.flowos/dp-keys` in the checkout (a worktree has none) while the DB keeps rows from an older one (`grep -c "Seed scenario.*failed" .tmp/devserver.log`). Use a scratch database (`ConnectionStrings__Platform` / `__Integrations`); never reset the shared one.
- 2026-11-26 · Brushka

### A scratch payment inserted by SQL is invisible in «Оплати» unless it has an order whose payee is the studio
- **Cause / check:** `PaymentRepository.GetByTenantInWindowAsync` INNER JOINs `payments.orders` with `payee_kind = Studio AND payee_id = tenant_id`; a random `order_id` has no order, a cloned order keeps ITS payee (set `payee_id = tenant_id`). Pick amounts unique on screen; delete rows and orders after (local DB only).
- 2026-11-24 · Tesseract

### A scratch row seeded `from <table> limit 1` takes ANOTHER tenant's id, and the probe reads the old state
- **Symptom:** the shop counter stayed «2 з 3» after a third product was inserted (#12216 layer 9).
- **Cause / check:** the demo seed holds other tenants' rows, so `select …, tenant_id, … from shop.products limit 1` copied a foreign tenant. Read the tenant from `"AspNetUsers".tenant_id` of the signed-in account and write it literally; after the insert `select tenant_id='<T>', name` to see which rows are the stand account's.
- 2026-12-06 · Tesseract

### A scratch request that «stopped being listed» was the evening tariff, not a regression
- **Symptom:** the host's «Шукають зал» block vanished after a rebuild though the probe fixture was unchanged (#12320 layer 4).
- **Cause / check:** the request (19:00, ceiling 400 ₴) is read against `RentalTerms.PriceOf`, and the demo hall's evening price is 600 ₴ from 18:00. Before debugging the page, set `max_hour_price_kopecks = null`: if the block returns, the fit rule is the answer.
- 2026-12-07 · Tesseract

### A local server boots as Production, and a Pro purchase walk answers `provider_not_configured`
- **Check:** pass `ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://0.0.0.0:5000` with `--no-launch-profile`; set `PlatformBilling__Provider=LiqPay` and a made-up key pair, or the click also leaves a 1-day bridge trial (#11995). · 2026-12-02 … 12-04

### A seed scenario listed in no `SeedProfile` never runs on any stand, and every guard stays green
- **Check:** a new scenario goes into `SeedProfile` in the same PR; `StandCatalog.InNoProfile` keeps the guard green (#10657, three weeks). · 2026-12-11

### Counting the database queries of ONE request
- **Check:** `Serilog__MinimumLevel__Override__Microsoft.EntityFrameworkCore.Database.Command=Information` (the `Logging__LogLevel` form does nothing), send a `traceparent`, count `Executed DbCommand` lines with that `"@tr"`; a whole-log count includes the workers. · 2026-12-15
