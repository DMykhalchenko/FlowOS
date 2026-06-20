# Feed component vocabulary — feed / feed-item / stack (atomic design)

Trace ID: TRC-FEED-VOCAB-001
Status: CONFIRMED (owner 2026-06-19). The component vocabulary for the feed surface. Mockup:
`docs/ui/_mockup-13-generic-feed-card.html`. Related: TRC-FEED-PROJECTION-001 (feed-item = projection
of an event), TRC-AVATAR-OUROBOROS-001, TRC-SHELL-001.

---

## Three components (atomic design)

### Фід / Feed — the CONTAINER (organism)
- A generalized, device-adaptive container. Can be **vertical OR horizontal**.
- Width: mobile = full; tablet+desktop = proportional (see TRC-SHELL-001 — master column ~400px).
- It is **typed**: a feed has a TYPE which determines which feed-item it renders.
- NOT a raw data list — it is the surface onto which projected items flow.

### Фід-айтем / Feed-item — the CARD (molecule)
- Adaptive to device AND to feed-specifics (the same underlying item can look different across feeds).
- Card accent = discipline gradient at −20% (rgba fixed-stop technique), NOT a left colour bar.
- Avatar = ouroboros ring (TRC-AVATAR-OUROBOROS-001).
- Web click → master-detail (opens the focused/selected item in the detail pane; see TRC-SHELL-001).
- Shows distinguishing essentials only; email/phone/dates/amounts/ids → DETAIL, not the card.

#### Composition law — accent-tuning-fork + role-stripes (owner)
The card is ONE unified grid, not N different cards per feed type. What changes between event / CRM /
payment is **placement and size of the same objects**, never the objects themselves. Mockup:
`docs/ui/_mockup-19-card-grid-accent.html`.

- **Accent = the tuning fork.** A graphic slot (a square box) that is the TALLEST object and **sets the
  row height**; every other object's size is DERIVED from it. The accent is the single absolute size on
  the card; everything else is `calc()` off it (CSS custom property `--accent`). Change the accent
  height → the whole card rescales, proportions hold (one mechanism for adaptivity, no per-breakpoint
  size tuning).
- **Accent shape distinguishes the entity** (both thin-contour, one light family):
  - **person** = **circle** (centred). Currently a plain thin circle in the discipline colour with the
    first letter inside; LATER it becomes the open **ouroboros ring** (TRC-AVATAR-OUROBOROS-001) of the
    SAME circular shape. The card does not depend on the ouroboros being finished — the accent is an
    abstract slot; swap its contents later without touching the card.
  - **feed-type** = **squircle** (rounded/cut-corner square, `border-radius:33%`, no fill), the type
    icon inside in the type colour (via the Solar adapter, TRC-ICON-ADAPTER-001).
- **The rectangle beside the accent splits LEFT 2/3 + RIGHT 1/3.** Each part is the same rectangle
  divided lengthwise into **role-stripes**, stacked:
  - **Контекст / Context** (above) — text or badges; simple, a touch wider than plain text.
  - **Суть / Essence** (centre) — the main text, the point (name / title / amount).
  - **Подробиці / Details** (below) — secondary text, may carry icons.
- **Right 1/3 keeps the same stripe structure but the stripes are REORDERABLE** (essence on top or
  bottom, etc.) — like a table whose rows can be rearranged. (Left keeps the canonical order.)
- **Roles are SEMANTIC, not visual** (Accent · Context · Essence · Details) — which is why event / CRM /
  payment all fit one frame: each has its own essence (class name / client / amount), its own context,
  its own details; same roles, different content. A role-stripe renders only if its data is present.
- **Detail = the SAME feed-item in an expanded layout**, not a separate component. compact → medium →
  expanded is the same atoms at different density ("об'єм = скільки влізає"); the link-to-more moves
  compact→expanded (bottom on narrow, master/detail on wide — TRC-SHELL-001 adaptive volume).

### Стопка / Stack — DEFERRED-TYPED feeds, mutually displacing, lazy
- Several typed feeds occupying one screen zone; until chosen, collapsed to spine stubs.
- Choosing one EXPANDS it and DISPLACES the others (accordion at FEED level, not item level).
- Each loads its type + data only when it becomes active (double laziness).
- **Affordance**: collapsed spines MUST remain visible (poke out).
- **Model chosen** (owner): iOS-notification stack — the active feed on top (expanded), the other
  typed feeds' spines step out BELOW it; tap a spine → it becomes active, displacing the current one.
- Notifications use the same pattern.

## Calendar relationship
The calendar is a KEY component but is now folded into TRC-SHELL-001 as the **month projection** of the
same feed (Стрічка = week projection, Календар = month projection of ONE entity). The stack pattern
still applies to the month-projection drill-in (date → mini-menu of feed types → launch a typed feed).

## CODE / IMPLEMENTATION FLAGS
1. Feed = generic container (FlowFeed already exists; generalize for vertical/horizontal + typing).
   Replaces FlowDataGrid as the default list surface (table screens become feed projections).
2. Feed-item = card molecule; one frame, different fill per feed type; gradient −20% accent.
3. Stack = feed-level accordion, lazy per type, iOS-notification layout (active top + spines below).
4. Card shows essentials only; detail holds the rest (master-detail per TRC-SHELL-001).
5. Composition: ONE `--accent` absolute size = tuning fork; Context/Essence/Details sizes are `calc()`
   derived from it; never per-breakpoint absolute sizes. Detail = same feed-item, expanded layout.
6. Accent = abstract graphic slot. person = circle (now plain, later ouroboros ring of the same shape);
   feed-type = squircle. Both thin-contour; shape distinguishes the entity.
7. Roles are semantic (Accent·Context·Essence·Details); a stripe renders only if data present; right 1/3
   keeps the structure but allows reordering the stripes.

## Status
Confirmed vocabulary. feed (container) / feed-item (card) / stack (deferred-typed feeds).
