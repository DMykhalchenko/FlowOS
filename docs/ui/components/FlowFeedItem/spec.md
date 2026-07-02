# FlowFeedItem — spec (consolidation target)

| field | value |
|---|---|
| **Type** | `FlowFeedItem` *(canon name; today `FlowCard`)* |
| **Supersedes** | `FlowCard` + `CrmClientCard` + `CrmClientDetail` (projection-fold) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6 — Feed-item (z2) · TRC-FEED-VOCAB-001 / TRC-FEED-PROJECTION-001 |
| **Vocabulary** | FeedItem |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Эталон** | `brand-assets/pages/feed-barrel-z2.html` |
| **Status** | **ratified** (smith) — the feed perspective language for the whole stack |

**One unified grid, not N cards per type.** Sources (classes, payments, CRM contacts, new students) **project** into this single vocabulary — that is why an event, a payment and a contact fit one frame. Detail = the same item **expanded**, not a separate component.

**Two layers (smith):** the objects inside a row **are grouped into one composition = `FlowFeedItem`** (the semantic role-stripe grid: accent + Контекст/Суть/Подробиці + right stripes). The **perspective drum placement** (cylinder axis, vanishing points, focus, lit bottom border) is a **separate** concern owned by [`FlowFeed`](../FlowFeed/spec.md) — it positions `FlowFeedItem` compositions on the drum. Benefit: `detail = expanded item` is literal — the **same `FlowFeedItem` composition** renders large in a detail sheet, not a second layout.

## API (target)

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Item` | `IFeedItem` (projection) | — | The projected row: accent kind + colour, context/essence/details, right role-stripes, next-move. |
| `Focused` | `bool` | `false` | The «зараз» item — bottom border lit + avatar aura. |
| `OnOpen` | `EventCallback` | — | Next-move (detail / assist). |

Projection providers (CRM/Bookings/Payments/Scheduling) map their data into the feed-item shape — see `page-canon.md`. `CrmClientCard`/`CrmClientDetail` become the **CRM projection** (card = row, detail = expanded row).

## Layout (§6)

- **Tuning-fork accent:** the graphic slot is the **tallest object and sets the row height**; every other size is `calc()`-derived from `--accent` — **never per-breakpoint absolutes** (essence stays ~15px).
- **Accent shape = entity kind** (thin-contour, one light family): **person = circle/avatar** (thin ring + discipline aura, see [FlowOuroborosAvatar](../FlowOuroborosAvatar/spec.md)); **feed-type = squircle** (`border-radius:33%`, no fill, type icon in type colour).
- **Left 2/3:** `Контекст · Суть · Подробиці` stacked (a stripe renders iff data present). **Right 1/3:** same role-stripes, reorderable. Roles are **semantic** — the reason cross-type items share a frame.
- **Row = a constant full-width BOTTOM BORDER** (`--line-1`), no frame/card (**only** the bottom border — never a full frame). **Focus row = its bottom border lit to the take line + glow (+ avatar aura)**; no tonal fill.
- **Perspective applies to EVERY object in the item (smith; canon `brand-assets/pages/flow-feeds.png`)** — the **line** (bottom border), the **text**, and the **avatar** all take the perspective, together, by distance `N` from «зараз». **No distortion** — nothing is skewed/rotated (§6a: "rotation must never distort the text you read"); objects stay crisp, they **scale**, and the **line shortens** (right edge anchored → left edges converge to an off-screen-right point):
  - **Line** = bottom border; length shrinks with `N` (right-anchored).
  - **Text** = size scales with `N` (focus name largest/boldest; receding smaller).
  - **Avatar** = size scales with `N`.
  - Plus **contrast/opacity fade**; **focus** = full size, avatar **aura**, **lit take line under it**, `детальніше ›`; past rows ghosted + `✓ зроблено`.
  - Ordering: near-future above → «зараз» → further/past below. One scale factor drives all objects per row; implement with CSS `calc(var(--fs)*…)` on every object + per-row width — **no transforms**.

## States

`default` (receded, faded per barrel) · `focus` («зараз» — lit bottom border + aura) · `booked` (✓ badge) · `past` (desaturated + ✓ зроблено + attendance count). No card fill in any state.

## Composition

- **Composes:** `FlowOuroborosAvatar` (person accent) / `FlowIcon` squircle (type accent).
- **Composed by:** `FlowFeed` (the vertical drum renders these), detail sheets (expanded item).

## Migration / discrepancies (consolidation)

- **Today's `FlowCard` is event-specific** (studio/title/meta/capacity/time) — it is **one projection**, not the unified grid. Generalise to the §6 projection frame (context/essence/details + role-stripes), then map events, payments, CRM, students onto it. (#1886)
- **Fold `CrmClientCard` + `CrmClientDetail`** into the CRM projection (card = row; detail = expanded item) — canon §6 "detail = same item expanded, not a separate component." (#1886)
- `Focused` state not modelled in current `FlowCard` (focus handled by the feed drum) — confirm where the «зараз» lit-border lives (item vs feed). (#1886)
