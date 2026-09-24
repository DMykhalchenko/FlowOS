# FlowRing — spec (consolidation target)

| field | value |
|---|---|
| **Type** | `FlowRing` *(new — consolidates two existing components)* |
| **Supersedes** | `FlowFeedGroupBar` + `SettingsCategoryDrum` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a (ring of feed groups) · §4a (settings drum) |
| **Vocabulary** | DrumFeed / ring |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Status** | spec-done — **consolidation B1 (code-verified 2→1)** |

The horizontal **wrap-around ring** (a barrel turned sideways): active cell **centred**, ±1 neighbours **peek** (scale + a quieter ink, same width — **flat, no `rotateY` tilt**), the ring **rotates** on ratchet (the whole track slides one position, labels moving together), **wraps**, with fixed vertical **stripe separators** and a snap ratchet (one at a time). One primitive for **both** the Стрічка feed-group ring (§6a) **and** the settings-category drum (§4a).

**Why one component (verified):** `SettingsCategoryDrum`'s own header says *"Modelled on FlowFeedGroupBar's ring geometry, kept self-contained"* — a deliberate duplicate. Both share `role=tablist`, prev-peek / active / next-peek, wrap-ring `(i±1+n)%n`, `_enterClass` (rp/rn enter direction), stripe separators, `ActiveId` / `OnActivate` / `IndexOf`. Only the **cell decoration** differs.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Cells` | `IReadOnlyList<RingCell>` | `[]` | The ring items. |
| `ActiveId` | `string?` | `null` | Active cell (defaults to first). |
| `OnActivate` | `EventCallback<string>` | — | Fired on prev/next/select. |
| `AriaLabel` | `string?` | — | Accessible name. |

**`RingCell`** = the superset of the two current models:
`record RingCell(string Id, string Label, int? Count = null, bool Filled = false, bool Locked = false, RingCue Cue = RingCue.None)` — merges `FlowFeedTab(Id,Label,Count?)` + `SettingsCategory(Id,Label,Filled,Locked)`, plus the two-level cue below.

Cell decoration by data present: `Count` → count badge (feed groups); `Filled` → ✓ (settings, filled block); `Locked` → lock glyph + inert peek (hard-gate sibling); `Cue` → the **navigation** marks of the two-level ring (§6a-group) — `Section` a descend chevron, `Parent` a return chevron. `Cue` is deliberately an enum and not two more booleans: the two are mutually exclusive by construction (a cell cannot be both the way down and the way back), and a bool pair would make that unsayable.

**By data present means on EVERY cell that carries it — peeks included, not the active cell only (#3992).** Seeing that a group you are *not* on has items is the ring's reason to exist; a decoration withheld until you ratchet to it answers the question only after you have already acted on it. The active/peek difference is **tone, not presence**, and it lives in the CSS, alongside the ink-recede the label already uses (#3571 — colour, never opacity): a peek count is a **bare muted numeral** (`--sumi-3`, no pill, no fill, no glow); the **filled take pill + glow is the active cell's lit treatment**, exactly as `./mockup.html` scopes it (`.badge{background:none;color:--sumi-3}` + `.cell.d0 .badge{background:--take;color:--paper}`). The ✓ stays take-stroked while peeking — a completed section reads as complete at a glance — with only the glow scoped to the active cell.

## Behaviour (canon §6a)

- Active centred + full contrast (take glow on labels where the surface lights it); neighbours peek via **scale + a quieter ink** (`--sumi-3`) — **never a group `opacity`**, which composites the label itself and took it to 2.25:1 light / 2.88:1 dark, under AA, on a cell whose whole content is that label (#3571); a child cannot opt out of its parent's opacity, so the de-emphasis must live in the token. **Flat, labels never tilt or distort** (§6a: rotation must never distort the text you read; the barrel is foreshortened by scale, not `rotateY`/`perspective`); wrap after last→first; **fixed vertical stripe separators** (px height, not %); snap ratchet one-at-a-time. **The ratchet reads as the ring ROTATING:** the whole track **translates** by one position (labels slide together, the new centre arriving from the edge — cf. эталон `./mockup.html` `.track{transition:transform}`), not a discrete per-label swap; direction (prev/next) carried by the slide.
- All cells same width — the active is **contrast, not size**.
- **Edges dissolve by tone, never by transparency (§6a-edge, #2975).** Both consumers pin the ring as a sticky **occluder** over scrolling content, so the band's background must stay opaque at every pixel — a `mask` fades the background along with the labels, and scrolling rows bleed through the band's sides (#2701 → #2959). But an opaque *flat* band ends in a hard straight edge, which is a stroke drawn in tone (§0.2). So the band background is an **opaque horizontal gradient**: `--paper` at both edges, `--paper-1` across the middle. The label overlay dissolves the peek cells into `--paper` too — into the tone the band edge is arriving at, not a flat band colour that would repaint the hard edge on top of the gradient. The **hairline** under the band lives here (not in the consumers, where it used to be declared twice) and fades at its own ends for the same reason.
- Locked peek: shows lock glyph, `aria-disabled`, non-navigable.

## Two-level ring (§6a-group, #4800)

**`FlowRing` itself stays flat and stateless — it renders the cells it is given and knows nothing about levels.** The two-level behaviour is the ADAPTER's (`FlowFeedGroupBar`): it holds which section is open, swaps the item list, and remembers the last leaf per section. This is the same boundary that already lets one ring serve two unrelated hosts — the primitive carries geometry, the adapter carries meaning — and it is why the settings drum (§4a) inherits nothing from this change.

What the primitive gains is one cue, `Cue`, and it is drawn like every other decoration: **a glyph, per cell, active or peeking**, with the active/peek difference in tone (`FlowRing.razor.css`), never in presence. A `Section` cell shows a small chevron **after** its label — the way down; a `Parent` cell shows one **before** it — the way back. Both are `FlowIcon`-routed strokes at the peek's own ink, never a colour-only signal (§9).

The adapter's state machine, in full:

| The active cell is | Top ring shows | Ratchet moves within |
|---|---|---|
| a leaf with no section | all sections + all section-less leaves | the top ring |
| a leaf inside section S | *(descended)* S's leaves + S's `Parent` cell at the seam | S |

- **Descend** — activating a `Section` cell opens it and immediately activates its remembered leaf (first entry: its highest-ranked leaf). The adapter raises `OnActivate` with that **leaf's** id; the host never sees a section id, so `FeedPage` needs no knowledge of sections at all.
- **Return** — activating the `Parent` cell closes the section and raises **no** `OnActivate`: the feed under the ring is unchanged, and the top ring simply lights the section that contains what is still on screen (§6a-group rule 3).
- **Remembering** — the last leaf activated in each section is kept for the session, so leaving «Фінанси» on «Абонементи» and coming back lands on «Абонементи», not on «Оплати».
- **Ungrouped stays ungrouped** — when no item declares a section the adapter is a pass-through and the ring is byte-for-byte what it was. The student's three-cell ring (#2903) takes this branch, which is why grouping cost it nothing.

**Where the taxonomy lives:** `FeedGroupPolicy` — the same pure function that already ranks and fans the cells (#2902). It gains a per-facet section map and arranges sections around the «Актуальне» anchor, then the leaves inside each section in rank order. Nothing about sections reaches the Feed module; a section is a fact about the RING, not about the domain.

## Gesture & keyboard (§6a-gesture, #4770)

The ring was **tap-only** from the day it was written — `GoPrev`/`GoNext` fired from the two peek buttons and from nothing else, so reaching the next lens meant hitting a half-faded cell at the band's edge. #4770 adds two more triggers for the **same** ratchet. Nothing about the ring's state, geometry or animation changes; `GoPrev`/`GoNext` remain the only movers.

| Trigger | Prev | Next | Where it is handled |
|---|---|---|---|
| Peek tap (unchanged) | prev peek | next peek | `@onclick` in `FlowRing.razor` |
| Pointer swipe / drag | drag right | drag left | `wwwroot/js/flow-ring.js` → `[JSInvokable] Ratchet(int)` |
| Horizontal wheel / shifted wheel | `deltaX < 0` | `deltaX > 0` | same module |
| Keyboard | `ArrowLeft` | `ArrowRight` | `@onkeydown` on the tablist root |

- **One gesture is one ratchet.** Momentum, distance and velocity are read only to decide *whether* the ratchet fires, never *how far* it goes. §6a-group's exit lives at the wrap seam and is reachable in one step precisely because a swipe and a peek tap are the same move; a distance-proportional swipe would sail past it.
- **The track never follows the finger.** No rubber-band, no partial cell, no live transform. Recognition happens on release; the ring then plays the existing slide. This is also why the gesture costs no per-move round-trip on a Blazor Server circuit — the JS module decides locally and calls .NET **once**, when a ratchet actually fires.
- **Vertical intent belongs to the feed.** The ring is a pinned occluder across the top of a scrolling drum (§6a-edge), so a pointer gesture claims the ratchet only when it is dominantly horizontal (`|dx| > |dy|`, past a `36px` threshold), and a vertical wheel over the band scrolls the feed exactly as it does elsewhere. `touch-action: pan-y` on `.fr` states the same split to the browser, so vertical panning stays native and never waits on script.
- **A wheel is rate-limited to one ratchet per flick.** A trackpad emits a burst of `wheel` events per gesture; the module accumulates `deltaX` to a `48px` threshold, fires once, then ignores the rest of the burst for the length of the slide. Without this a single two-finger flick would cross the whole ring.
- **The focus indicator is the band's hairline lighting, not an outline.** The root had to become focusable for ←/→ to have somewhere to land, and a `:focus-visible` outline around it would be a frame drawn on a surface whose whole language is lines and tone (§0.2, §3, §6a). The ring already answered this: `.fr-prev`/`.fr-next` take `outline: none` and show focus as scale + the label brightening. So the root's own `::before` hairline lights to `--take` across the band — the same "a line lights at the focus" the feed uses at «зараз» (§0.3), full-bleed so it is unmissable rather than a hairline to hunt for.
- **The section-centre button's own focus indicator follows the same law (#4837).** §6a-group's centre cell is a real `<button>` when it wraps a section (#4800), so it can take keyboard focus too — but it shipped with a plain `outline`/`border-radius` box, the exact frame the root's own clause above exists to rule out. Fixed the same way, scoped to the cell: `outline: none`, a lit line under the label (`::after`, full-bleed to `var(--take)`, matching the root hairline and the feed's «зараз» bottom-border), plus `transform: scale(.96)` as the tactile cue `.fr-prev`/`.fr-next` use. The label-brightening half of that pair doesn't apply here — the active cell is already at full `--take-ink`, its brightest tone, so the line carries the signal alone.
- **Interop is attached by the primitive, once, and torn down with it.** `FlowRing` imports the module in `OnAfterRenderAsync`, hands it the root `ElementReference` and a `DotNetObjectReference`, and detaches in `DisposeAsync` (swallowing `JSDisconnectedException`, the house pattern). Both consumers — the Стрічка ring and the settings drum — therefore gain the gesture in one change and **cannot diverge**, the same argument §6a-edge uses for putting the edge treatment here rather than in each host.

## Accessibility

`role="tablist"`; active `aria-selected="true"`; peeks are `tab`/buttons (or `aria-disabled` when locked). Keyboard ←/→ to ratchet — **implemented in #4770**, handled on the tablist root so it fires while a peek button holds focus (Tab to a peek, then arrow). Locked cells are skipped by neither key nor gesture: the ratchet lands on them exactly as `GoPrev`/`GoNext` always have, and the cell is inert once there — a gesture that silently jumped a locked cell would make the ring's length depend on state the reader cannot see.

## Composition

- **Composed by:** Стрічка (`/me/feed` shell — feed-group tabs, cell=Count), the settings editing-surface (§4a — category cells, ✓/lock), and the §4a create-form block-drum.
- **Composes:** stripe separators; cell glyphs (✓ / lock — route via `FlowIcon`).

## Migration (B1)

Replace `FlowFeedGroupBar` (cell → `RingCell{Count}`) and `SettingsCategoryDrum` (cell → `RingCell{Filled,Locked}`) with `FlowRing`. Keep the two enter-animation classes. Net: **2 components → 1**. Vertical `FlowFeed` (data-drum) and `Gallery` (photo scroll) are **not** folded — they share the §6a *visual*, not this ring's code (verified).

## Discrepancies / backlog

- **Resolved (#3992):** the merge DID lose one — the backlog line above asked whether "count-only vs lock/✓ peek states" both survived, and for ~a year nobody answered it. They had not: `Locked` was carried onto peeks correctly, while `Count` and `Filled` were rendered only inside the `.fr-active` block, so a peeking group never showed that it had items. The scoping was even documented as intentional in `FlowRingItem`'s own header comment ("a Count badge on the active cell") — a divergence written down as a decision instead of checked against §6a, this spec's "by data present" line, and the mockup, all three of which say per-cell. Fixed in `FlowRing.razor` (one shared decoration fragment used by the active cell and all four peek branches) with the active/peek split moved into `FlowRing.razor.css` as tone. Guarded by `FlowRingTests` peek-decoration cases. **A required field's honest-looking answer is not an answer** — «confirm X» sat unconfirmed precisely because it read as already done.
- **Resolved (#4770):** the Accessibility section promised "Keyboard ←/→ to ratchet" while `FlowRing.razor`, `FlowFeedGroupBar.razor` and `FeedPage.razor` carried no `@onkeydown` and no `ArrowLeft`/`ArrowRight` handling at all (found reviewing #4800, which declined to fix it because a key handler on the shared primitive reaches the settings drum too and belonged with this gesture work). #4770 adds all three inputs — pointer swipe, horizontal wheel, ←/→ — as **one ratchet with three triggers** (§6a-gesture). The promise was left stated and named rather than quietly deleted, which is why it was still there to keep.
- Add an architecture/component test asserting the single ring primitive. (#1886)
- **The feed's `Count` carries no production data (#3995).** `FeedPage` builds every `FlowFeedTab` without one, so on the Стрічка ring the badge renders on NO cell — the only call sites passing a count are in `FlowFeedComponentsTests`. The path above (`Count` → `.fr-count`) is live, styled and test-covered against nothing, which is why #3992's fix is observable only on the settings ring's ✓. What the number should count is an open product question, not an omission to fill in.
- **Resolved (#2263):** the implementation had drifted from this spec's own "all cells same width" line — `.fr--settings` carried a 150px cell width vs the feed ring's 140px, and `SettingsShell` never gave its ring the feed ring's flush-under-header/sticky/symmetric-padding treatment (page-canon §5a). Both fixed: `FlowRing.razor.css` no longer has a per-variant cell width; `SettingsShell.razor.css` now has a `.ss ::deep .fr` rule matching `FeedPage.razor.css`'s `.me-shell ::deep .fr` (sticky, `top:0`, symmetric 5px padding, hairline border). Guarded by `SettingsRingFlushTests`.
