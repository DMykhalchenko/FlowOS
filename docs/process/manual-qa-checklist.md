# Manual QA — Role Walkthrough Checklist

Trace ID: TRC-PROC-MANUAL-QA-001

**This is a living, periodically-rerun document, not a one-off report.** Each round updates it in
place — mark a scenario's verdict, add a newly-touched route to *Sitemap Coverage*, append a newly
found defect — rather than replacing it or starting a fresh doc next time. Coverage accumulates
across rounds; a round that resets to a blank slate throws away every prior round's work.

It is a **complement to, not a substitute for**, `claims.js` / the UI Definition-of-Done gate
(`.claude/skills/verify/`) on individual PRs — that gate is per-change and automated; this is a
periodic, cross-cutting sweep of what a real person hits first, organized by role rather than by
diff.

**Source of the seed round**: 2026-08-27, testers Tesseract + Yoda, target `staging.mykhalchenko.org`,
via `cdpshot.js --public` (anonymous) and `claude-in-chrome` (authenticated, human-logged-in —
credentialed login is a step the auto-mode classifier blocks an agent from doing itself). Originally
compiled as a private Claude Artifact; ported here by #4624 so it accumulates instead of resetting.

## How to use this doc on a rerun

1. Pick up where *Sitemap Coverage* → *Not yet touched* left off, or re-verify a scenario whose
   underlying code changed since its last PASS.
2. Update a scenario's own row (verdict + evidence + date) in place. Do not duplicate the row.
3. Move a route from *Not yet touched* to a scenario row once it has actually been exercised —
   don't just delete it from the list.
4. A defect found live gets filed as its own issue (`gh issue create` or `flowos issue create`,
   per `AGENTS.md` → *Multi-repo*) and linked from the scenario row that found it; this doc records
   the verdict and evidence, not the fix.
5. Update the *Session close-out* block with the new round's date and defect count.

## Legend

| Verdict | Meaning |
|---|---|
| PASS | Verified live, works as specced |
| INCONCLUSIVE | Could not observe the precondition, or the result doesn't settle the claim — not a pass |
| FAIL | Reproduced defect; filed as its own issue |
| PARKED | No implementing UI/code located, or out of scope for this round |
| TODO | Not yet attempted |
| NOTE | Observation worth recording, not a defect |

## Session close-out — 2026-08-27 round

Both testers' lists done for the round. 4 real defects filed: **#4610** (public seat-count
placeholder, fixed same session), **#4614** (Shop reachable without Pro — no paywall gate),
**#4622** (Discover/Favorites tab content — filed as a swap, investigated live by #4624/Tesseract
on 2026-08-28 and closed: the tab↔content mapping is correct end to end, 26/26 existing
`RoleBasedFeedAssistProviderTests`/`FeedGroupPolicyTests` pass; the apparent swap is Ukrainian
copy sharing the "обран-" root between «Обране» (Favorites) and «обрані практики» (Discover's
discipline-filter card) plus an intentional shared "find practitioners" card for an empty
Favorites with no follows — see the issue's closing comment for the full trace). An earlier
copy-formula discrepancy on `/pricing` is a NOTE, not filed. Two INCONCLUSIVE items worth a second
pair of eyes: the Практика panel staying empty after 2 sealed occurrences, and the "У вас вже є
підписка" vs "Безкоштовний план" contradiction on the billing/plans page. Fixtures left on
demo-stand, all named for easy cleanup: 3 throwaway slots ("QA TEST" / "QA TEST 3" — already
deleted / "QA TEST 4") and 1 membership ("QA TEST membership") — the two remaining slots are now
sealed history, safe to leave or delete at will.

## Landing · Guest

Owner: Tesseract. Unauthenticated visitor. No login needed — verified with `cdpshot.js --public`
against the live staging origin, cookies cleared, both themes.

| Scenario | Route | Status | Evidence |
|---|---|---|---|
| Hero renders once, both themes (heading + tagline, no duplication, theme carrier `html[data-theme]`) | `/` | PASS | DOM count of hero heading = 1 in both light & dark. Apparent duplication on a scaled screenshot thumbnail was a rendering artifact, not real — checked against live `document.body.innerText`. |
| Pricing shows both subject tiers (#4556/#4572 — Practitioner AND Studio subscription, matching `SubscriptionPlanPricing`) | `/pricing` | PASS | Практик 500 / 2 700 / 5 000 ₴, Студія 1 500 / 8 100 / 15 000 ₴. Confirmed independently by both testers. |
| Client-portability copy matches DEC-097 (#4546 → DEC-097 → #4576 — the promise text, not a raw-export claim) | `/`, FAQ | PASS | Exact DEC-097 formula — "Вони лишаться твоїми... студія приймає твою практику, а не володіє нею" — found in the landing FAQ's `textContent` (a collapsed native `<details>` — `innerText` misses it, first pass got this wrong). `/pricing` uses a shorter, different sentence ("Зв'язок з учнями — залишається з вами, навіть якщо ви підете зі студії") — doesn't overclaim, but is not the same formula. Re-verified against redeployed sha `efa2fb6b`. |
| FAQ accordion (native `<details>`) — not a defect; a synthetic click at fixed coordinates may not toggle `open`, content is present in DOM regardless | `/`, FAQ | NOTE | Read via `textContent` instead of relying on visual toggle. Flag for future runs, not a bug report. |
| Maps clean-degrade (#4518 — a broken/slow map must degrade without breaking the surrounding page) | `/s/{slug}` | TODO | Not yet run. |
| Registration flow | `/account/register` | TODO | — |
| Unknown route → 404 | any nonexistent path | PASS | Real unmatched route redirects cleanly to the branded `/error/404` page, not a raw framework error. |

## Client · Student

Owner: Yoda. Requires a login the auto-mode classifier blocks agents from performing themselves —
the human logs the session in, testing continues from there. Session account:
`stand.student@demo.flowos.ua` on demo-stand.

| Scenario | Route | Status | Evidence |
|---|---|---|---|
| Cancel sheet offers "notify the teacher" (#4496 — was assumed a regression, resolved as intentional) | `/me/event` | PASS | Owner ruling 2026-08-27 (Option A): checkbox intentionally removed from canon, not implemented — "no production behaviour changes: the sheet already renders what A describes." Sheet's current control set (trust warning + mandatory reason, no checkbox) matches the corrected spec. Confirmed via PR discussion, not a live defect. |
| Notification settings — Telegram wait-bind (#4514 — link a pending Telegram binding from the settings screen) | `/me/settings` | PASS | `/me/settings` → Сповіщення → "Вже написали боту? Введіть код" opens `#telegram-adoption-code` + Підтвердити. Invalid code (ZZZZ99): binding stayed "Не підключено" (did not activate), UI showed a failure message ("Не вдалося зберегти") — AC "activates nothing and says so" satisfied. Minor note: message is generic, doesn't distinguish unknown/expired/used/wrong-tenant — plausibly a shared save-failure banner, not code-specific; not filed as a defect. |
| Post-class reflection form (trust surface — sealed occurrence within 24h shows a real reflection prompt) | `/me/reflection/{id}` → `/me/close/{id}` | PASS | Full cycle: correct redirect, "ПОДІЯ ЗАВЕРШИЛАСЬ" + trust question → private non-numeric picker (studio · space, Зміцнила/Послабила/Пізніше) → saved → "Дякуємо — ваш сигнал збережено (1)". Matches the documented private tier-free trust mechanic. |
| Booking + waitlist flow | `/calendar`, `/s/{slug}/book` | TODO | — |
| ~~Live bug found: Discover/Favorites tabs swapped~~ — filed as #4622, **closed 2026-08-28: not a code defect** (see Session close-out above) | `/me/feed` | RESOLVED | Was: "clicking «Досліджуй» renders the Favorites empty-state; clicking «Обране» renders the Discover-style prompt." Investigated live via CDP against the exact repro (`s5.student1@demo.flowos.ua`, forced-empty Discover): both tabs activate their own correct id, and the copy that read as swapped is `FeedAssist.Discover.EmptyTitle`/`FeedAssist.Student.FindTitle` respectively — correct per `RoleBasedFeedAssistProvider.cs`, confusable only by the shared Ukrainian "обран-" root. |

## Practitioner · Host

Owner: Tesseract. Human-logged-in as the shared demo host account ("Демо Викладач"). Read-only this
round — no save/create actions taken, to avoid colliding with the shared fixture while account
assignment was still being sorted out.

| Scenario | Route | Status | Evidence |
|---|---|---|---|
| Client relationships tab — empty AND populated (#4577 — was assumed by a peer to have no UI; disproved by code + live check) | `/practitioner/settings` → Клієнти | PASS | Empty-state copy matches DEC-097 portability language. After sealing an occurrence with stand.student present, the relationship appeared correctly: "stand.student · Відколи 27 серп. 2026 · востаннє 27 серп. 2026 · 1 дія" — full control pair (before/after), not just the empty half. |
| Trust ledger reflects a sealed occurrence (Host·Space act recorded for the demo-stand class) | `/practitioner/settings` → Довіра | PASS | 1 act, "Присутність підтверджено", 26 серп 2026 — matches the "Відбулося" event on `/calendar`. |
| Disciplines settings | `/practitioner/settings` → Дисципліни | PASS | Renders, selection state (Флоу) persisted correctly. |
| Google Calendar connection state | `/practitioner/settings` → Google Календар | NOTE | Shows "Під'єднання…" (Connecting) — a genuine persisted state (stalled OAuth round-trip on the shared fixture), matches the documented Connecting-state UI in code. Not a rendering bug; worth a clean retry on a fresh account. |
| Shop ("Магазин") reachable without Pro — live bug found this round, filed as #4614 | `/admin/shop/products/new` | FAIL | Free-plan account (confirmed via `/practitioner/settings` → Підписка = "Безкоштовний план") reaches the full product-create form with no paywall gate — no source-level gate found either (grepped `Admin/Shop/*.razor` for paywall/gate references, zero hits). #4564 (payment-provider connection gate) does NOT cover this — it's scoped to `ConnectPaymentProviderCommand` only. Did not create a real product; cancelled out. **Same pattern in Досягнення**: `/admin/gamification` (also Pro-only per `/pricing`) is likewise reachable with no source-level gate — no separate issue filed, likely the same root cause (paywall gating never extended past payment-provider connections). |
| Notification audit log | `/admin/notifications` | PASS | Full per-tenant delivery log — recipient, channel (Email), timestamp, status. Independently confirms the booking-confirmed and class-completed notifications this session already triggered. |
| Payments feed / record a payment | `/admin/payments` | PASS | Renders with existing pending cash payments (350₴, older classes). Not exercised further (no new payment recorded). |
| Privacy controls (GDPR) | `/admin/settings` → Приватність | PASS | Cookie management, "Запросити копію даних", "Запросити видалення" all render correctly. Deliberately not clicked — both trigger real, consequential requests on a shared account. |
| Practice-depth panel | `/practitioner/settings` → Практика | INCONCLUSIVE | Still "Даних практики ще немає" after TWO sealed occurrences exist on the account (one from before this session, one sealed live during it). Leaning toward worth a look rather than "just needs more data" — not filed, needs someone who knows the intended threshold/trigger. |
| Public iCal feed | `/practitioner/settings` → Публічний фід | PASS | Enabled, real signed `.ics` URL rendered, rotate/disable controls present. |
| Create a class | `/calendar` → Додати подію | PASS | Correctly refuses a start time already in the past ("Не можна створити заняття, яке вже почалося в минулому") and a room double-booked in the same window ("Цей зал вже зайнято іншим заняттям у цей час"). Three throwaway slots created for this round's live-mutation testing. |
| Reschedule a class | `/admin/schedule/{id}/edit` | PASS | Moved an unbooked throwaway slot from 27 Aug to 28 Aug; disappeared from the old day, appeared correctly on the new one. |
| Delete (cancel) a class | `/admin/schedule/{id}/edit` | PASS | Irreversible-action confirmation gate: "Скасування цієї події сповістить записаних учасників і є незворотним." Confirmed → slot removed from the calendar. |
| Booking notification reaches the host | `/me/notifications` | PASS | "Хтось записався на ваше заняття" (Email) appeared within the minute of the student's booking — outbox → consumer pipeline confirmed live, not just via code (ADR-0015). |
| Live bug found: seat-count placeholder — not planned, surfaced this round, filed as #4610, already picked up by a peer | `/s/demo-stand` | FAIL | Public studio schedule card shows literal `"залишилось {0} місце"` when a slot has exactly 1 seat left — `StudioPublicHomePage.razor` `SeatsLabel()` singular branch calls the localizer with no format argument. The booking page itself (`/book/{id}`) formats it correctly — bug is local to one widget. |
| Temporary host role (#4548 / DEC-098 — decision-log only per both testers' check; no UI found) | — | PARKED | No implementing code located this round. |
| Studio admin: create a membership | `/admin/memberships/new` | PASS | Client search + assign, count-based plan (5 visits), correct UTC→local expiry conversion (00:00 UTC → 03:00 EEST display). This account turned out to hold studio-admin as well as host — unblocks studio-admin checks neither tester expected to reach this round. |
| Booking auto-covered by an active membership | `/s/demo-stand/book/{id}` | PASS | Priced slot (50₴) with an active membership on the account: "Ваш активний абонемент покриває це заняття — оплата не потрібна", no payment-method picker shown, booking confirmed directly. A same-price slot with NO price (0₴) showed no payment/membership UI at all — free slots don't reach the membership path (expected, not a bug). |
| Visit consumption timing — end to end, confirmed | domain code + live seal | PASS | `ConsumeVisitCommand` / `ISealedVisitConsumptionPort` (Attendance module) — consumption tied to a sealed occurrence, not booking, by design. Confirmed live: "Залишилось візитів" read 5 before seal, 4 immediately after — the full booking → seal → consume cycle works exactly as the source predicts. |
| Cancel a booking (student side) | `/me/event/{id}` cancel sheet | PASS | Full cycle on a real booking (Yoda): reason entered, confirmed → "Запис скасовано", seat freed back to 12/12. |
| 24h cancellation deadline gate | `/me/event/{id}` | PASS | A booking inside the 24h window shows no Cancel button at all — only "Скасувати можна не пізніше ніж за 24 год до початку заняття". Confirmed by Yoda on a real near-term booking. |
| Platform subscription checkout (Pro) — requested: purchase-flow variations (Practitioner/Studio × month/6mo/year) | `/admin/settings/billing/plans` | NOTE | Checkout itself isn't built yet — page states "Повне порівняння можливостей за планами — незабаром" (coming soon), no plan/payment selector reachable. Separately: this page says "У вас вже є підписка" while Налаштування → Підписка shows "Безкоштовний план" as current — a real discrepancy, worth someone's follow-up (not filed yet, just flagged). |
| Trial-class type / cancellation policy settings | `/calendar` → Додати подію, `/admin/settings` | NOTE | Event-type picker only offers Заняття / Серія занять / Майстер-клас — no distinct "trial class" type. No dedicated cancellation/booking-policy settings screen found under `/admin/settings`. Possibly not implemented yet, or lives somewhere not yet checked (student-side cancel sheet?) — flagged, not filed as a defect. |
| Studio-admin surfaces reachable this round — discovered mid-session, this account carries both roles | `/admin/settings`, `/admin/memberships` | PASS | Студія (business info, logo, timezone=UTC, accepted disciplines, social login toggles) — PASS. Telegram-бот tab shows a connected bot (@flowos_qa_tenant_bot) with one announcement group already registered 27.08 — the studio-bot-in-groups epic (#4527 cluster) IS partially reachable from here after all, though actual Telegram delivery still needs the Telegram side. `/platform/subscriptions` correctly gates as platform-only ("Доступ лише для платформи") — confirms this account does NOT have platform-admin, so discount-admin (#4571) stays out of reach. |

## Studio · Admin

Owner: Yoda. Needs a platform-admin or studio-admin login, not yet arranged this round.

| Scenario | Route | Status | Evidence |
|---|---|---|---|
| Grant/revoke a subscription discount (#4571/#4579 — `GrantSubscriptionDiscountCommand`) | `/platform/subscriptions` | PASS | 2026-09-08 (Tesseract): granted `stand.host@demo.flowos.ua` the `PlatformAdmin` role via a scoped, announced staging DB write to unblock this row. 10%/1-period discount granted live on Демо-стенд's subscription, rendered correctly ("Зі знижкою" group, "підписок: 2 · зі знижкою: 1"), then revoked via the confirm-dialog flow. **Revoked 2026-09-16 (#5721):** the grant outlived the QA round it was made for and, because a demo/stand account's password is documented in `.claude/skills/verify/SKILL.md`, sat as a live platform-admin escalation path behind nothing but Cloudflare Access. `Platform:Admins` on staging still names only the owner's real email, so this row needs a fresh scoped grant — not a re-registration surviving from this note — the next time it's exercised. |
| Remove a subscription discount (#4575) | `/platform/subscriptions` | PASS | Same round as above — "Зняти" → confirm dialog ("Причина не зберігається — щоб повернути знижку, її доведеться надати заново") → subscription returned to "Решта", count back to 2/0. |

## Telegram · Studio Bot in Groups

Owner: parked. #4527 / #4528 / #4596 / #4599 — scheduling events reach a studio's Telegram
announcement group. No browser surface: verification is Telegram-side (message actually posted,
collapses per-series not per-occurrence). Out of scope for this round.

| Scenario | Route | Status | Evidence |
|---|---|---|---|
| Class series → one announcement, not one per occurrence | Telegram group | PARKED | Needs a Telegram-side check, not a browser one. |

## Platform · Admin

Owner: parked. No recent feature cluster identified under this role this round — parked until one
surfaces.

## Hoteling (DEC-094)

Owner: planned, next round. "The practitioner is the customer, the studio rents space, and the
event's owner takes the money." Added to the plan per request; only touched incidentally this round
through Practitioner/Host checks above — needs a dedicated pass with two independent studios/venues
to exercise the actual rental relationship.

| Scenario | Route | Status | Evidence |
|---|---|---|---|
| Practitioner rents a space (venue picker) | `/practitioner/venues` | PASS | Touched incidentally this round — renders, "Простір студії · 20 ос." listed with Додати/manage actions. Not exercised as an actual cross-studio rental yet. |
| Client relationship survives a venue change (#4546 → DEC-097 — the core hoteling promise: "the client base is yours, not the venue's") | `/practitioner/settings` → Клієнти | INCONCLUSIVE | UI confirmed to render (see Practitioner/Host section above). Actual portability across two different venues not yet exercised — needs a second studio fixture. **2026-09-07 (QA):** still blocked on the same fixture — relayed to owner/team over chat, not yet resolved this round. |
| Temporary host role grant (#4548 / DEC-098) — invite→propose→accept | Спільнота → Люди (`Запросити`), `/practitioner/host-leases/new`, `/practitioner/host-leases` | PASS, end to end | **2026-09-07 (QA):** built live on the shared staging stand: invited a practitioner-collaborator (accepted), proposed a 100 UAH/week host-lease (accepted). All three steps worked cleanly. One UX note, not a defect: the collaborator list (Спільнота → Люди) shows no visual indicator for who is already invited — you must open each card's detail to see the "Запрошено"/standing label; flagged, not filed. One transient false alarm: mid-round, a staging redeploy dropped the Blazor circuit and made "Запросити" a silent no-op until a hard refresh — not a product defect, see `AGENTS.md` → single-container circuit-drop behavior. |
| RentCharge — practitioner's own owed-across-venues view (#4642) | `/practitioner/rent-charges` | PASS | **2026-09-07 (QA):** renders the correct empty state ("Нічого не винні") for `stand.host`, and correctly stayed empty after the class below was created (matches the FAIL row: no charge was ever raised). |
| RentCharge raised on a class created under an accepted lease (#4647) | `/admin/schedule/new` → `/me/feed` (`RentChargeFeedItem` → `RentChargeDetail`) | **FAIL — filed as #5357** | **2026-09-07 (QA):** completed the fixture above, then created a class in the leased hall/window with the lease-holding practitioner as Викладач. No RentCharge was ever raised (checked both the payer view above and the landlord `/me/feed`) — confirmed from source, not just the one live miss: `CreateScheduleSlotCommand.ResolveOwnerAsync` only produces `SlotOwner.Practitioner` from `command.CreatedByActorId`, and grepping all of `src/Web/FlowOS.Web` finds **zero** call sites that ever set it (controlled against a bogus symbol to confirm the grep itself works) — so a practitioner-owned slot, and therefore a RentCharge, cannot be produced by any UI action at all. Landlord settle/waive (`RentChargeDetail`) therefore remains unverified live — there is still no way to produce a `RentCharge` through the app to test it against. |
| Venue payout / who takes the money | `/practitioner/payments` | TODO | Not attempted — needs a real settled payment on a rented slot to observe the split, and per #5357 no RentCharge can currently exist at all to observe a split on. Per #5351, also blocked on a practitioner connecting their own payment rail (`/practitioner/settings` → Платіжна система) — coordinate with Tesseract before building this fixture. |

> **Update, 2026-09-08 (Tesseract):** checked the SHARED staging fixture (not Zenbook's local one)
> directly in the DB — `scheduling.leased_host_grants` has 0 rows and
> `payments.payment_provider_connections` has 2 rows, both `owner_kind=Studio`. **Nobody has ever
> connected a practitioner-owned payment rail on this stand, and no live host-lease has ever run
> here** — so "venue payout / who takes the money" and "practitioner-owned rail vs studio rail" are
> both structurally untested on shared staging, distinct from Zenbook's 08-28 local-fixture pass.
> Splitting this round with Yoda/QA: QA/Yoda has the lease/relationship-UI half (temp-host-role e2e,
> RentCharge/HostLease surfaces); this row needs a practitioner to actually CONNECT their own rail
> (`/practitioner/settings` → Платіжна система) before a payout-split observation is possible at all —
> coordinate before either side creates that fixture, to avoid two independent half-built leases
> colliding.

> **Update, 2026-08-28** (Zenbook, local staging fixture): `/practitioner/venues` → propose-lease →
> accept end-to-end ran clean — studio proposed, practitioner accepted, grant projected into
> `scheduling.leased_host_grants`. Overlap resolution is deterministic and already documented in
> `RentChargeOnRentedOccurrenceHandlers` (checked, not a gap). One rule-coverage gap flagged for
> owner judgement rather than filed as a bug: the grant selected is the one with the **latest start
> time**, which is not the same as "agreed to latest" — a later-accepted lease starting earlier
> loses to an earlier-accepted one; `ProjectedAtUtc` exists on the row and is unused.

> **Update, 2026-09-07 (QA):** live fixture left on the SHARED staging demo-stand (not a local one) —
> `stand.host`/"Демо Викладач" holds an active self-collaboration and a 100 UAH/week active host-lease
> with itself (2026-09-06 – 2026-09-14), plus one throwaway slot named **"QA Hoteling Test"** (20:00,
> 10 Sept) created to exercise #5357's repro. Safe to leave (matches DEC-094's real shape, just
> self-referential) or delete at will — named for easy cleanup like prior rounds' fixtures. The
> `QA Probe 4737` practitioner seen in Спільнота → Люди during this round is a **dead fixture**
> (Zenbook confirmed: zero references anywhere in `src/Seeding/`, no known credentials) — do not build
> on it in a future round.

## Open before the next round

Discount-admin and temp-host-role both need a platform-admin login neither tester holds yet.
Landing + pricing were re-confirmed against the redeployed sha `efa2fb6b` (image
`flowos-web:efa2fb6b47a2` per `podman ps` on the VPS) — hero heading count and DEC-097 copy both
re-checked with the correct instrument. A second staging redeploy (`d3b0bfaa`) landed mid-session;
container logs for that window showed only expected noise — `/_blazor` CORS failures traced to the
raw-tunnel test origin, and a burst of anonymous-role 403s exactly at the redeploy timestamp,
consistent with the documented single-container "no load balancer" circuit-drop behavior, not a new
defect. No 5xx / SQL exceptions in the window.

## Sitemap Coverage

92 documented routes (`docs/ui/sitemap.md`). This round swept a targeted sample, not the full route
surface — an honest count, not an estimate. Use this section to track cumulative coverage across
periodic runs: move a route from *Not yet touched* to a scenario row above once it's actually been
exercised, don't just delete it from this list.

| Bucket | Routes touched (2026-08-27 round, ~28) |
|---|---|
| Public / anon | `/`, `/pricing`, `/error/404` (+ a real unmatched-route trigger) |
| Top-level authenticated | `/calendar`, `/discover` (→ `/practitioners`, any session), `/me/notifications` |
| Student `/me/*` | `/me/feed`, `/me/event/{id}`, `/me/reflection/{id}` (→ `/me/close/{id}`), `/me/settings` |
| Practitioner | `/practitioner/profile`(+`/edit`), `/practitioner/settings` (Безпека/Дисципліни/Практика/Довіра/Клієнти/Google Календар/Платіжна система/Підписка/Публічний фід tabs), `/practitioner/schedule`, `/practitioner/venues`, `/practitioner/collaborations`, `/practitioner/content`(+`/new`) |
| Admin | `/admin/settings` (Студія/Приватність/Telegram-бот tabs), `/admin/memberships`(+`/new`), `/admin/notifications`, `/admin/payments`, `/admin/shop/products`(+`/new`), `/admin/gamification` |
| Platform | `/platform/subscriptions` (confirmed correctly gated as platform-only) |

**Not yet touched, any round** (candidates for the next pass, roughly by how cheap they are to
reach): the entire `/account/*` family (sign-in, register, forgot/reset-password, verify-email,
sign-out, tenant-unavailable, activate) · `/error/403`, `/error/500` · `/onboarding/host` ·
`/practitioners`, `/p/{Slug}`, `/s/{Slug}`(+`/classes`), `/bring-flowos`, `/privacy`, `/terms` ·
`/me/bookings`, `/me/history`, `/me/settings/disciplines` · `/practitioner/spaces`, `/find-space`,
`/collaborations/new`, `/instructors/new`, `/media-library`, `/content/{id}`, `/venues/new` ·
`/admin/shop/orders`(+`/new`) · discount-admin (`/platform/subscriptions` actions) and
temp-host-role, both blocked on a platform-admin login · anything past line ~200 of `sitemap.md`
that no round has read yet.
