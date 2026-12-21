# Memberships (`/admin/memberships`) — page spec

Board: `canvas/Memberships.html`, `canvas/SwipePlans.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

> **D15 (DEC-215, owner 2026-10-12):** the space tab **«Абонементи»**: three numbers «Активні · Закінчуються · На паузі», «Продовжити» in «Потребує дії», member rows with dots by visits, plans with the А mark and «+ Новий план». The «expiring» rule («≤ 1 visit or ≤ 7 days») is a domain Task. **Not yet in code.**

| field | value |
|---|---|
| **Route** | `/admin/memberships` — **a redirect, not a screen**. The create/edit forms are unchanged (page-canon §6). |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Admin/Memberships/MembershipListPage.razor` (a redirect: `OnInitialized` → `/me/feed?group=memberships`) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the surface is a **feed cell**, not a page |
| **Canon** | [`../../me/feed/spec.md`](../../me/feed/spec.md) → «Абонементи» · page-canon §6 |
| **Status** | **retired as a screen (#2529, epic #2473)** — the ninth surface folded. |

## What this route is

**Nothing renders here.** The retired screen showed **nothing at all** until you picked a client — the «Load» smell — and then listed that one client's memberships.

## The axis was already in the domain

A membership has a **`ValidUntil`**: the **last day** on which it can be used. So the cell's time *is* that boundary, and it answers the operator's real question — **what is running out, and when**. Still-valid above «зараз», expired below. Nothing had to be invented; the ordinary «зараз» law does the work.

**It is a DATE, not a moment (#3066).** This line used to call it "a real instant", and that reading is what lost the customer the final day they paid for: stored at midnight and compared as an instant, «until 20 August» went invalid at 00:00 *on* the 20th. Nothing in the product expresses a membership expiring at a time of day — the admin form collects a date. So the cell renders the date as stored and never converts it through a zone (unlike a class slot, which genuinely *is* a moment — #3058).

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| show one client's memberships | the **drum** — every membership in the studio, on the expiry axis. |
| **the client picker** | gone. |
| **Suspend** (with a reason code) | a **danger dock key** on `MembershipDetail`, **Active-only** (the domain refuses an already-suspended one), and it asks for the **reason first** — a suspension without a reason is not auditable. |
| **Edit** | a dock key that navigates to the edit **form**. |
| **New membership** | a group-level trigger on the cell. |

## Two defects fixed on the way

- The retired row rendered the **raw status string** (`"Active"`). The cell localizes it.
- Neither the row nor the status could say a membership was **spent**: `RemainingVisits == 0` while still `Active` and in date means it **cannot be used**, and nothing said so. The cell says it.

## Online-purchased memberships (#3742)

An online purchase (`MembershipGrantOnSettlementHandler`) creates the `Membership` row through the same
`Membership.Create` factory a staff member uses — same table, same columns, no `source` field exists at
all (owner ruling on #3642). The cell's query (`GetExpiringInWindowAsync`) filters only by tenant and
`ValidUntil`, so an online-purchased membership renders identically to a manually-created one, with no
code change needed. Verified live: an online-purchase-shaped row inserted against the dev DB rendered in
the same cell, same row shape, alongside a manually-created one.

## Discrepancies / backlog

- Anything else about the memberships surface belongs in [`pages/me/feed/spec.md`](../../me/feed/spec.md).

## «Продовжити» and its payment (D52-M4, D52-M5, #8314, #9826)

A row of the group «Закінчуються» carries «Продовжити», which opens the sheet of the board `MembershipExtendSheet`: the new term (+30 днів · +3 міс · своя дата, counted from the current end while it is ahead, otherwise from today), and the switch «Взяти оплату · сума» (on by default, the sum the membership was sold for, changeable; offered only when the studio has a connected online rail). The key saves the extension (`ExtendMembershipAsync`) **first**; with the switch on, the sheet then turns to `MembershipPayQr` — the QR of a monobank link (a card form for LiqPay) for this client, membership and amount, expiring in 15 minutes — and to `MembershipPayQrPaid` by itself when the bank confirms (a bounded poll of the payment).

The payment is bound to the extension, not to a booking: its order carries `membership-extension-{membershipId}-{extensionId}` (`MembershipExtensionOrderId`), and a settlement (`PaymentCompleted`, `MonobankPaymentCompleted`, `PaymentAccepted`, `PosChargeCompleted`) records `MembershipExtensionPayment`, keyed by the extension id — one record per extension however many times the bank confirms (the primary key is the backstop), raising `MembershipExtensionPaid`. `/admin/payments/checkout` is not part of this path. Not drawn and not built: cash and terminal for a membership.

