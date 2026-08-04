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
`record RingCell(string Id, string Label, int? Count = null, bool Filled = false, bool Locked = false)` — merges `FlowFeedTab(Id,Label,Count?)` + `SettingsCategory(Id,Label,Filled,Locked)`.

Cell decoration by data present: `Count` → count badge (feed groups); `Filled` → ✓ (settings, filled block); `Locked` → lock glyph + inert peek (hard-gate sibling).

## Behaviour (canon §6a)

- Active centred + full contrast (take glow on labels where the surface lights it); neighbours peek via **scale + a quieter ink** (`--sumi-3`) — **never a group `opacity`**, which composites the label itself and took it to 2.25:1 light / 2.88:1 dark, under AA, on a cell whose whole content is that label (#3571); a child cannot opt out of its parent's opacity, so the de-emphasis must live in the token. **Flat, labels never tilt or distort** (§6a: rotation must never distort the text you read; the barrel is foreshortened by scale, not `rotateY`/`perspective`); wrap after last→first; **fixed vertical stripe separators** (px height, not %); snap ratchet one-at-a-time. **The ratchet reads as the ring ROTATING:** the whole track **translates** by one position (labels slide together, the new centre arriving from the edge — cf. эталон `./mockup.html` `.track{transition:transform}`), not a discrete per-label swap; direction (prev/next) carried by the slide.
- All cells same width — the active is **contrast, not size**.
- **Edges dissolve by tone, never by transparency (§6a-edge, #2975).** Both consumers pin the ring as a sticky **occluder** over scrolling content, so the band's background must stay opaque at every pixel — a `mask` fades the background along with the labels, and scrolling rows bleed through the band's sides (#2701 → #2959). But an opaque *flat* band ends in a hard straight edge, which is a stroke drawn in tone (§0.2). So the band background is an **opaque horizontal gradient**: `--paper` at both edges, `--paper-1` across the middle. The label overlay dissolves the peek cells into `--paper` too — into the tone the band edge is arriving at, not a flat band colour that would repaint the hard edge on top of the gradient. The **hairline** under the band lives here (not in the consumers, where it used to be declared twice) and fades at its own ends for the same reason.
- Locked peek: shows lock glyph, `aria-disabled`, non-navigable.

## Accessibility

`role="tablist"`; active `aria-selected="true"`; peeks are `tab`/buttons (or `aria-disabled` when locked). Keyboard ←/→ to ratchet.

## Composition

- **Composed by:** Стрічка (`/me/feed` shell — feed-group tabs, cell=Count), the settings editing-surface (§4a — category cells, ✓/lock), and the §4a create-form block-drum.
- **Composes:** stripe separators; cell glyphs (✓ / lock — route via `FlowIcon`).

## Migration (B1)

Replace `FlowFeedGroupBar` (cell → `RingCell{Count}`) and `SettingsCategoryDrum` (cell → `RingCell{Filled,Locked}`) with `FlowRing`. Keep the two enter-animation classes. Net: **2 components → 1**. Vertical `FlowFeed` (data-drum) and `Gallery` (photo scroll) are **not** folded — they share the §6a *visual*, not this ring's code (verified).

## Discrepancies / backlog

- Confirm no behavioural divergence lost in the merge (count-only vs lock/✓ peek states both preserved). Add an architecture/component test asserting the single ring primitive. (#1886)
- **Resolved (#2263):** the implementation had drifted from this spec's own "all cells same width" line — `.fr--settings` carried a 150px cell width vs the feed ring's 140px, and `SettingsShell` never gave its ring the feed ring's flush-under-header/sticky/symmetric-padding treatment (page-canon §5a). Both fixed: `FlowRing.razor.css` no longer has a per-variant cell width; `SettingsShell.razor.css` now has a `.ss ::deep .fr` rule matching `FeedPage.razor.css`'s `.me-shell ::deep .fr` (sticky, `top:0`, symmetric 5px padding, hairline border). Guarded by `SettingsRingFlushTests`.
