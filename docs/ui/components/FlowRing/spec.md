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

**By data present means on EVERY cell that carries it — peeks included, not the active cell only (#3992).** Seeing that a group you are *not* on has items is the ring's reason to exist; a decoration withheld until you ratchet to it answers the question only after you have already acted on it. The active/peek difference is **tone, not presence**, and it lives in the CSS, alongside the ink-recede the label already uses (#3571 — colour, never opacity): a peek count is a **bare muted numeral** (`--sumi-3`, no pill, no fill, no glow); the **filled take pill + glow is the active cell's lit treatment**, exactly as `./mockup.html` scopes it (`.badge{background:none;color:--sumi-3}` + `.cell.d0 .badge{background:--take;color:--paper}`). The ✓ stays take-stroked while peeking — a completed section reads as complete at a glance — with only the glow scoped to the active cell.

## Behaviour (canon §6a)

- Active centred + full contrast (take glow on labels where the surface lights it); neighbours peek via **scale + a quieter ink** (`--sumi-3`) — **never a group `opacity`**, which composites the label itself and took it to 2.25:1 light / 2.88:1 dark, under AA, on a cell whose whole content is that label (#3571); a child cannot opt out of its parent's opacity, so the de-emphasis must live in the token. **Flat, labels never tilt or distort** (§6a: rotation must never distort the text you read; the barrel is foreshortened by scale, not `rotateY`/`perspective`); wrap after last→first; **fixed vertical stripe separators** (px height, not %); snap ratchet one-at-a-time. **The ratchet reads as the ring ROTATING:** the whole track **translates** by one position (labels slide together, the new centre arriving from the edge — cf. эталон `./mockup.html` `.track{transition:transform}`), not a discrete per-label swap; direction (prev/next) carried by the slide.
- All cells same width — the active is **contrast, not size**.
- **Edges dissolve by tone, never by transparency (§6a-edge, #2975).** Both consumers pin the ring as a sticky **occluder** over scrolling content, so the band's background must stay opaque at every pixel — a `mask` fades the background along with the labels, and scrolling rows bleed through the band's sides (#2701 → #2959). But an opaque *flat* band ends in a hard straight edge, which is a stroke drawn in tone (§0.2). So the band background is an **opaque horizontal gradient**: `--paper` at both edges, `--paper-1` across the middle. The label overlay dissolves the peek cells into `--paper` too — into the tone the band edge is arriving at, not a flat band colour that would repaint the hard edge on top of the gradient. The **hairline** under the band lives here (not in the consumers, where it used to be declared twice) and fades at its own ends for the same reason.
- Locked peek: shows lock glyph, `aria-disabled`, non-navigable.
- **Dark theme only, the band lifts off the content under it:** `box-shadow: 0 6px 18px rgba(0, 0, 0, .22)`. The ring is a sticky occluder over a scrolling surface (§6a-edge above), and in dark the band and the paper behind it sit close enough in tone that the edge alone stops reading as *in front*; in light the gradient edge already carries it, so the shadow is dark-only, not a token that happens to differ. Recorded spec-first at #4206 (owner ruling) after stylelint found the rule had never once applied — it was written `:global(.t-dark) .fr`, dead twice over: `:global()` is a CSS-Modules construct Blazor copies through verbatim, and `.t-dark` is a class only these mockups use. The app's carrier is `[data-theme="dark"]`.

## Accessibility

`role="tablist"`; active `aria-selected="true"`; peeks are `tab`/buttons (or `aria-disabled` when locked). Keyboard ←/→ to ratchet.

## Composition

- **Composed by:** Стрічка (`/me/feed` shell — feed-group tabs, cell=Count), the settings editing-surface (§4a — category cells, ✓/lock), and the §4a create-form block-drum.
- **Composes:** stripe separators; cell glyphs (✓ / lock — route via `FlowIcon`).

## Migration (B1)

Replace `FlowFeedGroupBar` (cell → `RingCell{Count}`) and `SettingsCategoryDrum` (cell → `RingCell{Filled,Locked}`) with `FlowRing`. Keep the two enter-animation classes. Net: **2 components → 1**. Vertical `FlowFeed` (data-drum) and `Gallery` (photo scroll) are **not** folded — they share the §6a *visual*, not this ring's code (verified).

## Discrepancies / backlog

- **Resolved (#3992):** the merge DID lose one — the backlog line above asked whether "count-only vs lock/✓ peek states" both survived, and for ~a year nobody answered it. They had not: `Locked` was carried onto peeks correctly, while `Count` and `Filled` were rendered only inside the `.fr-active` block, so a peeking group never showed that it had items. The scoping was even documented as intentional in `FlowRingItem`'s own header comment ("a Count badge on the active cell") — a divergence written down as a decision instead of checked against §6a, this spec's "by data present" line, and the mockup, all three of which say per-cell. Fixed in `FlowRing.razor` (one shared decoration fragment used by the active cell and all four peek branches) with the active/peek split moved into `FlowRing.razor.css` as tone. Guarded by `FlowRingTests` peek-decoration cases. **A required field's honest-looking answer is not an answer** — «confirm X» sat unconfirmed precisely because it read as already done.
- Add an architecture/component test asserting the single ring primitive. (#1886)
- **The feed's `Count` carries no production data (#3995).** `FeedPage` builds every `FlowFeedTab` without one, so on the Стрічка ring the badge renders on NO cell — the only call sites passing a count are in `FlowFeedComponentsTests`. The path above (`Count` → `.fr-count`) is live, styled and test-covered against nothing, which is why #3992's fix is observable only on the settings ring's ✓. What the number should count is an open product question, not an omission to fill in.
- **Resolved (#2263):** the implementation had drifted from this spec's own "all cells same width" line — `.fr--settings` carried a 150px cell width vs the feed ring's 140px, and `SettingsShell` never gave its ring the feed ring's flush-under-header/sticky/symmetric-padding treatment (page-canon §5a). Both fixed: `FlowRing.razor.css` no longer has a per-variant cell width; `SettingsShell.razor.css` now has a `.ss ::deep .fr` rule matching `FeedPage.razor.css`'s `.me-shell ::deep .fr` (sticky, `top:0`, symmetric 5px padding, hairline border). Guarded by `SettingsRingFlushTests`.
