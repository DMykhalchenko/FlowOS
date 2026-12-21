# Host payments (`/practitioner/payments`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/payments` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Practitioner/PaymentsPage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | auth (gate) — `AuthorizationPolicies.Practitioner` |
| **Archetype** | Tenant-Mobile — list + bottom-sheet actions |
| **Mockup** | *(the prior mockup described the retired standalone-page UI; not superseded with a new one — the target surface is the Стрічка «Оплати» group, per AGENTS.md "never invent a parallel mockup/artifact")* |
| **Эталон** | none dedicated |
| **Status** | retired (#2326) — this route is now a deep-link fallback redirecting to `/me/feed?group=payments`, not a rendering surface |

## Purpose

Host-side payment queue: pending payments awaiting confirmation. This content now lives in the practitioner Стрічка ring's «Оплати» feed group (`FeedPage.razor`'s `FeedRole.Payments` branch) — the sections below document its rendering/behaviour inline (retained here since the reachable Accept/Record flows carried over unchanged, minus the dead Refund sheet — see Entry point).

## Entry point — resolved (#2326, ratified by #2315)

This route was a **named, explicit canon violation** (not merely orphaned): page-canon §6 states Payments must be "a projection provider into the feed — not a standalone table screen," and separately names **«Оплати»** as one of the canonical example separate flow-feed subscriptions. Ratified resolution, shipped:

- **New feed group `Оплати`** added to `FeedGroupPolicy` (Teacher and Host roles) sourced from `IHostPaymentClient.GetPendingAsync` via a new `PaymentsFeedSource`, reusing the existing `PaymentFeedItem`/`FlowCard` projection already proven read-only in `Admin/Payments/PaymentListPage.razor`.
- **Next-move**: **Accept only** — each feed item's `FlowCard` click opens the Accept sheet (reused verbatim from this page). This is a change from the DoD's original "Accept/Record/Refund" framing, corrected against live code before implementing: `GetPendingPaymentsForHost` (this group's source) filters to `PaymentStatus.Pending` only, so a feed item is *never* an accepted/completed payment — Refund never applies to anything in this list. Record isn't item-specific either (no payment backs it until submitted) — it's a group-level trigger («Записати», top of the branch), not a per-item next-move.
- **Refund is deliberately excluded, not carried over.** It was already dead/unreachable code in this page (see the Discrepancies entry below, now resolved by removal rather than by wiring it up) — a genuinely new "which payments are refundable" feed/lens (sourced from accepted/completed payments, not pending ones) would be its own future issue if ever needed; not attempted here.
- **Empty state**: `RoleBasedFeedAssistProvider`'s `(FeedRole.Payments, FeedGroupPolicy.PaymentsId)` case returns `null` — no assist card fits (the group's own «Записати» trigger already covers the only next action, unlike Spaces'/Schedule's "go find more" framing), falling through to the plain generic empty message alongside the always-visible trigger.
- Route retired as a deep-link fallback to `/me/feed?group=payments`, the pattern `SpacesPage.razor`/`TrustLedgerPage.razor` established for #2322/#2323.

See page-canon §6 "Practitioner orphan-route resolutions" for the full per-route table.

## Component inventory

`FlowIcon` (payment/add icons) · `FlowCard` (via `PaymentFeedItem`, replacing the old plain `<button>` row list) · the same hand-rolled bottom sheets (`pay-sheet`, scrim-backed) for Accept/Record, minus Refund, each with `pay-opt` radio-style method selectors — **carried over as-is, not rebuilt on `FlowPlate`/`FlowDock`** (see Discrepancies; out of #2326's scope, which reused rather than redesigned the sheets).

## Behaviour

`FeedPage.razor` loads the active group's pending payments via `PaymentsFeedSource`. Opening a `FlowCard` opens the Accept sheet (method choice, then confirm) — on success the item is removed from the feed in place. The always-visible «Записати платіж» trigger (top of the branch, reachable even with zero pending payments — unlike every other feed group, its own empty state is self-contained rather than falling into the generic assist-barrel path) opens the Record sheet for manual/offline entries (amount entered in UAH, converted to kopecks on submit) — on success the active group reloads. The Refund sheet and its dead `_refundPayment`/`OpenRefund`-shaped state are not carried over at all.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | `FeedPage`'s own `me-loading`/`me-skel` skeleton (shared across every feed group, not a page-specific skeleton anymore) |
| partial/total failure | `FeedPage`'s own `role="alert"` + retry (shared, not payments-specific) |
| empty data | «Записати платіж» trigger stays visible + `Payments.Empty` plain text below it (self-contained, since no assist card fits — see Entry point) |
| populated | `FlowCard` list, each opening the Accept sheet |
| mutation in-flight | Sheet's confirm button shows "…" and disables |
| mutation failure (domain) | `pay-notice` inline `role="alert"` inside the open sheet (unchanged from the retired page) |

## Swipe «Повернути» (#9022)

Boards: `SwipePayments` (the key on a row), `RefundSheet`, `RefundSheetRefused` (D52-R17). A payment row that **owes a refund** (`RefundOwed`) carries one swipe key, «Повернути» — destructive, so terracotta and always through a sheet (D15-W2). The sheet (`RefundSheet.razor`, on `FlowSheet`) shows the amount and the method and asks the real provider through `SettleRefundHandler` for the full remaining amount; it closes by swipe, scrim or Esc, with no «Назад». A provider refusal, an unconfirmed answer or a domain refusal is shown in the sheet itself and the button becomes «Спробувати ще раз»; only a confirmed refund closes it and moves the row to *Refunded*. A row in any other status has no key (the handler accepts only `RefundOwed`), and the Teacher cell is read-only. «Чек» is not on the board: the key returns when a receipt exists (D52-R17). The same refund is still reachable from `PaymentDetail`, as the swipe is only an accelerator (D15-W1).

## Discrepancies / backlog

- ~~**Refund sheet is unreachable from this page**~~ — **resolved by removal (#2326)**, not by wiring it up: confirmed `GetPendingPaymentsForHost` (this feed group's source) only ever returns `PaymentStatus.Pending` payments, so an accepted/completed payment — Refund's precondition — never appears in this list. The dead sheet markup/state was not carried into `FeedPage.razor`'s extraction.
- **Accept/Record sheets are still hand-rolled** (`pay-ghost`/`pay-confirm`/`pay-opt` buttons), not built on `FlowPlate`/`FlowDock` — carried over verbatim by #2326 (reuse, not redesign, was this task's explicit scope), so this does not yet reflect the ratified button/dock interaction language. Still open.
- Manual "Record" amount is still entered in UAH via a native `<input type="number">`, not the canon field family (`FlowInput`/`FlowLineField`) — plain unstyled input, unchanged by #2326. Still open.
