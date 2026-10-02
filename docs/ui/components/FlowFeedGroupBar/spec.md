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
- **A count is UNREAD, the way the bell's is — and it is the bell's own (#6257, owner rulings 2026-09-25).** A cell's number is how many things in it the reader has not read yet, never a state total. It is driven by the notifications that already exist: every informative event already lands under the bell as a notification, and the same notification also counts on the cell it belongs to. There is **one read-state, the notification's own** (`NotificationRequest.IsRead`) — no feed-side read cursor exists or is needed.
  - **Which cell a notification counts on = the feed cell its deep link opens.** `NotificationTarget.Resolve(templateKey, storedTarget)` already decides where a notification's card sends the reader; when that is `/me/feed?group=<id>`, `<id>` is its cell. One mapping, so the card and the badge cannot disagree. A notification that deep-links anywhere else (a page, the calendar) counts under the bell only. **One exception, placed by subject rather than by card:** the booking trio's card routes by who received it (#4139 — the studio's Host to «Бронювання», the class's linked instructor to `/practitioner/schedule`), but a host who teaches their own classes IS that instructor, so read by the card alone a studio would never see a booking count (measured on the local demo stand while building #6257). A booking of studio T is in T's «Бронювання», so these keys count there, and the tenant rule below keeps a collaborator's copy from another studio out. The mapping lives in the Web layer (`FeedNotificationCounts`), next to `FeedGroupPolicy`: Notifications knows nothing about feed cells, and no source module knows about read-state.
  - **Only what a row can read counts.** A notification counts on a cell only if its `CorrelationKey` is the id of a row the reader can open there — otherwise opening rows could never clear it, and the badge would sit on a number nothing on screen moves, which is the defect this replaced. `attendance.host_registered_participant` is keyed `{occurrence}:{participant}` and no feed row carries that id, so it counts under the bell alone although its card opens «Бронювання». The counted templates are named in `FeedNotificationCells.CountedTemplateKeys`, and the unread read is filtered by them in SQL.
  - **One item, one count.** A notification is written once per channel, and one item can collect several (booked, then cancelled). The cell counts **distinct items** — distinct `CorrelationKey` — among the reader's unread notifications mapped to it.
  - **Scoped like the cell.** A tenant-scoped cell counts only notifications written under the facet's tenant; «Оренда приміщень» (a sub-view of «Студії» since #6296) is actor-scoped across venues, so it counts the reader's own notifications whatever studio sent them — `FeedNotificationCells.ActorScoped` names the PARENT id (`studio-relations`), since `CellOf` resolves through `ResolveAlias` before this check runs. **«Інтерес» (#6641) is actor-scoped by TEMPLATE instead**, on a cell that stays tenant-scoped: `interest.requested` is filed under `TenantId.Platform` (the request is platform-owned, DEC-011), so the tenant check would drop it for every reader, including the practitioner with no studio it exists for — while scoping the whole «Бронювання» cell would let another studio's booking notification count. `FeedNotificationCells.ActorScopedTemplates` is that narrower door. **Known edge:** a studio owner who is also a practitioner sees the count on the Host facet's «Бронювання» too, which has no «Інтерес» sub-view to clear it there — it clears from the Teacher facet, or under the bell.
  - **Reading clears it, three ways, and the bell drops with it.** Opening a row marks read every unread notification whose `CorrelationKey` is that row's id; «Прочитати все» on the plate (`FlowFeedToolbar`) marks read every unread notification counted on the active cell; reading under the bell (one, or all) clears the cell too, because it is the same row. The count is re-read after each, without a reload, and the header bell refreshes at once rather than on its 30-second poll.
  - **Ongoing state is the status badge's job, not the counter's.** An unpaid debt that has been read stays visibly unpaid through its row's status badge and no longer counts. That is why a cell whose events raise no notification for its reader carries no count, however much is open in it.
  - **The counted set is therefore measured, not declared** — it is whatever has a notification mapped to it. At #6257:

  | cell | notifications that count on it | row matched by |
  |---|---|---|
  | «Бронювання» (`bookings`) | `booking.host_notified` · `booking.host_cancelled` · `booking.host_seat_released` — whichever branch received them, within the studio that wrote them · **`interest.requested`** (#6641) — the practitioner's «Інтерес» sub-view, **actor-scoped by template** (see below) | `BookingId`; `interest.requested` by the request's id |
  | «Оплати» (`payments`) | `payment.host_received` · `payment.host_refund_owed` · `payment.host_over_settled` | `PaymentId`; the over-settled one by `OrderId` (its credit row) |
  | «Оренда приміщень» (`studio-relations`, `view=leases` — #6296) | `lease.proposed` | `HostLeaseId` |

  «Черга», «Оренда» and the rent half of «Оплати» carried a state count until #6257 and carry none now: nothing notifies their reader today (no host notification for a waitlist join, a lease answer, or rent due). Their open items stay visible through their rows' status badges; a notification for any of them, when added, counts here with no change to this component.

  Three properties of the number itself, each one deliberate:
  - **Re-read on every load of the active cell, never resolved once** — and after every read action above (`FeedPage.RefreshRingCountsAsync`).
  - **Not windowed, although the cell's CONTENT is.** An unread notification about a payment older than the cell's window still counts; «Прочитати все» clears it, opening a row cannot (the row is not on screen). The badge may legitimately exceed the rows shown.
  - **A zero and a failure both render nothing.** `FlowRing` draws the badge on `Count is > 0`, and a failed read degrades to `null` rather than `0` — a wrong number is worse than an absent one.

  **A section cell carries the sum of its cells' counts, on BOTH surfaces.** §6a-group's section sum is the ring's; the workspace draws the same sum on the section's header (then `WorkspacePage`, now the launcher sheet — #6257, #6368) — until #6257 the workspace badged the cell and not its section, while the ring badged both, so the same number sat in different places.

  **Superseded by #6257:** the state-count table this bullet carried from #5942/#5952/#5953 (queued waitlist, `Proposed` leases, unsettled money + rent due). It answered «how many need you»; the owner ruled the badge answers «what is new for you», because a state count is one nothing the reader does on screen can move.
- **«Актуальне» is the fixed centre anchor (#2902)** — it is the **physical centre** of the ring in every facet and the **default active cell** on entry, resolved **by id** (`_groups.First(g => g.Id == "actual")`), never by list position. `FeedGroupPolicy.Resolve` lays the ring out **centre-anchored**: Актуальне at the middle, the remaining cells ranked by operational frequency and fanned out **alternating sides outward** from centre, so the two highest-frequency cells are its immediate neighbours (one swipe each side) and frequency falls off symmetrically toward the wrap seam at the back. The order is a stable fan-out over an **explicit per-facet rank list** — deterministic across refreshes and circuits, never registration/fold order (which left Актуальне flanked by the last-folded admin cell, #2506→#2536).
- **Two-level ring past ~7 cells (§6a-group, #4800).** The anchor law above is unchanged; what changed is what it ranks. A practitioner facet resolves **19 cells** (host) / 17 (teacher) into a control that shows three and moves **one per ratchet** — «Клієнти» was eight ratchets from «Актуальне». So the cells are partitioned into **sections** (`FeedGroupPolicy`), the top ring carries **one cell per section**, and this component holds the level:
  - **Top ring** — section cells (chevron after the label) plus any section-less cell in its own right («Актуальне»). A section cell carries the **sum** of its cells' counts and lights when the feed on screen belongs to it.
  - **Descend** — activating a section cell opens it and raises `OnActivate` with that section's **remembered** cell (first entry: its highest-ranked one). The page never sees a section id; `FeedPage` is unchanged by this feature.
  - **Return** — the section ring **wraps through its parent**: a `Parent` cell (chevron before the label) sits at the seam, so ratcheting past either end reaches it in one step. Activating it raises **no** `OnActivate` — you come back to the top ring still reading what you were reading.
  - **Short rings are untouched** — the student's three cells (#2903) declare no section and render exactly as before, cue-free. Grouping is what a ring grows into.
  The state (open section, per-section memory) lives **here**, not in `FlowRing`: the primitive stays flat and stateless about levels and knows only a per-cell `FlowRingCue`. See [`FlowRing` spec → Two-level ring](../FlowRing/spec.md).
- **Activating a tab displaces the current** — `ActivateAsync(id)` swaps `_active`, resets the search query, and **lazily loads that feed's content on selection** (`LoadActiveAsync` calls the group's loader for `now … now+90d`). Content is not fetched until its feed becomes active.
- **Position-indicator dots (#2904)** — a quiet meta row of M dots UNDER the ring (M = resolved cell count), so a host with 13+ cells can see cells exist beyond the side-fade (the 3-visible+fade grammar alone reads as «that's all», same as the 3-key dock). **They count the CURRENT ring** (#4800): inside a section they show that section's own cells, since what they answer is «how much of THIS ring is behind the fade» — and inside a section no dot is the anchor, because a section has no «Актуальне» to be symmetric about. It is NOT a linear «N of M» counter — the ring is centre-symmetric (#2902), so absolute index is meaningless. Instead: the **«Актуальне» dot is the ANCHOR** — larger and `--take`-tinted, always visible, marking the centre; the **active** dot is filled (`--sumi-2`); the rest are the faded meta tone (`--sumi-4`, no colour outside the palette). The host reads «where the anchor is, where I am relative to it, how many total» as density around centre, not a precise count. The dots are a **quiet meta layer**: `aria-hidden` (the ring itself carries the tab semantics), they do NOT light, do NOT take focus, and do NOT compete with «зараз» or the active-cell label.
- **Dock return-to-anchor (#2904)** — tapping the **Стрічка** dock key while already on `/me/feed` re-centres the ring on «Актуальне» + scrolls the drum to «зараз» (the «tap active tab = go home» convention, behaviour only — not a second nav level). Getting lost becomes one tap home. Wired via `ShellDockState.RequestFeedHome()` → the page's anchor handler; off `/me/feed` the key navigates as before. Instant under `prefers-reduced-motion`.
- `prefers-reduced-motion` → the ring flattens to a plain strip (delegated to `FlowRing`).

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Tabs` | `IReadOnlyList<FlowFeedTab>` | `[]` *(EditorRequired)* | The actor's feed inventory (id + label + optional count + optional `Section`). Built by the page from `FeedGroupPolicy.Resolve(roles)`. A section's cells arrive **contiguous, in top-ring order**, which is how both levels are recovered from one list; `Section` is null on a short ring. |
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

Per-facet rank order (rank 0 = centre anchor; the ring is then fanned out from it — this is the frequency ranking, NOT the left-to-right layout, which alternates outward from centre). **Authoritative copy is `Feed/FeedGroupPolicy.cs`** — this one has drifted before (it was missing `membership-plans`, `host-leases` and `pro-upgrade` for months):
- **Student** (3 cells, ring == dock, #2903) → rank `[actual, favorites, discover]` — under the grouping threshold, so **no sections**.
- **Teacher** → `[actual, schedule, new-students, spaces, payments, clients, slots, bookings, waitlist, orders, products, memberships, membership-plans, content, achievements, discover, favorites]`
- **Host** → `[actual, payments, clients, slots, studio, bookings, waitlist, orders, products, memberships, membership-plans, content, notifications, achievements, practitioners, discover, favorites, host-leases, pro-upgrade]`
- Roles never mix (`ActiveFacetRoles.EffectiveRolesAsync` = Student + at most one creator facet); `actual` is resolved for every facet (everyone is a consumer) and is always the anchor. The frequency ranking differs per facet — a host lives in Оплати/Клієнти, a teacher in Розклад/Учні — but the **anchor law is identical**: Актуальне centred, frequency fanning outward.

**Section map (§6a-group, #4800)** — one map for every facet, because a cell's subject does not change with who is looking; only its *rank* does. «Актуальне» is deliberately absent: a cell with no section stays on the top ring as itself.

| Section | Label | Cells |
|---|---|---|
| `money` | «Фінанси» | payments · orders · products · memberships · membership-plans · pro-upgrade |
| `people` | «Люди» | clients · waitlist · new-students · practitioners · notifications |
| `classes` | «Графік» | studio · schedule · slots · bookings · spaces · host-leases |
| `community` | «Спільнота» | discover · favorites · content · achievements |

**A section label may not be a cell label**, and this is a rule rather than a matter of taste. «Заняття» was the ratified name for `classes` until the ring was driven live: that section holds the cell `slots`, which is *also* «Заняття», so the parent cell at the wrap seam, the section it returns to and one of its members were three different things wearing one word — a collision that is invisible on a flat ring and unavoidable on a two-level one, where both levels sit within a ratchet of each other. It passed the taxonomy review and every unit test; only a real click found it. So the fix is the guard (`FeedGroupLabelTests.NoSectionLabel_CollidesWithACellLabel`), and the rename to «Графік» is only what the guard demanded — **the first time it ran it demanded it twice**: the English label chosen to replace it, "Schedule", collided in turn with the `schedule` cell, in a locale nobody had opened. That second collision is the argument for the guard over the rename. One is a word; the other is the only thing that checks every label in every locale on every run.

A **section's rank is derived** from its highest-ranked cell rather than kept in a second list, which is what makes the #2902 promise survive the level change with nothing to keep in sync: a host gets «Фінанси» beside the anchor (rank of `payments` = 1), a teacher gets «Графік» there (rank of `schedule` = 1), from the same rank lists above. Resulting top rings — host: `Спільнота · Люди · [Актуальне] · Фінанси · Графік`; teacher: `Спільнота · Люди · [Актуальне] · Графік · Фінанси`.

*«Сторінки» and «Досягнення» sit in «Спільнота» on the strength of what they are about, not on evidence that each earns its own cell — whether they duplicate something is [#4831](https://github.com/DMykhalchenko/FlowOS/issues/4831), deliberately not #4800's question.*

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
