# FlowOS — Page Archetypes & Responsive System (Washi)

Trace ID: TRC-UI-SYSTEM-001
Related: TRC-DESIGN-CONCEPT-001, TRC-UI-BLUEPRINT-001, #320, #324
Status: Active — page archetype + responsive reference for UI tasks

> **Scope narrowed.** This doc now owns **page archetypes, responsive rules, theme switching, and decorative elements**. Moved out:
> - **Tokens** (spacing/radii/type/surface) → [`design-tokens.md`](design-tokens.md). *(The old `--sp-*` spacing names were a bug; the source of truth uses `--space-*`.)*
> - **Icons** → [`icon-system-spec.md`](icon-system-spec.md).
> - **Component values** (FlowButton/Badge/Card/Form/Nav states) → [`component-canon.md`](component-canon.md).

---

## Purpose

The applied build system for FlowOS UI: the concrete **archetypes** every page is assembled from, so each task references a system instead of inventing one. `docs/product/design-concept.md` defines the *why* and the palette; `design-tokens.md` defines the token values; this doc defines the page-level *how*.

---

## Decorative system elements

- **Brush divider**: `height 1px; background: linear-gradient(90deg, transparent, --line-1 20%, --line-1 80%, transparent)`.
- **Section label tick**: `::before` 13–14px × 2px bar in `--take` before the serif uppercase label.
- **Hero sun-disc**: radial `--take-lo` glow behind avatars (woodblock motif).
- **Washi grain**: SVG fractal-noise overlay on every surface (see design-concept §Texture). Light multiply 0.5, dark overlay 0.35, mobile baseFrequency ~0.75.
- **Logo seal**: 忍 in Mincho on `--take` rounded square, inner carved edge.

> Surface depth = warm tone steps + 1px hairline, **never drop shadows** (`component-canon.md` §0). Glow (`box-shadow` with `--take-glow`) is allowed ONLY on the primary CTA.

---

## Page archetypes

Pages are instances of one of these. A task says "build X as archetype Y".

### Tenant-Mobile (student-first)

Primary for: practitioner public page, booking flow, client area.
Designed from 375px up; desktop is enhancement.

```
[notch-aware top bar: brand seal + share]   (~42px top pad)
[hero: avatar, name(serif), disciplines, tier badge]
[brush divider]
[section: vertical card list]
[spacer]
[STICKY bottom CTA — full-width, height-bounded, glow, safe-area]
( + FlowMobileNav if logged-in client area )
```

Rules: touch targets ≥44px hit area, sticky primary action, vertical stacking, horizontal scroll only for peripheral lists, grain baseFrequency 0.75.

### Tenant-Desktop

Primary for: practitioner public page (web), booking (web).
Two-column where useful (profile sticky left + content right). Same tokens, relaxed spacing (`--space-8`+). CTA returns to bounded width, not full-bleed.

### Admin (practitioner / studio)

Primary for: gamification, content hub, schedule, clients, payments.
Designed from tablet/desktop; must not break on mobile (sidebar collapses to drawer or bottom-nav < md).

```
[sidebar: paper-deep, brand seal, nav, workspace footer]
[main:
   [topbar: page title(serif) + tabs/segmented + primary action]
   [content: board/list (flex 1) + optional right rail (metrics/actions)]
]
```

Rules: dense spacing, FlowDataGrid for lists, right rail for metrics + grant/action panels, no modals as primary workflow (dedicated pages/panels instead).

### Public-Marketing (platform landing)

FlowOS's own landing. Dark-first washi (sumi night), Mincho hero headlines, generous rhythm, build-in-public honesty section. Separate from tenant surfaces.

### Personal list page (authenticated, inside the shell)

A dated, read-only list addressed to the signed-in person that is **not** a projection of their own domain events, so it has no Стрічка cell to live in (`page-canon.md` §6 keeps domain-data lists in the feed). One column, `MainLayout`, content max-width 560px, flat divided rows grouped under a date heading, at most one filter control, no dock. Instances: [`/me/notifications`](pages/me/notifications/spec.md) (the bell inbox) and [`/me/whats-new`](pages/me/whats-new/spec.md) (the release changelog, #6974). A page declares this archetype in its spec and justifies, in one paragraph, why it is not a feed cell.

---

## Responsive rules

| Breakpoint | Behaviour |
|------------|-----------|
| `< sm` (375–639) | Single column. Sidebar → bottom nav / drawer. Sticky CTA. Stacked meta. |
| `sm–md` (640–1023) | Single column wider; tenant cards roomier; admin sidebar may persist on tablet. |
| `≥ md` (1024+) | Two-column tenant; full admin sidebar + main + rail. |

Universal:
- Touch target ≥ 44px hit area (visual ≥ 38px + padding).
- `padding-bottom: max(16px, env(safe-area-inset-bottom))` on sticky bars.
- Avatar/image lazy-load with explicit dimensions (no layout shift).
- `prefers-reduced-motion`: no entrance animation on cards/hero; grain is static.
- Tenant primary may override `--take`; must pass WCAG AA on paper (light) and sumi (dark); `--ouchre` never overridden.

> The layout law (narrow = bottom sheet / wide = master-detail) is owned by `page-canon.md`; mobile drawer details in `contracts/mobile-navigation.md`.

---

## Theme switching

```
[data-theme="light"]  → washi light token set
[data-theme="dark"]   → sumi dark token set
```

Both sets defined in `design-tokens.md`. Default follows `prefers-color-scheme`; user override persists. Text in dark is warm paper-tone, never pure white. Seal 忍 keeps `--ink-on-take` text on `--take` in both themes.

---

## How tasks reference this

A UI task should state: target page, archetype (above), and any components (`component-canon.md`) it needs that don't yet exist. Example:

> "Build Practitioner Public Page as **Tenant-Mobile archetype**. Reuse ClassCard, sticky FlowButton primary. New: discipline-tag chip. Both themes."

The implementer reads this + the page spec (`pages/<route>/spec.md`) + its mockup. The mockup shows intent; this doc defines the archetype; the page spec defines behaviour and states.

---

## References

- `docs/product/design-concept.md` — palette, typography, logo, texture (washi)
- [`design-tokens.md`](design-tokens.md) — token names and values
- [`component-canon.md`](component-canon.md) — component display rules and state contract
- `docs/ui/pages/<route>/mockup.html` & `docs/ui/components/<Name>/mockup.html` — washi reference mockups (colocated per route/component)
- `practitioner-public-page-spec.md` — first page spec using this system
- `docs/product/trust-economy.md` — tier/Довіра signal rules (§7 privacy)
