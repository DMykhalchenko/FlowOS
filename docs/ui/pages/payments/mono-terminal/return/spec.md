# Monobank Tap-to-Phone return (`/payments/mono-terminal/return/{paymentId}`) — page spec

| field | value |
|---|---|
| **Route** | `/payments/mono-terminal/return/{paymentId:guid}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Payments/TerminalChargeReturnPage.razor` |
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

One state machine, driven by the SAME bounded poll `TerminalChargeSheet` uses (5s interval, 10min cap) —
this page does not invent a second polling shape, it is the same behavior with nowhere else to render:

| State | Shows | Dock |
|---|---|---|
| **Checking** (payment still `Pending`) | a centered waiting line («Перевіряємо статус оплати…», `role="status"`) — no amount, no client name: this page does not re-fetch anything beyond the bare status, so it shows nothing it has not confirmed | none — the poll runs, nothing to act on yet |
| **Settled** (`Completed`) | a confirmation line («Оплату підтверджено») | «До стрічки» → `/me/feed?group=payments&item={paymentId}` (the existing deep-link convention `PaymentDetail`'s own «Чек» landing already uses) |
| **Declined / failed** (`Failed`) | a refusal line, plain — this page names no reason beyond "not settled": the reason lives on the `Payment` record itself, readable from `PaymentDetail` | «До стрічки» → same deep link, so the operator can open the record and retry from wherever T2P was started |
| **Cap reached, still `Pending`** | the same "still checking" line, plus a note that it can take a moment and the record is safe to check later | «До стрічки» → same deep link |
| **Payment not found / not this tenant's / not this person's money** (#11731: a practitioner's charge is read by that practitioner, a studio's by its host) | a plain not-found line — never a raw id, never a stack trace | «До стрічки» → `/me/feed?group=payments` (no specific item to deep-link to) |

**Boards (#11731).** The texts and the key labels are the boards', not the table's above: one title, one line, at most one key («Відкрити оплату», «До оплат» when there is no payment to open). A terminal **refund** returns to this page too (the address carries the refund attempt's id), so it has its own four states: checking, returned, not confirmed, still checking. One page serves a studio and a practitioner payee.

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

## Discrepancies / backlog

- A practitioner payee's handoff names no return address (D52-X49, #11727), so this page is not reached for
  their money: it resolves the payment by the signed-in studio. The status read itself already tells a
  practitioner's charge to that practitioner alone (#11731); the page follows the boards in layer 3 of #11731.
- Today the page says «Оплату підтверджено» after a refund too: it does not read the payment's kind (layer 3).

- No code shipped yet — this spec is the design source `flowos issue get 6424`'s `Design sources reviewed:`
  field names.
