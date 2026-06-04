# Brand Assets — Interactive Reference Mockups

Trace ID: TRC-DESIGN-CONCEPT-001
Related: #163, #164, #324

---

## Purpose

This folder contains interactive HTML mockups that serve as visual reference for FlowOS design implementation. These are **reference artifacts**, not production code.

Designers and developers use these to understand:
- Visual language, palette, and typography decisions
- Layout and component composition
- Mobile-first patterns for tenant surfaces
- The distinction between platform and tenant brand layers

---

## Files

| File | Surface | Viewport | Notes |
|------|---------|----------|-------|
| `platform-landing.html` | FlowOS platform landing | Desktop-first | Full page: hero, positioning, teacher brand demo, network model, build-in-public section, footer |
| `tenant-mobile.html` | Tenant landing + client area | Mobile (375px phone frame) | Two phone frames: public landing and logged-in client area |

---

## How to use

Open any HTML file directly in a browser. No build step required.

```bash
# macOS / Linux
open docs/ui/brand-assets/platform-landing.html

# Windows
start docs/ui/brand-assets/platform-landing.html
```

---

## Design decisions documented here

### Platform landing
- Dark green-tinted background (#0b0d0c) — not pure black
- Sora + Lora type pair — Sora for UI, Lora italic for emotional headline accents
- "Build in public" section — honest about being early stage (1 contributor, v0.1)
- No fake social proof — shows roadmap progress instead
- GitHub CTA is co-equal with "Start free" — signals open-source-first

### Tenant mobile
- Forest green (#1e4d3b) + dusty rose (#c4837a) + copper (#b07030) palette
- Derived from reference: green/pink/copper interior photography
- Warm cream (#f6f2ec) surface — not stark white
- Bottom navigation for client area — mobile-first
- Hero uses dark forest green panel on left, warm cream on right
- "Next available class" card always above the fold on mobile
- Pricing in vertical stack — easier thumb scrolling than horizontal

### What was rejected and why
- Cormorant Garamond — too jewelry/wedding, not professional-tool
- Pure Inter — too generic, no character
- Purple gradients — overused in wellness SaaS category
- Lotus/namaste imagery — visual cliché for the audience
- Card grids on mobile — replaced with horizontal scroll lists

---

## Relationship to production code

These mockups inform:
- `docs/ui/design-system.md` — token values and naming
- `docs/ui/component-catalog.md` — component inventory
- `docs/product/design-concept.md` — design philosophy and rationale

When implementing a new UI surface, open the relevant mockup alongside the component spec. The mockup shows intent; the spec defines constraints.

---

## Update policy

Mockups are updated when a design direction changes significantly — not for every iteration. Minor component changes are reflected in `design-system.md` and `component-catalog.md` directly. Major repositioning or new surface concepts get a new or updated mockup file.
