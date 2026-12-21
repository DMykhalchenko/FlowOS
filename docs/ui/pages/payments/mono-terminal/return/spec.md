# Monobank Tap-to-Phone return (`/payments/mono-terminal/return/{paymentId}`) — page spec

| field | value |
|---|---|
| **Route** | `/payments/mono-terminal/return/{paymentId:guid}` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Payments/TerminalChargeReturnPage.razor` |
| **Layout** | the ordinary authenticated shell (top-bar + 3-key nav-dock, page-canon §1) — this is a normal in-app page, not a standalone/public one |
| **Auth** | auth (gate) — the operator's own session, the one that started the charge |
| **Archetype** | none of the three (feed/form/settings) — a narrow, single-purpose status page, closest in spirit to a settled `PaymentDetail` read |
| **Boards** | `docs/ui/redesign/canvas/TerminalReturn*.html` and `DeskTerminalReturnDone.html` (#11731); the board is the visual and copy source, [`mockup.html`](mockup.html) is not |
| **Related** | [`TerminalChargeSheet`](../../../../components/TerminalChargeSheet/spec.md) — the in-flight behavior this page is the fallback landing for |
| **Status** | canon for #6424 — no code shipped when this was written |

## Purpose

Where **«Термінал by mono»** hands the operator's phone back to the browser after a Tap-to-Phone charge,
if the OS returns to the browser tab cold rather than resuming the one already running `TerminalChargeSheet`'s
poll (backgrounded tab reclaimed, a different browser/app opened the deeplink, etc.). It is a fallback
landing, not the primary settlement path — the primary path is the poll already running wherever the
charge was started (see `TerminalChargeSheet`'s own spec), which usually resolves before this page is ever
reached.

## Content

The texts and the key labels are the boards' (`TerminalReturn*`): one title, at most one line and one key. The page reads the attempt's
status and kind and nothing else, so it shows no amount and no client name. It asks every 5 s for up to 10 min (the shape `TerminalChargeSheet` uses).

| State | Boards (charge · refund) | Key |
|---|---|---|
| **Checking** (`Pending`) | `TerminalReturn` · `TerminalReturnRefund` | none while the poll runs |
| **Confirmed** (`Completed`, `Accepted`, `RefundOwed`, `Refunded`) | `TerminalReturnDone` · `TerminalReturnRefundDone` | see below |
| **Not confirmed** (any other status) | `TerminalReturnDeclined` · `TerminalReturnRefundDeclined` | see below |
| **Cap reached, still `Pending`** | `TerminalReturnPending` · `TerminalReturnRefundPending` | see below |
| **No such attempt, or not this person's money** | `TerminalReturnNotFound` | «До оплат» → `/me/feed?group=payments` |

**The key.** A host of the studio gets «Відкрити оплату» → `/me/feed?group=payments&item={paymentId}`. A **teacher payee** gets «До оплат» →
`/me/feed?group=payments`: their «Оплати» cell is read-only and opens no payment (#8757; owner 2026-11-29).

**Who may read** (INV-PAY-040, #11731). A teacher's money is found by payee, with no claim of the studio the class is in; a studio's money under the
signed-in studio, by its host. Anyone else, and an unknown id, get the same not-found state.

## Behaviour notes

- **No "back to the class/booking" link.** This page opens from a bare `{paymentId}` in the URL — it does
  not know which host (`EventDetail`'s step, `RecordPaymentSheet`) started the charge, so it cannot offer a
  more specific return than the feed's own payments group. `PaymentDetail`'s «За що» row already resolves
  the subject once the operator is there.
- **Reuses the deep-link convention, invents nothing new.** `?group=payments&item={paymentId}` is
  `pages/me/feed/spec.md`'s own established shape (`PaymentDetail` spec:57 cites the identical link for its
  «Чек» landing) — this page opens the same door.
- **No accept action here.** Exactly like `TerminalChargeSheet`'s in-flight state, and for the same reason
  (#6436's ruling): a charge in flight is settled by the bank, not by a click on this page. A manual accept,
  if one is ever needed, is `PaymentDetail`'s existing pending-row chooser — reachable from the deep link
  above, not duplicated here.
- **Signed-out landing.** Like the checkout page's own return flow, an operator who is not signed in hits
  the `[Authorize]` gate first (`RedirectToSignIn`, which preserves this URL as its own `returnUrl`) — this
  page never renders unauthenticated.
