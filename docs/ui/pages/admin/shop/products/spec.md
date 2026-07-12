# Shop products (`/admin/shop/products`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/shop/products` — **a redirect, not a screen**. The product forms (`/admin/shop/products/new`, `/admin/shop/products/{ProductId:guid}/edit`) are **unchanged** — a create/edit surface is a form, and a form is not folded (page-canon §6). |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Shop/ProductListPage.razor` (a redirect: `OnInitialized` → `/me/feed?group=products`) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — the surface is a **feed cell**, not a page |
| **Canon** | [`../../../me/feed/spec.md`](../../../me/feed/spec.md) → «Товари» · page-canon §6 · component-canon → *FlowFeedItem* (the no-time row law) |
| **Status** | **retired as a screen (#2512, epic #2473)** — the fourth surface folded after the `/admin/*` exception was abolished. |

## What this route is

**Nothing renders here.** `/admin/shop/products` redirects to the **«Товари» cell** of the Стрічка ring.

## The cell with no time

Every folded cell so far stood on a real instant — a payment's creation, an achievement's unlock, a page's last edit. **A product has none.** `ProductDto` carries a name, a category, a price, a stock count, an availability flag and an image ref — **and not one timestamp**.

That mattered, because `FlowCard` computed the row's clock unconditionally from `StartUtc`. Folding the catalogue as-is would have printed **`03:39` on a T-shirt** — the same class of quiet fabrication as a chevron that opens nothing (#2506) or a month-old row that reads as today (#2479). So this fold taught the row law a case it had never met: **an item may have no time, and then the row shows none** — `IFeedItem.HasTime` (default `true`), `ProductFeedItem` the first to say `false`. See component-canon → *FlowFeedItem*.

- **What orders the cell instead: attention.** Out of stock or withdrawn sits **above «зараз»** (what the operator has yet to deal with); healthy stock **below**, alphabetical within each half — a catalogue is scanned, not scrolled chronologically.
- **What bounds it: the catalogue itself.** There is no clock to window by, so the cell loads the tenant's **whole** product set, and the feed's search filters it — honest **precisely because the whole set is loaded**. Should a catalogue ever outgrow one drum, the answer is a real bound stated here (a category lens), **never** a silent page-size cap.

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| list products (paged) | the **drum**, ordered by attention. Pagination is gone: no clock to window by, so the catalogue bounds the cell. |
| the **Inspector** (name · category · price · stock · available, then **Edit**) | **gone, and not reproduced.** Its *only* action was Edit — now the **row's own next-move**, navigating straight to the edit form. Everything the Inspector displayed already reads on the row. |
| **«New product»** | a **group-level trigger** on the cell → `/admin/shop/products/new` (the form). |
| show stock + availability | the row's detail line — and, more importantly, **the axis**. |

## Dropped, on purpose and on the record

- **Nothing of substance.** The Inspector was a read-only restatement of the row plus one button; both survive (the row, and the row's click). Recorded rather than assumed.
- **Vocabulary:** this page was a **`FlowAdminList`** consumer, so its fold **decrements** that component's consumer count toward retirement (#2469) — unlike `/admin/content`, which used bespoke markup.

## Discrepancies / backlog

- The product **image** (`ProductDto.ImageRef`) is not shown on the row: `FlowCard`'s avatar slot resolves a *person's* media ref, and wiring a product image through it needs a decision about what the avatar means on a non-person row. Recorded, not silently dropped — the retired list did not show it either, so nothing regressed.
- Anything else about the catalogue surface belongs in [`pages/me/feed/spec.md`](../../../me/feed/spec.md).
