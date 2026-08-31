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
- **«Актуальне» is the fixed centre anchor (#2902)** — it is the **physical centre** of the ring in every facet and the **default active cell** on entry, resolved **by id** (`_groups.First(g => g.Id == "actual")`), never by list position. `FeedGroupPolicy.Resolve` lays the ring out **centre-anchored**: Актуальне at the middle, the remaining cells ranked by operational frequency and fanned out **alternating sides outward** from centre, so the two highest-frequency cells are its immediate neighbours (one swipe each side) and frequency falls off symmetrically toward the wrap seam at the back. The order is a stable fan-out over an **explicit per-facet rank list** — deterministic across refreshes and circuits, never registration/fold order (which left Актуальне flanked by the last-folded admin cell, #2506→#2536).
- **Activating a tab displaces the current** — `ActivateAsync(id)` swaps `_active`, resets the search query, and **lazily loads that feed's content on selection** (`LoadActiveAsync` calls the group's loader for `now … now+90d`). Content is not fetched until its feed becomes active.
- **Position-indicator dots (#2904)** — a quiet meta row of M dots UNDER the ring (M = resolved cell count), so a host with 13+ cells can see cells exist beyond the side-fade (the 3-visible+fade grammar alone reads as «that's all», same as the 3-key dock). It is NOT a linear «N of M» counter — the ring is centre-symmetric (#2902), so absolute index is meaningless. Instead: the **«Актуальне» dot is the ANCHOR** — larger and `--take`-tinted, always visible, marking the centre; the **active** dot is filled (`--sumi-2`); the rest are the faded meta tone (`--sumi-4`, no colour outside the palette). The host reads «where the anchor is, where I am relative to it, how many total» as density around centre, not a precise count. The dots are a **quiet meta layer**: `aria-hidden` (the ring itself carries the tab semantics), they do NOT light, do NOT take focus, and do NOT compete with «зараз» or the active-cell label.
- **Dock return-to-anchor (#2904)** — tapping the **Стрічка** dock key while already on `/me/feed` re-centres the ring on «Актуальне» + scrolls the drum to «зараз» (the «tap active tab = go home» convention, behaviour only — not a second nav level). Getting lost becomes one tap home. Wired via `ShellDockState.RequestFeedHome()` → the page's anchor handler; off `/me/feed` the key navigates as before. Instant under `prefers-reduced-motion`.
- `prefers-reduced-motion` → the ring flattens to a plain strip (delegated to `FlowRing`).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Tabs` | `IReadOnlyList<FlowFeedTab>` | `[]` *(EditorRequired)* | The actor's feed inventory (id + label + optional count). Built by the page from `FeedGroupPolicy.Resolve(roles)`. |
| `ActiveId` | `string?` | `null` | The currently displaced-to-centre feed id. |
| `AnchorId` | `string?` | `null` | The centre-anchor feed id («Актуальне» = `FeedGroupPolicy.ActualId`) — the indicator dot that is drawn larger + `--take`-tinted (#2904). |
| `OnActivate` | `EventCallback<string>` | — | Raised on ring selection; the page swaps the active feed and lazy-loads it. |
| `AriaLabel` | `string` | `"Стрічки"` | Ring landmark label. |
| `PrevLabel` / `NextLabel` | `string` | «Попередня/Наступна стрічка» | Peek-cell a11y labels. |

EventCallbacks: `OnActivate`. Slots: none — cells are data-driven. Geometry params (`Variant`, peek labels) pass straight through to `FlowRing`.

## Ratified feed inventory

Which feeds a facet sees is resolved by **`FeedGroupPolicy.Resolve(roles)`** (pure, no I/O). The output is **centre-anchored** (#2902): «Актуальне» at the physical centre, the rest fanned out by operational-frequency rank (see the anchor bullet in *Ring behaviour* above). *(The `## Built` table below still lists the pre-#2473 inventory; the folded `/admin/*` list cells — «Заняття»/«Бронювання»/«Клієнти»/«Оплати»/«Товари»/… — are ALSO resolved for the practitioner facets and carry ranks in the per-facet order lists. Full authoritative inventory + ranks live in `Feed/FeedGroupPolicy.cs`; this table is a partial illustration pending a canon-rot refresh.)*

### Built

| Id | Owner role | Label | Kind | `AllowsCreate` |
|---|---|---|---|---|
| `actual` | Student *(everyone)* | «Актуальне» | consumer / participation, week ± | no |
| `discover` | Student | «Пошук» | consumer / public open slots (#1986) | no |
| `favorites` | Student | «Обране» | consumer / followed teachers + studios, merged (#2412) | no |
| `schedule` | Teacher | «Розклад» | creator / a teacher's classes | yes |
| `spaces` | Teacher | «Простори» | creator / unclaimed open slots (#2322) | no |
| `new-students` | Teacher facet | «Учні» | relationship, full roster newest-first (#4756 — label used to say "new", the cell was always every student) | no |
| `studio` | Host | «Студія» | creator / studio events | yes |
| `payments` | Teacher **or** Host | «Оплати» | money owed + received (#2326) | no |

Per-facet rank order (rank 0 = centre anchor; the ring is then fanned out from it — this is the frequency ranking, NOT the left-to-right layout, which alternates outward from centre):
- **Student** (3 cells, ring == dock, #2903) → rank `[actual, favorites, discover]`
- **Teacher** → rank `[actual, schedule, new-students, spaces, payments, clients, slots, bookings, waitlist, orders, products, memberships, content, achievements, discover, favorites]`
- **Host** → rank `[actual, payments, clients, slots, studio, bookings, waitlist, orders, products, memberships, content, notifications, achievements, practitioners, discover, favorites]`
- Roles never mix (`ActiveFacetRoles.EffectiveRolesAsync` = Student + at most one creator facet); `actual` is resolved for every facet (everyone is a consumer) and is always the anchor. The frequency ranking differs per facet — a host lives in Оплати/Клієнти, a teacher in Розклад/Учні — but the **anchor law is identical**: Актуальне centred, frequency fanning outward.

### Ratified — UNBUILT (2, separate feeds)

Each is a future **domain-projection + UI** task; **not** yet in `FeedGroupPolicy`. They project into the same [`FlowFeedItem`](../FlowFeedItem/spec.md) frame once built:

| Id | Label | Intention |
|---|---|---|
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
- Two **ratified-but-unbuilt** feeds (`bookings`, `crm-reminders`) are not yet in `FeedGroupPolicy` — each needs a domain projection + a ring/loader entry. (#1886) *(narrowed, canon-rot sweep #2460: `payments` **is built** — `Feed/FeedGroupPolicy.cs:14,53-54`, #2326.)*
- Ring/inventory geometry lives in `FlowRing`; this spec documents only the feed-specific mapping and inventory. Keep the two in sync when the ring law changes.
- Related: #1886 (feed system) · #1943 (sparse-fill). *(The old "#1949 — follow/subscribe, a future lens" pointer is retired: follow shipped and the Favorites feed is built on it, #2412.)*
