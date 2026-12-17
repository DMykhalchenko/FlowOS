# Platform metrics (`/platform/metrics`) — page spec

> **D37 (DEC-316, owner 2026-10-13):** a table by city with a threshold of 3 spaces and «Як рахуємо»; numbers first, trend later.

| field | value |
|---|---|
| **Route** | `/platform/metrics` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Platform/Metrics/MetricsPage.razor` |
| **Layout** | `MainLayout` |
| **Auth** | `[Authorize]` + an in-page graded check — **`AuthorizationPolicies.PlatformSupport`** for the page (`SupportAdmin`/`PlatformOperator`/`PlatformAdmin`/`PlatformOwner`, DEC-138), **`AuthorizationPolicies.PlatformAdmin`** additionally for the payment-funnel section alone (owner comment on #5990: reading platform data is Support, the funnel is Admin). This is the **first** `/platform/*` page to gate at the graded level rather than the flat `platform.admin` check every earlier page shipped with before the level policies existed (`docs/ui/pages/platform/studios/spec.md` names the same gap) — the policies (`PlatformSupport`/`PlatformOperator`/`PlatformOwner`) landed in #5977/#6015 and are tested (`PlatformRoleLevelPolicyTests`). Not a route attribute; same reasoning as every sibling page — see *Required states*. |
| **Archetype** | Tenant-Desktop — a dashboard of aggregate counts, flat divided rows grouped by section. **Not a feed.** See [`../../ARCHETYPES.md`](../../ARCHETYPES.md). |
| **Board** | `canvas/PlatformMetrics.html`, `canvas/PlatformMetricsAcquisition.html` for the «За джерелами» section (D52-V3), and `canvas/PlatformMetricsActivation.html` for «Активація викладачів» (#11814) — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `./mockup.html` (page-canon §8a; sibling: [`../home/spec.md`](../home/spec.md) for the unknown-not-zero mechanism) |
| **Status** | spec-done |

## Purpose

`EventRollup` and `PaymentFunnelRollup` (`AnalyticsProjector`, #4149) are projected every 15 seconds from
the outbox and read by **nothing** (confirmed by grep: no query, handler or client anywhere touches either
`DbSet` outside the projector itself and its migration). This page is the first reader. It answers four
questions an operator otherwise has no way to ask without a database client: how many studios are in each
state, how many subscriptions are in each state, how many new practitioners joined recently, and how the
payment funnel looked over the same window.

## Four independent sections, not one dashboard read

Each section is its own client call, fetched independently and rendered independently — the same discipline
`/platform/home` uses for its queues, for the same reason: a failure in one must degrade only its own
section, never blank the page (spec → *Required states* below).

1. **Studios by status** — `Active` / `Suspended` / `Deactivated`. A **current-state** snapshot (`GROUP BY`
   over `Tenants.Status` right now), not a rollup: no `TenantCreated` event exists in the outbox (`Tenant.Create`
   raises none), so this cannot be read from `EventRollup` at all, and current state is the correct answer
   to "how many studios are Suspended" regardless — a rollup counts *events*, and this question is about
   *now*. Reuses the counting half of `PlatformAdminStudioRepository.ListAsync` (`GetStudioStatusCountsQuery`).
2. **Subscriptions by status** — `Trialing` / `Active` / `PastDue` / `Suspended` / `Cancelled`. Same shape,
   current state, over `Subscription.Status` (`GetSubscriptionStatusCountsQuery`). `Subscription` is
   marker-less and platform-scoped (DEC-095), so this is not a cross-tenant read in the ADR-0022 sense —
   there is no tenant to cross.
3. **New practitioners** — a **windowed rollup**: `EventRollup` summed for `EventType =
   "FlowOS.Modules.Practitioner.Domain.Events.PractitionerProfileCreated"` over the last 30 days. Named
   «Нові практики», not «нові студії» — see *Discrepancy* below for why a studio-signup count cannot be
   built the same way.
4. **Payment funnel** — a **windowed rollup**, `PaymentFunnelRollup` summed across every provider and tenant
   for `Outcome ∈ {Created, Completed, Failed, Expired}` over the same 30 days. Aggregate across providers
   deliberately (no per-provider breakdown in this slice — DoD: *aggregates only*). **Admin-gated**: a
   caller who is Support or Operator but not Admin+ never receives this section's data — the client method
   itself checks the caller's policy and refuses before calling the query handler, so the omission is
   enforced where the data is fetched, not only where it is rendered (`MetricsAdminClientTests` asserts a
   Support-level caller gets `Access == Forbidden` with a `null` value, never a value it must be told to
   hide).

The 30-day window is fixed in this slice — no date picker. A window that can move invites "why did this
number change" without an obvious cause; a fixed, named window is exactly what the *state its window*
DoD bullet asks for, and it is the same width `/platform/privacy-requests`' closed tail already uses.

## Freshness — every number states its window and when it was last known

- **Rollup sections (3, 4)** show `AnalyticsCursor.UpdatedAtUtc` — the projector's own last-write time,
  read from the singleton cursor row — as «дані станом на …». A number from a rollup that has never run
  (`UpdatedAtUtc == null`, a fresh environment) reads **unknown**, not zero: the projector has not written
  anything yet, and a real zero is a claim this page must not make on its behalf.
- **Current-state sections (1, 2)** need no cursor — the read is the answer, always current as of the
  click — and show «станом на зараз» instead.
- Every section additionally states its own window in words: «за 30 днів» on 3 and 4, nothing on 1 and 2
  (a current count has no window to name).

## Unknown is not zero (page-canon, `/platform/home`'s own rule, applied here)

Exactly `/platform/home`'s mechanism (`docs/ui/pages/platform/home/spec.md`): a section whose read failed
renders its own «Невідомо» row with a **Retry** button, never a silent `0`. A `0` is a value this page
asserts on the projector's behalf; a failed read has made no such assertion. Each section fails
independently — one section's retry never reloads the other three.

## Component inventory

Canon vocabulary (`../../component-canon.md`): **Header** · flat divided rows grouped by section heading.
No Plate, no card-fills, no filter pills, no table, no Inspector — this is a set of counts, not a list of
subjects, so there is nothing to filter or drill into in this slice.

- **Section heading** — the section name, muted, same weight as `/platform/home`'s `.ph-group`.
- **Count row** — a state name + its count, muted dot (no colour semantics here — this is not a status
  pill, every row here is a neutral fact) and the count itself in `--num`. The **Admin-only header note**
  on the funnel section («лише для адміністраторів») when the page itself renders (Support/Operator caller)
  states plainly why the section is missing, rather than leaving a silent gap that reads as a bug.
- **Freshness line** — under each section heading, `--sumi-3`, the window + the as-of time.

## Required states

`loading` · `ready` (each section independently `known` / `unknown`) · `permission-denied` — page-canon §8.

- **permission-denied** — a caller below `PlatformSupport` (a Host, or nobody signed in reaching this by a
  stale link). Same shape as every sibling `/platform/*` page: an in-page message, never `/error/403`,
  because the route carries no policy attribute — see `/platform/privacy-requests` → *Required states* for
  why the gate must run before the first data call, not only before the render.
- **loading** — a skeleton per section, same shape as `/platform/home`'s `.sk`.
- **unknown** (per section) — «Невідомо», a Retry button, no fabricated zero.

## Discrepancy — no studio-signup count in this slice

`Tenant.Create` raises no domain event (confirmed: `Tenant.cs` has no `DomainEvents.Add(...)` call, and the
live outbox carries no `TenantCreated`/`TenantRegistered` type at all). So "new studios over a window"
cannot be read from `EventRollup` today, and this page does not invent one by reading `Tenants` filtered on
a column that does not exist (`Tenant` has no `CreatedAtUtc`) or by misnaming the practitioner-signup count
as a studio one. **"New practitioners" is shown instead**, because `PractitionerProfileCreated` genuinely
exists and genuinely means "a new person joined the platform" — the closest real signal to "signups" the
outbox actually carries. Adding a studio-creation event, if the product wants that count specifically, is
its own task (raise the event on `Tenant.Create`, which is itself a considered domain change, not a
reporting one) — recorded here rather than silently worked around.

## Fifth section — new bookings by first-touch source (#9981 b, D52-V3)

`GetFirstTouchBookingsAsync` → `FirstTouchSources`: **new bookings over the last four weeks by the channel of the person's FIRST touch** (`AttributionChannelClassifier`: direct, search, maps, social, widget, QR, campaign, other sites), platform-wide,
read at the page's own Support level, in its own scope and with its own failure («unknown», never a row of zeros — the same rule as the other four).

- **Shape.** A list of channel rows, each a name and its total, the first one selected; beside it (from 1024px; under it on a phone) the selected source's four weeks as bars (the current week is the dark one and is still running) and two facts, the total and this week.
  Four Monday-aligned weeks, UTC, the handler's own buckets — a booking is never counted in two of them.
- **Sums only.** No booking, person, tenant or slot is in the answer. A channel with fewer than **3** bookings in the window has no row of its own: it is folded into «Інше». A channel with none is not a row.
- **What the board draws and this section does not.** The board's columns «Візити» and «→ вхід», the pages people land on and the «сторінок в індексі» line need data the server does not have: it keeps no count of visits or sign-ins by source (views exist only in GA4, on the client), and
  the index count is Search Console's. They come when a source exists; the section's note says plainly that visits and sign-ins by source are not counted, and no number is invented. The board's sample channels (Instagram, AI assistants) are the classifier's own set here.
- **States.** No bookings in the window: one line saying so. A failed read: the «unknown» row with a Retry, which re-fetches only this section.

## Sixth section — by city, and the SMS estimate (#7581, DEC-316, D37)

Behind the default-off release flag `Release.Platform.MetricsByCity` (on at staging; the flag is `ReleaseFlags.PlatformMetricsByCity`, flowos-ops list and compose lines in the same change). With the flag off the page is as before and neither read runs.

- **«За містами».** `GetByCityAsync` → a table with one row per city: **Місто · Простори · Записи · тиждень · Pro**. A space is an **active** space (`Tenant.Status = Active`) whose free-text `AddressLocality` resolves to a catalogue city (`ICityReference.TryResolveLocality`); bookings are the `BookingCreated` events of the last 7 days
  from the analytics rollup, per tenant (a booking that was cancelled later still counts: the creation is what is counted); Pro is `Subscription.GrantsPro(now)`. Sums only — no studio, owner or name is in the answer.
- **The floor of 3.** A city with fewer than **3** spaces is not named: its spaces go to «Інші міста», and that row is shown only when it holds **3** or more too (decision on #7581, so no row is the figures of fewer than three spaces). Below the floor it is simply left out; the total of active spaces is the studios section above.
  No city reaching the floor: the line «Поки жодного міста з трьома просторами».
- **Unknown, not zero.** The projector has never run, or the read failed: the section reads «Невідомо» with its own Retry, like the others — never an empty table. The freshness line carries the window («Активні простори зараз · записи за 7 днів») and the projector's last write.
- **«Як рахуємо».** Under the table, one line saying what a space, a booking and Pro mean here. The SMS tile has its own.
- **«Коди входу · SMS».** The week's codes sent and an **estimate** of their cost («≈ N ₴»): the same `PlatformWeekClient.GetSmsAsync` as the platform home, codes over 7 days × the current price of one code, drawn with «≈» because it is not the operator's invoice. Unknown → the «Невідомо» row with a Retry.
- **What the board draws and this section does not.** The board's four tiles with sparklines, the «Тиждень / Місяць / Квартал» period chips and the right-hand chart need history the platform does not keep (no count of active spaces a week ago) and a period the reads do not take; they come with their data. The numbers shown here are the ones that exist today.

## Seventh section — teacher activation by sign-up week (#11814, flowos-marketing#40)

`GetTeacherActivationAsync` → `TeacherActivation`: how far the teachers of each **sign-up week** (Monday-aligned, UTC, the six full weeks before the running one) got, read at the page's own Support level, in its own scope and with its own failure («unknown» with a Retry, never a row of zeros). No release flag: it is a read of aggregates and the section is complete.

- **The four steps.** P1 *Сторінка* — the profile is active with a real address (`IsLinkable`, #9974; owner's decision on #11814). P2 *Урок ≤ 7 д.* — a class the teacher owns was created within 7 days of the sign-up. P3 *Другий ≤ 14 д.* — a second one within 14 days of the first. P4 *Заняття 22–30 д.* — a class of theirs had its attendance sealed on day 22–30 after the sign-up. The sign-up stands for the moment P1 was reached: the profile keeps no time for becoming linkable.
- **Where it is read from.** The sign-ups and P1 from the practitioner profiles (`ITeacherSignupReader`; the platform's own accounts are left out, a profile the operator hid from the catalogue is still a teacher). P2–P4 from the `ScheduleCreated` and `OccurrenceSealed` events in the outbox (a slot keeps no creation time; the outbox is never purged), mapped to the teacher through the slot's owner. **The current state of the tables, not `EventRollup`** (owner's decision), so the freshness line says «станом на зараз», not a projector stamp.
- **A class led in a studio's name is the studio's.** Only classes whose owner is the practitioner count; a teacher who only leads a studio's classes reaches P1 and not P2–P4. The section's note says so.
- **«Ще рано» is not zero.** A step is known for a week only after its period has passed for the last person who signed up that week (P2 after 7 days, P3 after 21, P4 after 31); until then the cell reads «ще рано» and has no bar. The running week is not a row.
- **The floor of 3.** A week of fewer than **3** teachers has no row of its own; those weeks fold into one «Інші тижні» row, shown only when it holds 3 or more, with a step known on it only when it is known for every week folded in. No week at all: «Поки немає тижня, де три викладачі або більше».
- **Shape.** The board's third tab becomes a section here, like «За джерелами»: a table (**Тиждень реєстрації · Зареєстр. · Сторінка · Урок ≤ 7 д. · Другий ≤ 14 д. · Заняття 22–30 д.**, each step `n · share %` of that week's sign-ups) whose first cell picks the week, and the picked week beside it from 1024 px (under it on a phone): four bars and the facts «Зареєстровано», «Дійшли до кінця», «Дані». The table scrolls inside itself on a phone; the board draws 1440 only.
- **Sums only.** No name, id or single teacher is in the answer; the footer line says so.
