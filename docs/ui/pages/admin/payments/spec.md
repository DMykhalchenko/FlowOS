# Payments (`/admin/payments`) — page spec

Board: `canvas/Payments.html`, `canvas/PaymentsDark.html`, `canvas/SwipePayments.html`, `canvas/RentLedger.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

> **D23 (DEC-260, owner 2026-10-13):** providers in groups «Онлайн» and «На місці»; «приймаємо готівку» is a tenant setting; «Куди повертаємо» is the way a refund goes.

> **D15 (DEC-215, owner 2026-10-12):** the space tab **«Оплати»** (first of «Оплати · Розклад · Абонементи»): the week's sum + bars by day, the space's «Потребує дії» («Нагадати», «Повернути»), payment rows with a method mark (К / М / ↩) and the sum on the right (struck through when refunded). **In code since #7354** — `PaymentsWeekSummary` over `PaymentsWeek` (the sum of what the studio kept this Monday-to-Sunday week, a bar per day, today saturated; no sentence under it), the method mark and the struck sum on the row (`FlowListRow` → *timed* row), the day's sum on each day header. A payment still in flight or failed keeps the disc row with its state in words: no money moved, so it has no mark.
> **D18 (DEC-235, DEC-237, owner 2026-10-12):** the tab «Оплати» carries the switch «Від учнів · Оренда»; rent settlements are marked «Отримано» by the host only, and rows show «безкоштовно», «скасовано вчасно», «пізнє скасування». **In code since #7354 (layer 2)** — the full description is in [`pages/me/feed/spec.md`](../../me/feed/spec.md).

| field | value |
|---|---|
| **Route** | `/admin/payments` — **a redirect, not a screen** |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Admin/Payments/PaymentListPage.razor` (a redirect: `OnInitialized` → `/me/feed?group=payments`) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the surface is a **feed cell**, not a page |
| **Canon** | [`../../me/feed/spec.md`](../../me/feed/spec.md) → «Оплати» · page-canon §6 (*route → flow collapse*) |
| **Status** | **retired as a screen (#2479, epic #2473)** — the first surface folded after the `/admin/*` exception was abolished. |

## What this route is
**Nothing renders here.** `/admin/payments` redirects to the **«Оплати» cell** of the Стрічка ring, so existing links and bookmarks land on the surface that replaced it.

Payments were the **honest first fold**: their feed twin already existed (#2326/#2434), so this was a **deduplication**, not a new projection — the same pending payments were rendered twice, once as a drum of `FlowCard`s with Accept on the dock, and once as an admin table with a «Load» button and a status filter.

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| list payments | the **drum** — `FlowCard` rows, tap → `PaymentDetail` |
| **filter by status** | **the axis.** Status now *places* a row — pending above «зараз» (your next move), settled below (history) — and reads on the row itself. "Filter to find the pending ones" **is** the cell. |
| page through results | **a window.** 90 days back, narrowed by date (page-canon §6, the date-window law): an admin list is not an unbounded table you search, it is a window over time you narrow. |
| press **«Load»** | gone — a cell loads its own window. |
| **«New checkout»** | a **group-level trigger** on the cell → the checkout **form** (`/admin/payments/checkout`), which **stays a form**: a create surface is not a list and is not folded (page-canon §6). |

## Dropped, on purpose and on the record

- **A narrow status query** («show me only the refunds»). The filter's real job — surfacing what is actionable — is done better by the axis, but a targeted *historical* query has **no home yet**. It is written down here rather than quietly lost, because what a fold costs is exactly the thing that gets forgotten.
  - **First concrete instance resolved (#4904):** over-settled orders were exactly this — a narrow, unbounded query (`GetOverSettledOrdersQuery`, #3782) with no caller and no home. Its home is the axis, same as everything else in this fold: a **fourth row kind** in «Оплати» (feed spec → «Оплати»), not a new screen or a status filter. Referenced here and closed, not reopened — the general "narrow status query has no home" gap stands for whatever the next such query turns out to be.

## Discrepancies / backlog

- None for this route: a redirect has no states, no empty case, no next-move of its own. Anything about the payments surface belongs in [`pages/me/feed/spec.md`](../../me/feed/spec.md).
