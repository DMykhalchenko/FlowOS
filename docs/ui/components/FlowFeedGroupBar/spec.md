# FlowFeedGroupBar — spec

| field | value |
|---|---|
| **Type** | `FlowFeedGroupBar` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowFeedGroupBar.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a — flow-feed groups (ring of feeds) · TRC-FEED-PROJECTION-001 |
| **Vocabulary** | FeedGroup |
| **Mockup** | [`./mockup.html`](./mockup.html) — **required** beside this spec |
| **Status** | spec-done |

The **Стрічка feed ring** — the actor's **feed inventory** rendered as a horizontal ring of feed tabs at the top of the feed page. **Exactly one feed is active** at a time; the rest are displaced (peek left/right, receding). A thin adapter: `FlowFeedGroupBar` maps each feed group to a `FlowRingItem` and delegates all geometry, tone, and snap behaviour to **[`FlowRing`](../FlowRing/spec.md)** (`Variant="Feed"`). It is **composed by the FeedPage drum** (`Components/Pages/Student/FeedPage.razor`), not by any `FlowFeed<TItem>` host (that host was removed — #1944).

## Ring behaviour (§6a)

- **Horizontal ring of feed tabs** — a tonal panel separated from the drum by tone + a soft shadow. The **active tab is centred and full**; neighbours **peek** (receding via `rotateY`, a barrel turned sideways); the ring **wraps** (after the last comes the first); **snap ratchet** (по одному by default); **fixed vertical stripe separators** between labels (the peek `rotateY` carries the movement, not the stripes).
- **Label with the activity indicator floating above it** — each feed's `Count` renders **above the label, out of flow**, so it never lifts the label (all labels share one baseline). The indicator **rides the ring's `rotateY` perspective**, receding *with* its feed — a peek feed carries its indicator back in space. No sub-text; colour is never the only signal.
- **Default active = «Актуальне» (week ±)** — `_active = _groups[0]`; `FeedGroupPolicy` orders the consumer feed first.
- **Activating a tab displaces the current** — `ActivateAsync(id)` swaps `_active`, resets the search query, and **lazily loads that feed's content on selection** (`LoadActiveAsync` calls the group's loader for `now … now+90d`). Content is not fetched until its feed becomes active.
- `prefers-reduced-motion` → the ring flattens to a plain strip (delegated to `FlowRing`).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Tabs` | `IReadOnlyList<FlowFeedTab>` | `[]` *(EditorRequired)* | The actor's feed inventory (id + label + optional count). Built by the page from `FeedGroupPolicy.Resolve(roles)`. |
| `ActiveId` | `string?` | `null` | The currently displaced-to-centre feed id. |
| `OnActivate` | `EventCallback<string>` | — | Raised on ring selection; the page swaps the active feed and lazy-loads it. |
| `AriaLabel` | `string` | `"Стрічки"` | Ring landmark label. |
| `PrevLabel` / `NextLabel` | `string` | «Попередня/Наступна стрічка» | Peek-cell a11y labels. |

EventCallbacks: `OnActivate`. Slots: none — cells are data-driven. Geometry params (`Variant`, peek labels) pass straight through to `FlowRing`.

## Ratified feed inventory (7 feeds)

Which feeds a facet sees is resolved by **`FeedGroupPolicy.Resolve(roles)`** (pure, no I/O) — consumer feed first, then creator surfaces, then relationship feeds.

### Built (4)

| Id | Owner role | Label | Kind | `AllowsCreate` |
|---|---|---|---|---|
| `actual` | Student *(everyone)* | «Актуальне» | consumer / participation, week ± | no |
| `schedule` | Teacher | «Розклад» | creator / a teacher's classes | yes |
| `studio` | Host | «Студія» | creator / studio events | yes |
| `new-students` | Host *(via Teacher facet)* | «Нові учні» | relationship (greet), newest-first | no |

Per-facet ring composition (from `FeedGroupPolicy`):
- **Student** → `[actual]`
- **Teacher** → `[actual, schedule, new-students]`
- **Host** → `[actual, …, studio]`
- Multi-facet actors get the union in the policy order (everyone is a Student consumer first).

### Ratified — UNBUILT (3, separate feeds)

Each is a future **domain-projection + UI** task; **not** yet in `FeedGroupPolicy`. They project into the same [`FlowFeedItem`](../FlowFeedItem/spec.md) frame once built:

| Id | Label | Intention |
|---|---|---|
| `payments` | «Оплати» | consumer / money owed + received |
| `bookings` | «Бронювання» | consumer / who booked what |
| `crm-reminders` | «CRM-нагадування» | relationship / follow-ups due |

## States

`default` (one active, neighbours peeking) · loading (per-feed content is the drum's concern, not the ring) · empty inventory (a single-feed actor shows a static «Актуальне» with no peers) · `prefers-reduced-motion` (flat strip). All ring interaction states (hover/press/snap) are owned by `FlowRing` (canon §1 press law).

## Accessibility

- Ring is a labelled landmark (`AriaLabel`); each cell is a tab-like control ≥ 44px hit-area (canon §1); active cell exposes selected state; peek cells carry `PrevLabel`/`NextLabel`. Count badge has a text/aria affordance, not colour alone.
- Delegated to `FlowRing` — flag any gap there, not here.

## Composition

- **Composes:** [`FlowRing`](../FlowRing/spec.md) (`Variant=Feed`) — the ring geometry, tone, snap, and peek.
- **Composed by:** the **FeedPage drum** (`Components/Pages/Student/FeedPage.razor`); the active feed then expands into the vertical `FlowFeedItem` drum below. **Not** composed by `FlowFeed<TItem>` (#1944 removed it).

## Discrepancies / backlog

- **`FlowFeed<TItem>` host removed (#1944)** — the ring sits directly in the FeedPage drum; older text saying "composed by FlowFeed" is corrected here.
- Three **ratified-but-unbuilt** feeds (`payments`, `bookings`, `crm-reminders`) are not yet in `FeedGroupPolicy` — each needs a domain projection + a ring/loader entry. (#1886)
- Ring/inventory geometry lives in `FlowRing`; this spec documents only the feed-specific mapping and inventory. Keep the two in sync when the ring law changes.
- Related: #1886 (feed system) · #1943 (sparse-fill) · #1949 (follow/subscribe — a future `actual`-adjacent lens).
