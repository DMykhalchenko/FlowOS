# CrmClientCard — spec (folded)

Board: `canvas/StudentCard.html`, `canvas/DeskStudents.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Type** | `CrmClientCard` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/CrmClientCard.razor` |
| **Status** | **retired (#2469)** — the row of the retired `/admin/crm` list. The list itself folded into the «Клієнти» feed cell (#2540/#2613, epic #2473), which took this component's last call site with it: a feed row is a `FlowFeedItem`. The file is **deleted**; this folder stays as the historical record (docs/ui/README.md canon-coverage rule). |

> ⚠ **This component no longer exists.** The file was deleted in #2469 — dead UI code with a live spec is
> **bait**: a future implementer reuses it, and the spec is what tells them it is real. This page is kept as the
> historical record of what the component was and why it went, not as a description of anything in the tree.


CRM projection of the feed-item (row).

This component is **not a separate blueprint** — its behaviour is documented under **[FlowFeedItem](../FlowFeedItem/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).
