# Tenant analytics (`/admin/analytics`) — page spec

> **D25 (DEC-268, DEC-270, owner 2026-10-13):** the overview of a space — the period, four numbers with a comparison, «надійшло» with the rent, attendance by weeks, the fill of classes, a row «Попит» (aggregates from 3).

| field | value |
|---|---|
| **Route** | `/admin/analytics` — the overview of a space (#7468, DEC-268); entered from «Меню → Усе про простір → Розклад → Огляд» and, on a desktop, from the sections row of the space. The older redirect to the schedule cell (#9575) is gone: «Огляд» and «Розклад» are two places |
| **Page file** | `Admin/Analytics/AnalyticsPage.razor` (+ `.razor.css`); the sections row is `Shared/SpaceSectionNav.razor`; the read model is `ISpaceOverviewClient` (#7462) |
| **Layout** | `MainLayout` (studio-admin area — same shell as every other `/admin/*` surface: top-bar + floating nav-dock, no admin-specific chrome) |
| **Auth** | staff (`StudioStaff` policy, matching every other `/admin/*` route) |
| **Archetype** | **Dashboard — page-canon §6 exception, reason stated below** |
| **Board** | `canvas/Overview.html`, `canvas/OverviewEmpty.html`, `canvas/OverviewTeacher.html`, `canvas/DeskOverview.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Trace ID** | `TRC-UI-TENANT-ANALYTICS-001` (new — declared here) |
| **Status** | built — layer 1 of #7468 (the space's page: phone, desktop, empty); the teacher's page (`OverviewTeacher`) is layer 2 |

## The page (#7468)

Boards `Overview` / `OverviewEmpty` (phone) and `DeskOverview` (1440). A space-name plate and the heading «Огляд»; the period as three underlined cells (a pill of three from 768 px); four numbers in two columns (four cards from 768 px) — **відвідувань**, **заповненість**, **надійшло** with «учні N · оренда N», **нових учнів** with «N повернулися»; **Відвідування по тижнях** as one row of bars of one colour with the value over each (the week holding today lighter), a tap on the chart — or «Таблиця» on a desktop — opens the same weeks as a table; **Заповненість занять** as rows with a bar, fullest first; the row **Попит** (the number of groups of 3+ people, none shown when there is none) leads to `/admin/demand`. From 768 px the sections of the space stand as one row above (`SpaceSectionNav`: Огляд · Оплати · Розклад · Абонементи · Учні · Магазин, a section only when the person holds it), «Огляд» current; the weeks and the classes stand side by side.

- A number that could not be read is a dash, never a zero; a comparison is not drawn when the previous period is empty or unknown.
- `OverviewEmpty` (DEC-286): no closed class yet and no money and no new student — «Поки замало даних» with the three steps and «Відкрити розклад». A space with money but no closed class shows its numbers.
- Not built here, no board: the teacher's entry in «Меню → Викладання» (the boards MenuPlacesTeach* carry no «Огляд» row).

## Why this is not a feed cell (page-canon §6 exception)

Page-canon §6's table provides for a surface a feed would misrepresent: *"anything a feed would
misrepresent stays as it is, with the reason stated."* This page is that case, and for a different
reason than the two existing exceptions (`admin/attendance` — a superseded write model; the old
`admin/bookings/waitlist` — folded after all, it turned out foldable):

**A feed row is one item with one next-move.** Every folded `/admin/*` list (payments, bookings, CRM,
memberships…) was a collection of individual, actionable things — a payment to accept, a booking to
cancel, a client to open. This page has no such rows. It shows **counts over a time window** —
registrations, bookings, cancellations, notifications sent, and a payment funnel broken out by
provider and outcome — read from the exact per-tenant rollup tables `EventRollup` /
`PaymentFunnelRollup` that epic #4148 built for this purpose (the same tables #4254's Grafana boards
read). There is no individual registration or booking to tap into and act on here; acting on any one
of them already happens on its own feed cell (`Учні`, `Бронювання`, …). Projecting aggregate
counts into the feed's one-item-one-next-move law would not simplify this page, it would misrepresent
it — a number is not an item with a next-move, and forcing one into a `FlowCard` row invents a fake
next-move where none exists.

**What is reused, not invented:** the counting mechanism (rollup tables, event vocabulary), the
line-and-tone rendering law (component-canon §3 — "New surface, unsure how to render it? Lines +
tone. If you reach for a box, stop." — this page uses flat tonal-hairline groups of line-rows, never
stat-tile cards), and the bounded-window law (page-canon §6, *Volume* — this page declares an explicit
window and never reads an unbounded range, the same discipline every folded list now follows).
**What is genuinely new:** the archetype name itself. No FlowOS page today shows aggregate counts with
no individual row to act on — this is the first one, hence the exception is recorded here rather than
matched against a precedent.

## Purpose

Epic #4148 built a worker that projects the domain-event log into per-tenant rollup tables
specifically so a future in-product read model could reuse the same event vocabulary instead of
inventing a parallel one — its own words: *"Tenants, later — the same events are what a studio wants
to see about itself, inside the product."* This page is that deferred surface: a studio's own
registrations, bookings, payment funnel per provider, cancellations, and notifications-sent numbers,
for a window the studio picks, read from the same tables the ops-facing Grafana boards (#4254) already
read. No new counting mechanism — see the metrics table below for the exact `EventRollup`/
`PaymentFunnelRollup` values each row composes over.

## The read model of the overview (#7462, DEC-268)

`ISpaceOverviewClient.GetAsync(tenant, period)` (`src/Web/FlowOS.Web/Overview/`) is what the overview page reads. It is a composition in Web over the module that owns each number; Payments and Leasing are read there and never reference each other (D25-K1, D18-H5). Every section is read on its own, and one that fails is **null — unknown, never a zero nobody measured**; the page still answers with the rest.

| Number | Source | Rule |
|---|---|---|
| Відвідування (D25-O3) | Scheduling (the class, its start and places) + Attendance (`CountPresentStudentsBySlotsQuery`) | Students marked Present at a class of the period that was **sealed**; a cancelled class and a class not yet closed are not counted. Not the event counters of `EventRollup`: a counter only goes up (a mark taken back, a correction after the seal) and counts the teacher beside the students. |
| Заповненість (D25-O3) | the same closed classes | places taken ÷ places of the closed classes, a class capped at its capacity (a walk-in over it counts as full), a class with no capacity left out. No class with places → no number («замало даних»), never 0%. |
| Надійшло (D25-O4, K1) | Payments `GetTenantReceivedInWindowQuery` + Leasing `SumRentSettledForLandlordQuery` | students: `Charge`/`Cash` rows `Completed`/`Accepted`, **by when they settled**, paid to the studio itself; rent: `RentCharge` **Settled** only, by `SettledAt`, counted once. The two are shown apart («учні N · оренда N») and added once; a half that could not be read makes the total unknown. A payment refunded later leaves the period it was received in. |
| Нові учні (D25-O3) | CRM `GetJoinedInWindowAsync` + `IClientVisitsClient` | clients who joined in the period; «повернулись» — of them, those with a second visit. |
| Відвідування по тижнях (D25-O5) | the closed classes | Monday–Sunday weeks in the owner's zone, a week by the day the class started; the week holding today is flagged `IsUnfinished`. A week shows the five ending with it; a month and a quarter show their own weeks. |
| Заповненість занять (D25-O6) | the closed classes | classes of one title at one time of day, with the days they run on, fullest first. |

The period (Week / Month / Quarter) is drawn in the owner's zone (`StudioTime`); the comparison is with the **previous full period**, and there is none when that period is empty or unknown (`PercentChange` → null; the fill compares in points). The numbers exist after the first closed class (`HasClosedClass`, DEC-286).

### The overview of a teacher (#7463, DEC-269)

`ITeacherOverviewClient.GetAsync(teacher, ownSpaces, period)` — the same period, windows and comparison over **all the classes the teacher leads or owns**, whoever organises them (`GetLeaderClassesQuery`). The caller passes the spaces the person hosts; only a person with an account has an actor id, so an instructor can never be asked (DEC-254).

| Number | Rule |
|---|---|
| Відвідування, по тижнях | Students Present at the teacher's closed classes in every place, a foreign studio's included — its contribution is the fact «я там вів» (date, class, attendance). |
| Заповненість | only the classes whose places are the teacher's to read (their own, and those in a space they host); a foreign studio's capacity is its data and is not read (D25-K2). |
| Надійшло (D25-T3) | only the payments that come to the teacher (`GetPayeeReceivedInWindowQuery`); a studio's income is not shown. |
| Нові учні | people whose first visit to a class of the teacher's **own** fell in the period (`Returned`: two visits or more); a foreign studio's roster is not read. History is read once, whole. |
| Де ви ведете (D25-T2) | attendance per place (a space, «особисто», a studio) with whom the class pays (`SlotOwner`: «оплата вам / простору / студії»). |

## Metrics (source-of-truth mapping — no invented counting)

Every displayed number is a straight tenant-scoped sum over an existing rollup row for the selected
window. Event-type and funnel-dimension values below are read off the source, not assumed:
`EventRollup.EventType` is the outbox message's own CLR type name (`ClientCreated.cs`,
`BookingCreated.cs`, …); `PaymentFunnelRollup.{Provider,Outcome}` come from
`PaymentsFunnelDimensionExtractor`'s catalog (`src/Modules/Payments/…/Analytics/PaymentsFunnelDimensionExtractor.cs`).

| Displayed metric | Rollup table | Filter |
|---|---|---|
| Реєстрації (registrations) | `EventRollup` | `EventType = nameof(ClientCreated)` (CRM) |
| Бронювання (bookings) | `EventRollup` | `EventType IN (nameof(BookingCreated), nameof(BookingConfirmed))` — created vs. confirmed shown as two sub-rows, not summed into one number (a booking that never confirms is a different fact from one that did) |
| Скасування (cancellations) | `EventRollup` | `EventType = nameof(BookingCancelled)` |
| Сповіщення надіслано (notifications sent) | `EventRollup` | `EventType = nameof(NotificationSent)` |
| Оплати — воронка за провайдером (payment funnel per provider) | `PaymentFunnelRollup` | grouped by `Provider` (`LiqPay` · `Monobank` · `POS` · `Manual` · `Unknown`) × `Outcome`; `Unknown` is not one thing and must not be read as one — it covers order-level facts with no single provider (`OrderCreated`/`OrderVoided`/`OrderAbandonedWithoutAttempt`, plus the refund OUTCOME family `Refunded`/`RefundConfirmed`/`RefundRejected`/`RefundOwed`), settlements that never touched a real-money provider at all (cash/comp/write-off, whose `Created`/`Accepted` rows carry a null provider — #5065), and rows written before #5065 put the provider on `PaymentCreated`/`PaymentAccepted`/`PaymentExpired`/`PaymentAbandonmentLapsed`. A refund ATTEMPT is the one refund-family row that does carry a named provider, and deliberately: it is a real call to the rail that took the money (dispatched on `Payment.Provider`, DEC-094 rule 1). It is separated from checkouts by its own `RefundCreated` outcome rather than by hiding it under `Unknown`, so `Created` no longer counts refund attempts as checkouts (#5077). Rows written before #5077 put `Kind` on `PaymentCreated` have no such property and stay in `Created`, which is where they have always been counted.

**A refund attempt is not counted as a checkout or as a checkout abandonment — the two buckets a SWEEP can put it in.** The funnel splits it out by OUTCOME on both buckets a refund reaches through an event a checkout also raises: `RefundCreated` for its creation (#5077) and `RefundExpired` for its expiry (#5081). The second exists because `PaymentExpiryWorker` reaps a stuck refund attempt exactly like a stale checkout — `GetStalePendingAsync` filters on `Status`/`CreatedAt` with no `Kind` filter, and a refund attempt is `Pending` like any other row — so before #5081 a studio's abandonment figure was inflated by its own refund count on the rail the refund was reversing. Both splits read `Kind` off the durable payload; a row written before each shipped carries no such property and stays in `Created`/`Expired`, where it has always been counted.

**One checkout, one `Created` — on every rail (#5082).** `CreateMonobankInvoiceCommand` raises `PaymentCreated` *and* `MonobankInvoiceCreated` from one `SaveChanges`, and while both mapped to `Created` the Monobank rail counted every checkout twice, so any Monobank `Created`→`Completed` conversion read about half its true value — uniformly, which is why it never looked wrong. `MonobankInvoiceCreated` is now `Initiated`, which is the shape POS already had: `InitiatePosChargeCommand` has the identical two-event structure and `PosChargeInitiated` has always been `Initiated`. Monobank was the outlier, not the precedent.

**A rebuild repairs this one, and cannot repair the refund splits — which is the reverse of how it looks.** `AnalyticsProjector` keeps its own cursor and its rebuild is exact by construction: *"reset the cursor to zero, delete the rollups, run again, and the numbers must come back identical, because the projection is a pure function of (log contents, cursor position) and nothing else."* So replaying the log sends every historical `MonobankInvoiceCreated` through the new mapping and the doubled Monobank `Created` corrects itself. The `Kind` splits (#5077/#5081) get no such second chance — a payload written before `Kind` existed does not grow one on replay, so those rows stay in `Created`/`Expired` permanently.

**Two consequences to hold at once, and they differ by whether anyone has rebuilt.** Until a rebuild, standing rollups keep the doubled Monobank `Created` they were written with, so do not read the drop in new `Created` as a fall in monobank checkouts. After a rebuild, pre-#5082 Monobank `Created` silently halves — correctly — so a figure quoted from before will no longer reproduce. Either way, **the projector's "numbers come back identical" invariant is broken across #5082 by design**: that is the price of correcting a mapping rather than a payload, and it is stated here so it is not rediscovered mid-incident.

**One refund case is knowingly still open, and it is not reached by a sweep.** `Payment.Accept` gates on `IsSettleable` alone with no `Kind` guard, and a refund attempt is `Pending` by construction — so a host confirming a pending row by hand raises `PaymentAccepted`, which the funnel counts as a checkout `Accepted` on the rail the refund was reversing. It is deliberately not fixed by splitting the outcome: `PaymentAccepted` carries no `Kind`, and whether a refund row should be acceptable at all is a domain question rather than a reporting one — splitting it first would make the funnel read correctly about a transition that probably should not exist. Tracked as **#5084**.

`PaymentAbandonmentLapsed` is deliberately NOT split the same way, and the reason is worth stating so nobody "completes" the set: it is raised from `GetLapsedFailuresAsync`, which filters `Status == Failed`, while a rejected refund lands in `RefundFailed` (`MarkRefundRejected`). That sweep never sees a refund row, so there is nothing to separate — #5081's own issue body claimed otherwise and was wrong.

One asymmetry #4690 must handle rather than inherit: a refund attempt carries a NAMED provider while every terminal refund outcome (`Refunded`/`RefundConfirmed`/`RefundRejected`/`RefundOwed`) stays `Unknown`, so per rail the funnel shows attempts that never visibly resolve and no per-rail refund success rate is computable from these two dimensions. That is a third grouping case — named provider with a refund-family outcome — beyond the two enumerated above, and splitting `RefundCreated` out did not by itself make the refund family coherent. The order-level outcomes render under their own «Замовлення» group, not folded into a named provider's numbers; a provider-less *settlement* outcome (`Created`/`Accepted`/`Expired` with `Unknown`) belongs with the settlements, and #4690 must separate the two by `Outcome` rather than by the `Provider` value alone |

No metric here is computed by a new query against a module's own tables — every number above is a
`SUM(Count)` over rows the two rollup tables already hold for the tenant + window. Task #4689 owns the
exact query shape; this spec only fixes which rollup rows each displayed line must equal.

## Window

Per page-canon §6's *Volume* law (*"an admin list is not an unbounded table you search — it is a
window over time you narrow"*), this page never reads an unbounded range. A date-range control at the
top of the page selects the window (default: last 30 days), the same shape a studio already uses
elsewhere for reporting-style reads. Changing the window re-queries; nothing paginates.

## Layout

Flat, single-column, line-and-tone (component-canon §3) — no stat-tile cards, no chart library, no
boxed panels. One tonal-hairline group per metric category, each group a small set of line-rows
(title · optional subtitle context · the count, right-aligned, in `--sumi` — never colour-coded, since
a count is not a status). Groups, top to bottom: **Реєстрації** · **Бронювання** · **Скасування** ·
**Оплати** (its own sub-groups, one per provider, each a line-row per outcome) · **Сповіщення**. This
mirrors the settings ring's group-then-line-row shape (`admin/settings/spec.md`) without the ring
itself — there is nothing here to switch between, so a `FlowRing` control would be decoration, not
navigation.

## Nav entry

Reached from the existing studio-admin **settings gear → account menu is not it** — this is
operational reporting, not account configuration, so it does not live under `/admin/settings/*`.
Proposed entry: a new item in the same navigation surface the other folded `/admin/*` lists reach
their feed cells from today (the Стрічка ring's assist-row pattern, component-canon §6a) — a
group-level `AssistRow` trigger, matching how `admin/payments/spec.md`'s checkout trigger and
`admin/bookings/waitlist/spec.md`'s join trigger both surface a non-feed destination from inside the
feed rather than adding a second top-level nav surface. Exact placement (which existing cell/group
hosts the trigger) is an open call for whoever reviews this spec — flagged rather than guessed, since
no existing cell is an obvious owner of "go look at your studio's overall numbers."

## Entitlement gating — decided: ungated (owner ruling, Danylo, 2026-08-29, #4628)

Parent Feature #4628's AC #3 required this decision be stated explicitly, never left implicit — it
now is. **Every studio, any plan, sees this page.** Reasoning given: a studio's own analytics reads
as a baseline/retention capability (helps a host trust and stay on the platform) rather than a premium
upsell in the shape of Shop/Gamification (new revenue/engagement surfaces, categorically different
from "see your own numbers"). Task #4690 implements no entitlement check anywhere in this page or its
query — no `IsProAsync` call, no `AssistRow` upsell branch, no gated redirect. The
`CreateProductPage.razor` gating pattern referenced during design is **not used here**; it is recorded
above only as the mechanism that exists in the codebase, in case a future page genuinely needs it.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | `FlowSkeleton` matching the group/line-row layout — one skeleton block per metric group, zero layout shift once real rows land |
| **no-data-yet (empty)** | A tenant/window with genuinely zero events in every rollup row reads as **"немає даних за цей період"** with the window control still visible and usable (change the window as the one relevant action) — never as broken, and never silently indistinguishable from an error. This is the parent Feature's own named acceptance state and the one this page must get right for #4254's "distinguishable from broken query" concern to hold on both readers. |
| populated | The metric groups as laid out above. |
| **partial failure** | If one rollup query succeeds and another fails (e.g. `PaymentFunnelRollup` read errors while `EventRollup` succeeds), show the groups that loaded and an inline error line only on the failed group — never blank the whole page for one table's failure. |
| error (total) | Both queries fail — full-page inline error with retry, no partial skeleton left hanging. |

## Discrepancies / backlog

- Exact nav-entry placement (which cell/group hosts the trigger) is an open call for review — see
  *Nav entry* above.
- Live parity against the equivalent Grafana board (#4254) — proving this page's numbers equal that
  board's numbers for the same tenant/window — is Task #4691, deliberately not this task's job to
  prove; this spec only fixes that both readers must compose over the *same* rollup rows (the mapping
  table above), which is what makes that later comparison meaningful instead of coincidental.
