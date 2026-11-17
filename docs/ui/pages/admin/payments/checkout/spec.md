# Payment-link redirect (`/admin/payments/checkout`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/payments/checkout` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Payments/CheckoutRedirectPage.razor` |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | auth (gate) |
| **Archetype** | redirect shell — no screen of its own |
| **Board** | `canvas/PayLinkClass.html`, `canvas/PayLinkFree.html`, `canvas/PayLinkQr.html`, `canvas/DeskPayLinkQr.html` — via [`board-index.md`](../../../../redesign/board-index.md) |
| **Status** | redirect (#10670, layer 2; owner 17.11 «делаем шторку»); **removal date 2027-02-18** |

## Purpose

The page «Нова оплата» (a form with a four-column class table that scrolled sideways on a phone) is gone. A payment link is made in the sheet «Посилання на оплату» (`PayLinkSheet`), which opens from three entries: the page action of «Оплати», the menu's «Каса» (`/me/feed?group=payments&paylink=true`) and a student's card (the «Кому» row preset). The sheet's states and the board decisions are on the boards above.

This route survives only so an old bookmark, message or email lands where the sheet's entry lives: it redirects (`replace: true`) to «Оплати», `/me/feed?group=payments`, and renders nothing.

## Removal

After **2027-02-18** the page file may be deleted and the route may answer 404. Delete this spec, the row in `docs/ui/sitemap.md` and the row in `docs/ui/redesign/route-map.md` in the same change.
