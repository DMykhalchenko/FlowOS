# UI lightness — seams, not paleness (tonal zone-joins)

Trace ID: TRC-UI-LIGHTNESS-001
Status: PRINCIPLE (owner 2026-06-21). A cross-cutting visual law for the whole UI, derived from the
washi-v2 exploration + a VS Code reference. Referenced by TRC-AVATAR-OUROBOROS-001 (aura glow),
TRC-SHELL-001 (shell zones), TRC-FEED-VOCAB-001 (feed item). Reference mockups:
`docs/ui/seamless-zones.html`, `docs/ui/avatar-aura-final.html`.

---

## The observation

The owner liked the **lightness** of the earlier washi mockups but found them "прозрачновато" —
they bought lightness by making the ELEMENTS pale (contour at .10 opacity, half-tone text), which
floated and became illegible on a weak screen. A VS Code screenshot (light + dark) showed the
correct mechanism: the editor panels look light **because there are no divider lines or shadows
between zones** — the sidebar, editor, and bottom panel are distinguished ONLY by a slight shift of
the zone's background tone. The join reads as a **change of plane, not a drawn edge**. The elements
inside each zone stay full-contrast and legible.

**Conclusion:** lightness lives in the SEAMS, not in the paleness of content. Remove borders and
shadows between zones; let a tonal step do the separating; keep the content crisp.

## The law

1. **Zones are separated by tone, not by line.** Adjacent regions (top-bar / rail / detail /
   bottom-panel; or card-zone / page) differ by a small background-tone shift. No divider line, no
   frame, no drop-shadow between zones. The boundary is a change of plane.
2. **One outer frame at most.** The device/app may have a single outer edge; internal structure has
   no internal borders. (VS Code: the window has an edge; the panels inside do not.)
3. **The only permitted line is a focus underline.** An active tab / active filter may use one thin
   underline (the editor's active-tab tell). That is the exception, deliberately rare.
4. **Edges/auras via tone too.** Curved "edges" (avatar disc, aura rings, fade-under-dock) are tonal
   plateaus / gradients, never strokes. (See the avatar aura: concentric tonal plateaus, no `stroke`.)
5. **Depth via transparency, not shadow.** Popovers/floating layers use translucency / tonal lift,
   not box-shadow. (Already decided for the shell; restated here.)

## The contrast floor (the answer to "прозрачновато")

Lightness is NOT uniform paleness. Contrast is **layered by the element's role**, and each layer has a
minimum it must not drop below — especially on a weak Android screen in poor light:

| Layer | Contrast | Examples |
|---|---|---|
| Decoration / optional | near-invisible, may dissolve fully | watermark, outermost aura plateau, grain |
| Structure (zone joins, dividers) | quiet tonal step — present but soft | sidebar↔editor tone shift, aura inner plateaus |
| Content & actions | FULL contrast, never sacrificed | text, names, times, buttons, the focused item |

So: push lightness to the limit in the seams and the decoration; never below the legibility threshold
in content/actions. If a tonal step disappears on a real device, **deepen the tone** — do not add a
line. Lightness comes from removing borders, not from bleeding the content pale.

## Why this resolves the earlier failure

washi v2 tried to get lightness by lowering element opacity → floating, illegible. VS Code shows
lightness belongs in the absence of seams, so elements can stay at full contrast and still feel light.
The "прозрачновато" complaint was the contrast floor being breached in the CONTENT layer; the fix is to
move the lightness into the STRUCTURE layer (tonal joins) and keep content opaque.

## Applies to (and reconciles with)

- **Shell (TRC-SHELL-001):** top-bar / content / dock as tonal zones; fade (not blur) under the dock;
  no lines between the three OS-like layers. The seamless-zones mockup is the reference.
- **Feed item (TRC-FEED-VOCAB-001):** no border around the card; only a bottom divider between items
  (and even that may shorten/curve per the barrel treatment). Focus = tonal shift + aura, not a frame.
- **Avatar aura (TRC-AVATAR-OUROBOROS-001):** disc = tone-only edge (no border); aura = concentric
  tonal plateaus (no stroke). Canonical aura render; closes the old mask+blur bug.

## CODE / IMPLEMENTATION FLAGS

1. Express zone separation with background-color tokens (a small ladder: `--zone-bar` lighter,
   `--zone-rail` deeper, `--paper` base, `--zone-sunk` between, `--sel` a further step). No `border` /
   `box-shadow` between zones.
2. Active state = `--sel` tone shift (rows) or a single thin underline (tabs). Never a frame.
3. Curved tonal edges via `radial-gradient` rgba stops (avatar/aura) or `linear-gradient` mask-to-tone
   (fade-under-dock). Never `stroke`/`border` for these.
4. Provide light AND dark token ladders; the law is the same in both (the tonal step direction flips).
5. Enforce the contrast floor on content/actions; let decoration dissolve. Test on a weak Android
   screen; if a structural tonal step vanishes, deepen the tone — don't add a line.
6. `prefers-reduced-motion` / `prefers-contrast`: under high-contrast, structural tonal steps may be
   deepened (still no lines); under reduced-motion, animated tonal effects (ripple aura) go static.
