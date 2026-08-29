# Tenant analytics (`/admin/analytics`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/analytics` (new) |
| **Page file** | not yet built — see Task #4690, which implements this spec |
| **Layout** | `MainLayout` (studio-admin area — same shell as every other `/admin/*` surface: top-bar + floating nav-dock, no admin-specific chrome) |
| **Auth** | staff (`StudioStaff` policy, matching every other `/admin/*` route) |
| **Archetype** | **Dashboard — page-canon §6 exception, reason stated below** |
| **Mockup** | `./mockup.html` |
| **Trace ID** | `TRC-UI-TENANT-ANALYTICS-001` (new — declared here) |
| **Status** | proposed — Task #4688 (this task) authors the spec/mockup/decision; code is Task #4690 |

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
of them already happens on its own feed cell (`Нові учні`, `Бронювання`, …). Projecting aggregate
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
| Оплати — воронка за провайдером (payment funnel per provider) | `PaymentFunnelRollup` | grouped by `Provider` (`LiqPay` · `Monobank` · `POS` · `Manual` · `Unknown`) × `Outcome`; `Unknown`-provider rows (`OrderCreated`/`OrderVoided`/`OrderAbandonedWithoutAttempt`, order-level facts with no single provider) render under their own «Замовлення» group, not folded into a named provider's numbers |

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

## Entitlement gating — explicit decision required (owner call, not decided in this spec)

Parent Feature #4628's AC #3 requires this decision be stated explicitly, never left implicit. It is
a product/business call this spec cannot make on its own — see Task #4688's Definition of Done and
the issue-planner's blocking-gap note on #4628's decomposition. **Both branches are specified below so
Task #4690 is not blocked waiting for the answer to start scaffolding**, but the page's actual behavior
must pick exactly one before Task #4690 is done:

- **If gated (Pro-tier):** follow `CreateProductPage.razor`'s shipped page-level pattern —
  `ShopClient.IsProAsync(tenantId, ct)` checked in `OnInitializedAsync`, redirect to `/me/feed` on
  `false` (`Navigation.NavigateTo("/me/feed", replace: true)`). The nav entry itself still renders for
  a Free tenant (packaging-blueprint's "visible but disabled" row, matching `admin/settings/spec.md`'s
  `PaymentsSettingsBody` free-tier lock pattern) rather than disappearing — an `AssistRow` pointing at
  `/admin/settings/billing/plans` in place of the metrics, not a 403.
- **If ungated:** every studio, any plan, sees this page — no entitlement check anywhere in the page or
  its query. State so explicitly in the implementing PR's rationale block, not by omission.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | `FlowSkeleton` matching the group/line-row layout — one skeleton block per metric group, zero layout shift once real rows land |
| **no-data-yet (empty)** | A tenant/window with genuinely zero events in every rollup row reads as **"немає даних за цей період"** with the window control still visible and usable (change the window as the one relevant action) — never as broken, and never silently indistinguishable from an error. This is the parent Feature's own named acceptance state and the one this page must get right for #4254's "distinguishable from broken query" concern to hold on both readers. |
| populated | The metric groups as laid out above. |
| **partial failure** | If one rollup query succeeds and another fails (e.g. `PaymentFunnelRollup` read errors while `EventRollup` succeeds), show the groups that loaded and an inline error line only on the failed group — never blank the whole page for one table's failure. |
| error (total) | Both queries fail — full-page inline error with retry, no partial skeleton left hanging. |
| forbidden (403 / Pro-gated) | Per the entitlement decision above — either not reachable (redirect) or an `AssistRow` upsell in place of the metrics, never a raw 403. |

## Discrepancies / backlog

- Exact nav-entry placement (which cell/group hosts the trigger) is an open call for review — see
  *Nav entry* above.
- The entitlement-gating branch is not chosen here — see the section above; Task #4690 cannot close
  without the owner's answer landing first.
- Live parity against the equivalent Grafana board (#4254) — proving this page's numbers equal that
  board's numbers for the same tenant/window — is Task #4691, deliberately not this task's job to
  prove; this spec only fixes that both readers must compose over the *same* rollup rows (the mapping
  table above), which is what makes that later comparison meaningful instead of coincidental.
