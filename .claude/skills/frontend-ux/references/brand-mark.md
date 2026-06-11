# Brand Mark — Current Truth

Source: brand-mark-wordmark-and-spinner-addendum-002.md (TRC-BRAND-WORDMARK-001-A002)
Status: SETTLED (concept). Geometry = Claude Code render-loop, sighted.

---

## The logo is the word "flow" — text only

**Exactly:** the word `flow`, drawn as a monoline brush letterform. Nothing else.

- **No kanji** — no 忍, no 和, no decorative characters anywhere in logo, UI, or marketing.
- **No badge, seal, or emblem** — text only, no surrounding shape.
- **No "OS" in the mark** — the mark is `flow`, not `flowOS`. Product name in prose stays FlowOS.
- **No figure** — no dragon, no creature, no S-curve figure. Dragon's *grace* lives in the stroke's movement, never as a depiction.

## Letterform

- **One continuous monoline** — washi brush character: stroke varies in width/tone along its length (thick→thin, dry/かすれ terminals). Material life from the brush, NOT from shadows, glow, or gradients.
- **Accent on the "o"** — the `o` is drawn as a fluid loop (the expressive letter). Single `o`, not doubled.
- **Typography:** drawn in washi spirit — NOT the blue retro sans of any reference image. Take the technique (monoline, flowing `o`), not those letterforms.

## Colour and states

- **Colour:** `--take` (bamboo green) ink, themed for light/dark.
- **Static by default.** MAY draw-on once at first load on the landing hero only (transient stroke-dashoffset animation). Respects `prefers-reduced-motion` (appears already-drawn, no animation).
- **Header/sidebar:** static always.
- **Legibility:** down to ~24px. Provide a small-size variant if the fluid `o` hurts legibility at small sizes (optical sizing — same idea as icon tiers).

## What is OPEN (do not assert as decided)

- **Spinner / loading indicator:** NOT decided. `loading-and-progress-spec.md` holds the ensō arc as one idea; no brand spinner has been approved. Do not implement or describe a spinner choice.
- How "OS" / "FlowOS" is set in running text vs. the logo — open; the *logo* is `flow`, prose is FlowOS.

## Void (do not reproduce these)

The following were considered and explicitly rejected — do not include them in any implementation or document:

- Standing 忍 as logo (earlier design, fully superseded)
- 忍-spinner (superseded)
- Ensō-as-brand-spinner (addendum-001, superseded by addendum-002)
- Dragon figure or S-curve creature
- Badge/emblem/circle-mark
- "OS" in the logo mark

## Implementation note

The `FlowOSSeal` component (`src/Web/.../Shared/FlowOSSeal.razor`) is the **old 忍 seal** used in the admin shell — it predates this decision and was built as issue #602. It is NOT the new brand mark; it is a legacy component still in use for the admin UI. The new "flow" wordmark is a separate build task (#932 area). Do not confuse the two.
