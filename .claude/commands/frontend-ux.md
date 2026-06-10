---
name: frontend-ux
description: UX discipline for all FlowOS UI work — placement rationale before code, mobile-first ergonomics, canon check, and a self-review checklist. Invoke before implementing any Blazor page, component, or style change.
---

# FlowOS Frontend UX Discipline

Use this skill for ANY task that creates or modifies `src/Web/**` UI: new pages, components, layout changes, restyling, form work. Not for pure backend tasks.

## Rule 0 — never start with markup

Placement and interaction are design decisions, not side effects of writing HTML. Produce the rationale FIRST (Step 1), then code. If you cannot justify a placement, check the docs or ask — do not guess.

---

## Step 1 — Design rationale (REQUIRED, before any code)

Write a short rationale block (5–12 lines, include in the PR description). It must answer:

1. **Who & where**: which persona uses this (Practitioner / Studio admin / Student — see personas doc) and on which device class. Students = iPhone/mobile first; admin = tablet/laptop, must not break mobile.
2. **Primary action**: the ONE thing the user most likely came to do on this view. It gets the single primary button. Everything else is secondary/ghost. Two primaries means the page is doing two jobs — split or demote.
3. **Placement logic**: for each major block, one line of WHY it sits where it sits. Name the principle explicitly:
   - *Hierarchy*: importance ↘ visual weight (size, position, contrast). Title → context → content → actions.
   - *Proximity / grouping*: related controls sit together; unrelated ones separated by space or hairline, not boxes-in-boxes.
   - *Reading flow*: F-pattern for dense/admin views, top-to-bottom single column for forms and mobile. Action buttons live at the end of the flow they conclude.
   - *Convention*: back-navigation top-left as ghost; page-level primary top-right or at flow end; destructive actions separated from primary.
   - *Proportion*: forms ≤ 640px; never stretch inputs/buttons to container width on desktop.
   - *Mobile ergonomics*: primary actions in the bottom third of the phone (thumb reach); top corners are hardest to reach — never put the primary action top-right on mobile.
4. **Interaction flow**: for each interactive element — what happens on activation, what feedback appears within 100ms, what state the user lands in, how they undo/go back. Name the states you will implement.
5. **What I'm NOT adding**: explicitly list tempting extras you are leaving out (washi restraint; no features beyond the task).

If the task is a small tweak (one control, copy change), compress to 2–3 lines — but it still exists.

---

## Step 2 — Canon check (before code)

- **Tokens/colors/type**: `docs/product/design-concept.md` (+ addendum).
- **Components & archetypes**: `docs/ui/ui-system-spec.md`. Reuse Flow* primitives; never restyle ad hoc or introduce a parallel pattern for something that already has one.
- **Forms/buttons/tables/sidebar**: `docs/ui/ui-forms-and-nav-fix-brief.md`. Forms ≤ 640px max-width; no full-width inputs/buttons on desktop.
- **Icons**: `docs/ui/icon-system-spec.md` — three optical tiers (Small/Medium/Large), currentColor fill. Do not introduce icons outside the set.
- **Loading/feedback**: `docs/ui/loading-and-progress-spec.md` — tiered by wait time; motion ONLY for transient loading/entrance. Skeletons match final layout dimensions (zero layout shift).
- **Terminology, message standards, a11y**: `docs/ui/design-system.md`.
- **Mobile ergonomics (iOS-derived)**: see the Mobile section below.
- If the needed pattern doesn't exist in docs/, STOP and flag it as an open design question in the PR instead of inventing silently.

---

## Step 3 — Implement

- Static by default (design-philosophy §4). No animation on persistent elements.
- All interactive elements get the full state set as you build them, not later: default / hover / focus-visible / active / disabled, plus loading where async.
- Every async region gets its loading treatment per spec (skeleton matching final layout — no layout shift; spinner only where appropriate; 150ms show-delay so fast responses never flash).
- Every list/table gets a real empty state (message + relevant action) and an error state with a retry sized to content.
- Timezone, currency (UAH display / kopecks storage), localization-ready strings per design-system.
- Touch targets ≥ 44×44 px (hit area, not glyph) for every interactive element; 48px for primary CTAs.

---

## Mobile-First / iOS Ergonomics Reference

Primary FlowOS users are on iPhone/iPad. Every student-facing view is mobile-first and adapted up, never the reverse. Admin views must still work on iPhone.

**Principle**: adopt Apple HIG metrics and behavioral conventions (sizes, reach zones, controls) because our primary users are on iPhone/iPad. Do NOT adopt iOS visual style — colors, type, and character stay washi.

### Touch & spacing metrics

- Touch targets: ≥ 44×44 px (HIG minimum), 48px for primary actions. Hit area, not glyph.
- Spacing grid: 8px base (4px half-step for tight pairs). Mobile side margins: 16px.
- List rows: ≥ 44px height, content vertically centered, chevron `›` for drill-in rows.
- Navigation bar zone: 44px content height.
- Bottom tab bar: 49px content height + `env(safe-area-inset-bottom)`. Icons at Medium tier (24px) + 10–11px label.

### Layout & reach (thumb zone)

- **Primary actions in the bottom third** of the phone screen (thumb reach): sticky bottom CTA on booking/checkout flows, bottom tab bar for student navigation.
- Top corners are the hardest to reach — never put the primary action top-right on mobile (that's a desktop convention).
- Destructive actions out of casual reach: never adjacent to the primary CTA in the thumb zone; require confirmation.
- One-column flow on phones. Forms stack; the ≤640px form max-width rule translates on mobile to full-width-minus-margins single column.
- Respect `env(safe-area-inset-*)` (notch, home indicator) on fixed headers/footers/FABs.

### Controls & behaviors

- **Native pickers on mobile**: `input type="date" / type="time"` render iOS's native wheels — use them on phones instead of custom JS calendars. Custom pickers only if they degrade gracefully to native on touch devices.
- **Sheets over dialogs**: on phones, modal flows present as bottom sheets (slide-up, drag-to-dismiss), not centered desktop dialogs. Centered dialogs acceptable on ≥ tablet.
- **Back behavior**: every drill-in has an explicit back control top-left; never rely on browser chrome alone in app-like flows.
- **No hover-only affordances**: hover does not exist on touch. Anything revealed on hover (row actions, tooltips) must have a touch-visible equivalent: visible icons, long-press, or an overflow `⋯` menu.
- **Tap feedback within 100ms**: active state tint; keep scroll at 60fps — no heavy shadows/blurs on scrolling content.
- **Text sizes**: body on mobile ≥ 16–17px (prevents iOS Safari auto-zoom on focused inputs < 16px). Captions ≥ 12px. Use rem-based sizing.

### iPad is not a stretched phone

- Phones: one-column + bottom-tab. iPad (≥ ~768px): sidebar + content layout (admin archetype); forms return to 640px max-width centered-in-panel rule.
- Touch targets stay ≥ 44px on iPad too.
- Test both orientations on iPad for admin views.

### What we explicitly do NOT copy from iOS

- SF Pro / system font — type stays Zen Kaku / Zen Old Mincho.
- iOS blue tints, translucency, frosted blurs — depth stays tone-steps + hairlines.
- SF Symbols glyphs — our own mono-line set; only optical sizing philosophy and tab-bar metrics carry over.
- Skeuomorphic switches/segmented controls — ours are washi-skinned.

---

## Step 4 — Self-review checklist (run BEFORE opening the PR)

Render and actually look (screenshot at 1440px and 390px, both themes), then verify each line. Quote the checklist in the PR with ✓/✗:

**Layout & hierarchy**
- [ ] One clear primary action; secondaries don't compete
- [ ] No full-width inputs/buttons on desktop; forms ≤ 640px
- [ ] Spacing rhythm consistent (label→input→help; field gaps even)
- [ ] Rationale block present in PR; deviations from docs/ flagged explicitly

**Interaction & states**
- [ ] Hover + focus-visible on EVERY interactive element; keyboard-only pass works (tab order follows visual order)
- [ ] Empty, loading, error states present and styled (no raw text statuses)
- [ ] Nothing animates except sanctioned transient loading/entrance
- [ ] Reused existing Flow* components; no parallel one-off patterns

**Accessibility & visual**
- [ ] AA contrast for text/labels/placeholders in BOTH themes
- [ ] Status conveyed by icon/text + color, never color alone
- [ ] No raw GUIDs / ISO datetimes / technical values exposed to users
- [ ] Icons from the icon system at the correct optical tier; no placeholders
- [ ] No kanji outside the logo; no element colors outside the mastery map
- [ ] Skeletons reserve exact final dimensions (zero layout shift)

**Mobile-first**
- [ ] Designed mobile-first: phone layout specified before desktop, not derived from it
- [ ] All touch targets ≥ 44px (hit area), primary CTA reachable in thumb zone
- [ ] Bottom tab bar / sticky CTA pads `env(safe-area-inset-bottom)`
- [ ] Native date/time inputs on touch devices (no desktop-style pickers on phone)
- [ ] Phone modals are bottom sheets; centered dialogs only ≥ tablet
- [ ] No hover-only affordance anywhere; touch equivalent exists
- [ ] Body text ≥ 16px on mobile (no iOS input auto-zoom), rem-based
- [ ] Verified at 390px (iPhone 14), 834px (iPad portrait), both themes

---

## Output contract

A UI PR contains: (1) the rationale block, (2) screenshots (2 widths × 2 themes), (3) the filled checklist, (4) any open design questions flagged explicitly. A UI change without these is incomplete regardless of whether the code works.
