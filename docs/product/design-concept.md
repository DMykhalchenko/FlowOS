# FlowOS — Design Concept

Trace ID: TRC-DESIGN-CONCEPT-001
Related: #163, #164, #324, #327

---

## Design philosophy

FlowOS has two distinct brand layers that must never bleed into each other:

| Layer | Owned by | Character |
|-------|----------|-----------|
| **Platform** | FlowOS | Dark, focused, professional tool. The engine. |
| **Tenant** | Each teacher/studio | Their brand, their palette, their identity. |

The platform layer is what teachers and studio admins see when they log into FlowOS. The tenant layer is what their clients see. FlowOS should be invisible to end clients.

**Core tension resolved:** The platform must feel like a serious professional tool (Linear, Vercel, Anthropic Console energy) while the tenant surfaces must feel warm and human (because yoga, wellness, and movement are inherently personal). These are not contradictions — they are two surfaces that share a token system but express it differently.

---

## Platform visual language

### Character
Focused. Architectural. A tool you trust because it looks like it was built by people who care. Not cold — dark-warm. Not corporate — opinionated.

References: Linear's density and precision, Vercel's use of space, Anthropic's clarity of communication.

### Palette — Platform

```css
/* Backgrounds — dark green-tinted, not pure black */
--bg:          #0b0d0c;   /* page base */
--bg-1:        #101412;   /* elevated sections */
--bg-2:        #161c19;   /* cards, panels */
--bg-3:        #1c2420;   /* raised elements */

/* Surfaces */
--surface:     #1a221e;
--surface-1:   #212c27;
--surface-2:   #283530;

/* Borders */
--border:      rgba(255,255,255,.06);
--border-1:    rgba(255,255,255,.1);
--border-2:    rgba(255,255,255,.16);

/* Green — primary action, life in the system */
--green:       #3a8a6c;
--green-hi:    #4daa86;
--green-lo:    rgba(58,138,108,.1);
--green-glow:  rgba(58,138,108,.15);

/* Rose — the human, the teacher */
--rose:        #b87470;
--rose-hi:     #cc8e8a;
--rose-lo:     rgba(184,116,112,.1);

/* Amber — energy, momentum, warnings */
--amber:       #b8923c;
--amber-lo:    rgba(184,146,60,.1);

/* Text */
--text:        rgba(255,255,255,.88);
--text-2:      rgba(255,255,255,.45);
--text-3:      rgba(255,255,255,.2);
--text-4:      rgba(255,255,255,.08);
```

### Typography — Platform

```css
/* Sora — geometric, warm, precise */
--font: 'Sora', system-ui, sans-serif;

/* Lora — editorial serif for human moments */
--serif: 'Lora', Georgia, serif;
```

**Usage rules:**
- Sora for all UI, labels, navigation, body copy
- Lora italic only for hero headline accents and key emotional beats — never in admin UI
- Font weight: 300 (body), 400 (default), 500 (emphasis), 600 (headings), 700 (hero)
- Letter spacing: -0.04em (large headings), -0.02em (medium), -0.01em (body), 0 (labels)
- Never use Inter, Roboto, or system fonts as a deliberate choice — only as fallback

### Spacing & layout — Platform

Base unit: 4px. All spacing is multiples of 4.

```css
--sp-1: 4px;   --sp-2: 8px;   --sp-3: 12px;
--sp-4: 16px;  --sp-5: 20px;  --sp-6: 24px;
--sp-8: 32px;  --sp-10: 40px; --sp-12: 48px;
--sp-16: 64px;
```

**Density:** Platform admin surfaces use tight spacing (sp-3, sp-4 for padding). Public landing uses generous rhythm (sp-8, sp-10, sp-12). Never mix densities on the same surface.

### Motion — Platform

```css
/* All transitions */
--ease-out: cubic-bezier(0.16, 1, 0.3, 1);
--duration-fast: 150ms;
--duration-base: 200ms;
--duration-slow: 350ms;

/* Animate only: opacity, transform */
/* Never animate: width, height, top, left, background-color (in lists) */
```

Glow effects on primary actions use `box-shadow` with `--green-glow`. This is the only decorative animation allowed in the platform UI.

---

## Tenant visual language

### Character
Warm. Human. Professional without being corporate. The tenant layer should feel like it was designed specifically for the studio or teacher — because it adapts to their brand.

The base tenant palette (used when no custom colors are set) draws from the reference images: forest green + dusty rose + copper/amber. This combination was validated against the target audience (yoga/wellness) and communicates exactly the right qualities: organic, grounded, premium but not precious.

### Base tenant palette

```css
/* Forest green — the life force, primary action */
--t-forest:    #1e4d3b;
--t-forest-2:  #2d6a4f;
--t-forest-3:  #3d8a65;
--t-forest-pale: rgba(30,77,59,.08);

/* Dusty rose — the human, warmth, care */
--t-rose:      #c4837a;
--t-rose-2:    #d4968a;
--t-rose-pale: rgba(196,131,122,.1);

/* Copper/amber — energy, momentum, calls to action */
--t-copper:    #b07030;
--t-copper-2:  #c98444;
--t-copper-pale: rgba(176,112,48,.1);

/* Surfaces — warm, not stark white */
--t-cream:     #f6f2ec;   /* page base */
--t-warm:      #f0ebe2;   /* raised cards */
--t-warm-dark: #e4dfd6;   /* borders, dividers */

/* Text */
--t-ink:       #1a1a1a;
--t-ink-2:     #3a3530;
--t-ink-3:     #7a736a;
--t-ink-4:     #b0a898;
```

**Tenant color injection:** Each tenant sets `--color-tenant-primary` (required) and `--color-tenant-accent` (optional). These override `--t-forest` and `--t-copper` respectively. Tenant colors must pass WCAG AA contrast checks before activation. The rose is a platform-level warmth signal and is never overridden by tenant colors.

### Typography — Tenant

```css
/* Sora — same as platform for consistency */
--t-font: 'Sora', system-ui, sans-serif;

/* Lora — more present on tenant surfaces than platform */
--t-serif: 'Lora', Georgia, serif;
```

On tenant surfaces, Lora is used more liberally — section headings, class names, instructor names — because warmth and human character are the goal. Sora handles UI, navigation, and operational elements.

### Mobile-first principle

Tenant surfaces (public landing, client area, booking flow) are designed mobile-first. The typical client interaction is:
1. Click a link from Telegram or Instagram
2. See the teacher's page on mobile
3. Book a class in under 3 taps

Desktop is an enhancement, not the primary surface. Admin area is the exception — admins work on desktop.

**Mobile layout rules:**
- Bottom navigation for client area (5 items max)
- Sticky CTAs at viewport bottom
- Cards designed for thumb reach — primary actions bottom-right
- Horizontal scroll for class lists (not grid on mobile)
- safe-area-inset respected for notch devices

---

## Component philosophy

### Platform components (admin/teacher workspace)

Built on Radzen Blazor with FlowOS token overrides. See `docs/ui/design-system.md` for full component inventory.

Key behavioral rules:
- Every component exposes: loading, empty, error, forbidden, and success states
- No modals as primary workflow containers
- Destructive actions require explicit confirmation with resource name
- Segmented controls and radio groups over dropdowns wherever possible
- Monospace font for times, dates, IDs, and technical values

### Tenant components (public/client surfaces)

Custom Blazor components. No Radzen dependency on public or booking surfaces.

Key components:
- `HeroSection` — full-viewport branded hero with motion
- `ClassCard` — class preview with image, level, schedule
- `InstructorCard` — teacher profile with avatar, specialties
- `BookingCta` — sticky bottom booking call-to-action
- `MembershipCard` — visual membership status with progress bar
- `NextClassCard` — prominent upcoming booking summary

### Custom icon style

Geometric duotone: primary stroke in `--forest` or `--green`, accent fill element in `--copper` or `--rose`. 28×28 viewport, 1.4–1.6px stroke width. Icons pair with text labels — never icon alone for functional actions.

Platform icon size: 16–20px (toolbar), 20–24px (navigation).
Tenant icon size: 24–28px (cards), 16–18px (inline).

---

## Design surfaces reference

### Surface 1: FlowOS Platform Landing
- **URL:** `docs/ui/brand-assets/platform-landing.html`
- **Character:** Dark, architectural, open-source credibility
- **Audience:** Teachers and studio owners evaluating FlowOS
- **Key sections:** Hero with positioning, problem/insight, teacher brand demo, network model, build-in-public transparency section

### Surface 2: Tenant Landing (public website)
- **URL:** `docs/ui/brand-assets/tenant-mobile.html`
- **Character:** Warm, human, forest+rose+copper palette
- **Audience:** Clients discovering a teacher or studio
- **Key sections:** Hero, next available class, class list, instructors, pricing, CTA
- **Note:** Mobile-first layout, designed for phone viewport

### Surface 3: Client Area
- **URL:** `docs/ui/brand-assets/tenant-mobile.html` (second phone)
- **Character:** Operational warmth, dark platform base
- **Audience:** Logged-in clients managing their bookings
- **Key sections:** Greeting header with stats, next booking, membership status, upcoming schedule, notifications

---

## Logo Concept — Interlocking Rings

### Core idea

The logo depicts **interlocking rings** — evocative of chainmail or a chain link
structure. Not a literal chain (which reads as constraint) but a field of connected
rings where each is both independent and load-bearing.

### Symbolic layers

**Theory of Constraints reading:**
The weakest link does not invalidate the system — it identifies where attention is
needed most. The goal is not to remove weak links or reduce connections, but to
strengthen them. A ring that is reinforced becomes as reliable as any other.
This mirrors the platform's purpose: not to filter out imperfect actors, but to
give them a path to become stronger ones.

**Trust and Довіра reading:**
Each ring is an actor — a practitioner, a studio, a student. The connection between
rings is the shared act. A Довіра relationship requires contact: two rings can only
interlock if they have touched. No ring can connect to another at a distance.
This is constitutional invariant #2 in the logo itself.

**Positive-sum reading:**
In chainmail, adding a ring strengthens the whole fabric — it does not take capacity
from adjacent rings. Each new connection increases structural integrity.
This reflects the platform's flywheel: every genuine act adds to the aggregate trust.

### Visual direction

- **Form:** rings rendered with weight — not thin wireframe, not heavy solid.
  The gap between rings is as important as the rings themselves. Space = breath.
- **Arrangement:** not a straight chain (linear, hierarchical) but a cluster or
  fabric — suggesting a network, not a hierarchy.
- **Key visual tension:** rings are distinct objects that choose to interlock.
  Independence and connection coexist. No ring is fused to another.
- **Scale:** logo works at icon size (16px favicon) and large format alike.
  At small scale, 2–3 interlocked rings. At large scale, the fabric expands.

### What to avoid

- Literal chain metaphor (reads as bondage, obligation, constraint)
- Infinity symbol (overused, different meaning)
- Olympic rings (five rings, specific cultural weight)
- Gradients or complexity at icon scale — must be legible as monochrome

### Palette application

Platform palette applies: dark background, `--green` as the primary ring stroke,
`--rose` as an accent ring to suggest the human element within the structure.
At tenant layer, rings adapt to tenant palette.

### Open design question

Whether the logo includes letterform (wordmark integrated) or is purely symbolic
(standalone mark + separate wordmark) — to resolve in brand identity session.

---

## What this design deliberately avoids

- **Generic SaaS gradients** — purple/blue gradients on white, overused in the category
- **Lotus and namaste clichés** — visual language must suggest flow and professionalism, not spiritual tourism
- **Jewelry store luxury** — Cormorant Garamond + copper on cream reads as wedding invitations, not a working tool
- **Corporate coldness** — pure black, neutral grey, system fonts make it feel like HR software
- **Decorative complexity** — every element must earn its place through function

The target aesthetic: a professional tool built by people who genuinely understand movement culture. Serious enough for a studio to trust it with their business. Warm enough for a teacher to feel proud to show clients.

---

## References

- `docs/product/vision.md` — platform vision and positioning
- `docs/product/branding.md` — brand direction and tenant branding model
- `docs/ui/design-system.md` — full design token specification
- `docs/ui/component-catalog.md` — component inventory
- `docs/ui/brand-assets/` — interactive HTML reference mockups
