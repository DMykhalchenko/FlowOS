# Page archetypes — canonical element sets

Every page is an instance of one archetype. The archetype fixes which canon components (and in what arrangement) a page is allowed to use, so per-page specs don't reinvent layout. Archetype layout rules live in [`../archetypes.md`](../archetypes.md); this file maps each archetype to its **canonical element set** (the components a page of that archetype is expected to compose, from the closed vocabulary in [`../component-canon.md`](../component-canon.md)).

| Archetype | Used for | Canonical element set |
|---|---|---|
| **Tenant-Mobile** | practitioner public page, booking, client area, settings tabs | Header · hero (avatar+aura) · vertical card list (Feed/FeedItem) · sticky Plate CTA · (Nav-dock when authed) |
| **Tenant-Desktop** | same surfaces on web | two-column (sticky profile left + content right), bounded CTA, same components |
| **Admin** | schedule, CRM, content hub, payments, gamification | Header/top-bar · sidebar nav (Plate) · Editor/Form · DataGrid lists · right rail (metrics) · no modal as primary workflow |
| **Public-Marketing** | platform landing, auth surfaces | custom public sections (hero, feature, pricing, FAQ), no admin chrome |
| **Personal list page** | `/me/notifications`, `/me/whats-new` | Header · optional single filter (`FlowSegmented`) · date-grouped flat divided rows · inline empty/error states · no dock, no cards |

Rules:
- A page declares its archetype in `<route>/spec.md`; its **component inventory** must be a subset of that archetype's canonical set.
- Anything outside the set is a discrepancy → backlog item, not a silent one-off.

**Detailed per-page element inventory and the fitness pass** (TRC-UI-ELEMENT-INVENTORY-001 phase 2) was a one-time snapshot doc, now stale and removed (#1837) — its known priority defects are tracked directly as GitHub issues #935–#940 instead.
