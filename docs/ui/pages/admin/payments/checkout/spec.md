# Payment-link redirect (`/admin/payments/checkout`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/payments/checkout` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Admin/Payments/CheckoutRedirectPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | redirect shell — no screen of its own |
| **Board** | `canvas/PayLinkClass.html`, `canvas/PayLinkFree.html`, `canvas/PayLinkQr.html`, `canvas/DeskPayLinkQr.html` — via [`board-index.md`](../../../../redesign/board-index.md) |
| **Status** | redirect (#10670, layer 2; owner 17.11 «делаем шторку»); **removal date 2027-02-18** |

## Purpose

The page «Нова оплата» (a form with a four-column class table that scrolled sideways on a phone) is gone. A payment link is made in the sheet «Посилання на оплату» (`PayLinkSheet`), which opens from three entries: the page action of «Оплати», the menu's «Каса» (`/me/feed?group=payments&paylink=true`) and a student's card (the «Кому» row preset). The sheet's states and the board decisions are on the boards above.

**«Сума» on the tab «Заняття» (#12056).** The class's price is the default; once a person is chosen whose confirmed booking of that class already has an order, the sum is what that order still owes (a discounted first class owes less than the price). Choosing the person only reads — it books nobody and requests no payment; the booking or walk-in is resolved when «Створити» is pressed. A sum above what is owed is still refused there (`payment.amount_exceeds_outstanding`).

This route survives only so an old bookmark, message or email lands where the sheet's entry lives: it redirects (`replace: true`) to «Оплати», `/me/feed?group=payments`, and renders nothing.

## Removal

After **2027-02-18** the page file may be deleted and the route may answer 404. Delete this spec, the row in `docs/ui/sitemap.md` and the row in `docs/ui/redesign/route-map.md` in the same change.
