# Host payments (`/practitioner/payments`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/payments` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/PaymentsPage.razor` |
| **Layout** | `PractitionerGateLayout` (folder default) |
| **Auth** | auth (gate) — `AuthorizationPolicies.Practitioner` |
| **Archetype** | Tenant-Mobile — list + bottom-sheet actions |
| **Mockup** | [`mockup.html`](mockup.html) |
| **Эталон** | none dedicated |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

Host-side payment queue: pending payments awaiting confirmation, with three bottom-sheet flows — **Accept** an existing pending payment (choose a settlement method), **Record** a manual offline payment (cash/POS/online, free-text client+description+amount), and **Refund** a payment (reason required).

## Entry point (target — #2315 canon decision, feed-group spec, not yet built)

This route is a **named, explicit canon violation** (not merely orphaned): page-canon §6 states Payments must be "a projection provider into the feed — not a standalone table screen," and separately names **«Оплати»** as one of the canonical example separate flow-feed subscriptions. Ratified resolution:

- **New feed group `Оплати`** added to `FeedGroupPolicy` (Teacher/Host role) sourced from `IHostPaymentClient.GetPendingAsync`, reusing the existing `PaymentFeedItem`/`FlowCard` projection already proven in `Admin/Payments/PaymentListPage.razor` — no new visual vocabulary needed, this building block already exists and already renders a payment as a feed row.
- **Next-move actions**: each feed item opens the *same* Accept/Record/Refund bottom sheets this page already has (reused verbatim, not reinvented) — mirroring the CRM-dissolved-into-event-detail precedent (#2245): the sheets move from a standalone list page into the feed item's drill-in, exactly as event detail absorbed the old CRM screens.
- **Empty state**: a `RoleBasedFeedAssistProvider` entry for `(FeedRole.Teacher/Host, FeedGroupPolicy.PaymentsId)`, matching the existing empty-barrel pattern for other groups.
- This route retires once the group ships.

Tracked as **#2326**, which also folds in this spec's canon fixes below (wire the orphaned Refund sheet or remove its dead markup, `FlowPlate`/`FlowDock` instead of hand-rolled buttons, canon field family for the Record amount input). See page-canon §6 "Practitioner orphan-route resolutions" for the full per-route table.

## Component inventory

`FlowIcon` (payment/add icons) · plain `<button>` rows for the payment list · three hand-rolled bottom sheets (`pay-sheet`, scrim-backed) for Accept/Record/Refund, each with `pay-opt` radio-style method selectors.

## Behaviour

Loads the tenant's pending payments on init. Tapping a row opens the Accept sheet (method choice, then confirm). The floating "Записати платіж" action opens the Record sheet for manual/offline entries (amount entered in UAH, converted to kopecks on submit). Both mutating flows re-load the list on success. A separate Refund sheet exists in markup (`_refundPayment`) but no code path in this file currently opens it — see Discrepancies.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Three `pay-skel` skeleton rows (the only page in this batch with a real skeleton, not just text) |
| partial/total failure | `role="alert"` message + "Спробувати знову" retry link |
| empty data | "Немає платежів, що очікують підтвердження." plain text |
| populated | Row list, each opening the Accept sheet |
| mutation in-flight | Sheet's confirm button shows "…" and disables; underlying rows are not separately disabled |
| mutation failure (domain) | `pay-notice` inline `role="alert"` inside the open sheet |

## Discrepancies / backlog

- **Refund sheet is unreachable from this page** — `_refundPayment`/`OpenRefund`-shaped state and a full sheet markup exist, but no button in the current render tree calls a function to open it (only `OpenAccept`/`OpenRecord` are wired to visible controls). Either dead code or a missing entry point (e.g. a swipe/long-press action not visible from the `.razor` alone) — flag for the module owner rather than assuming which.
- **All three sheets are hand-rolled** (`pay-ghost`/`pay-confirm`/`pay-danger`/`pay-opt` buttons), not built on `FlowPlate`/`FlowDock` — does not reflect the ratified button/dock interaction language.
- Manual "Record" amount is entered in UAH via a native `<input type="number">`, not the canon field family (`FlowInput`/`FlowLineField`) — plain unstyled input.
