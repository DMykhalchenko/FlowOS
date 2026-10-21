---
name: frontend-ux
description: UX discipline for all FlowOS UI work — placement rationale before code, mobile-first ergonomics, canon check, and a self-review checklist. Invoke before implementing any Blazor page, component, or style change.
---

# FlowOS Frontend UX Discipline

Use this skill for ANY task that creates or modifies `src/Web/**` UI: new pages, components, layout changes, restyling, form work. Not for pure backend tasks.

## Rule 0 — never start with markup

Placement and interaction are design decisions, not side effects of writing HTML. Produce the rationale FIRST (Step 1), then code. If you cannot justify a placement, check the references or ask — do not guess.

## The mental model — one OS shell, three archetypes

Before Step 1's rationale, answer a prior question: **what kind of surface is this?** FlowOS has one
shell (`page-canon.md` §1) that every authenticated screen lives inside — a thin top-bar (system
controls: role label, logout, language, gear, theme, bell — not section nav) around a content area,
with a floating nav-dock at the bottom holding exactly three keys: **Календар · Меню · Профіль**
(`page-canon.md` §1 — since #6368 «Меню» is not a destination: it raises the launcher sheet, the
app-launcher grid, over the current page, and «Актуальне»/Стрічка is an ordinary tile in it, **not**
a dock key; signing in, a facet switch and Host activation land on «Актуальне», `/me/feed`). Almost everything
you build is one of three archetypes, and naming which one answers most of your placement questions
before you ask them:

- **Feed** — a projection of domain events into Стрічка/Календар (`page-canon.md` §6, `component-canon.md`
  §6/§6a). Domain modules (CRM, Bookings, Payments, Memberships...) are *projection providers*, never
  standalone table screens. A feed is always one mobile-width column — it does not get an action-dock,
  and it does not get a nav-dock decision of its own (it lives inside the shell's existing dock).
  **It is a FLAT LIST, not a drum.** This line described "a scroll-driven drum with a centred «зараз»
  focus row" long after #2382 retired the drum for a flat list, which is worse than a stale doc: a
  mental model nobody goes to verify. Two consequences worth carrying, both measured (FlowOS#5938):
  the lit line rides each row's *view timeline*, so it marks **whatever is at the scrollport centre**
  and is not a «зараз» marker; and the `fd-depth` opacity ladder recedes rows by distance from that
  centre, which is drum geometry still being paid for in contrast (§6a-floor, #3572). Reconciling
  what the drum left behind is FlowOS#5940 — do not add to it.
- **Form** — a create/edit surface. ONE pattern for all of them (`component-canon.md` §4a): flat
  line-fields under a header, actions on a bottom action-dock (never a full-width button, never a
  bordered card). Event, client, membership, product, collaboration, hall creation — "the same
  pattern... no bespoke layout." If you're building a create/edit surface and reaching for anything
  else, stop and re-read §4a before you invent a new pattern.
- **Settings** — a ring of tabs with inline-saving line-rows (`page-canon.md` §5a), no dock at all
  (each row saves itself). Distinct from a form: nothing here is submitted as a batch.

**`/admin/*` is NO LONGER an exception** (owner ruling 2026-07-11, #2473 — `page-canon.md` §6). The old
carve-out this skill used to state — *admin/operational screens stay dedicated route screens, not
projected into the feed* — is **retired**: it licensed a second design language (a toolbar, a «Load»
button, a bespoke row, a per-row action button) for anyone doing operational work. The split is by
**ARCHETYPE, not audience**: a management **list** is a **feed cell** whoever is looking at it (the route
survives as a redirect), a create/edit surface stays a **form**, settings stay **settings**. The 13 admin
list routes are being folded one PR at a time. Do not build a new admin table screen. If a surface
genuinely would be misrepresented as a feed, §6 provides for that — state the reason in its spec rather
than reviving the exception.

Naming the archetype up front collapses most of Step 1's questions: a feed's primary action is
usually the row's own next-move, not a page-level button; a form's primary action is always the
dock's confirm key; settings has no page-level primary action at all, each row is self-contained.
If a surface doesn't cleanly fit one of the three, that's a signal to stop and check canon rather
than force it into the nearest shape.

**References** (authoritative, read before implementing):
- Tokens/palette/type: `.claude/skills/frontend-ux/references/washi-tokens.md`
- Brand mark: `.claude/skills/frontend-ux/references/brand-mark.md`
- Icon system: `.claude/skills/frontend-ux/references/icon-system.md`
- Components + Radzen mapping + State Contract: `.claude/skills/frontend-ux/references/components.md`
- Layout ergonomics + device matrix + touch targets: `.claude/skills/frontend-ux/references/layout-ergonomics.md`
- Page archetypes + canonical element sets + defect index: `.claude/skills/frontend-ux/references/archetypes.md`

- Testing tiers + device matrix + assertion families: `.claude/skills/frontend-ux/references/testing.md`

---

## Step 1 — Design rationale (REQUIRED, before any code)

Write a short rationale block (5–12 lines, include in the PR description). It must answer:

1. **Who & where**: which persona uses this (Practitioner / Studio admin / Student) and on which device class. Students = iPhone/mobile first; admin = tablet/laptop, must not break mobile.
2. **Primary action**: the ONE thing the user most likely came to do on this view. It gets the single primary button. Everything else is secondary/ghost.
3. **Placement logic**: for each major block, one line of WHY it sits where it sits. Name the principle:
   - *Hierarchy*: importance ↘ visual weight. Title → context → content → actions.
   - *Proximity*: related controls together; unrelated separated by space or hairline.
   - *Reading flow*: F-pattern (dense/admin), single column (forms/mobile). Buttons at end of the flow they conclude.
   - *Convention*: back-nav top-left ghost; page primary top-right or flow end; destructive separated.
   - *Proportion*: forms ≤ 640px; no full-width inputs/buttons on desktop.
   - *Mobile*: primary in bottom third (thumb reach); top corners = hardest — never primary top-right on mobile.
4. **Interaction flow**: for each interactive element — activation, feedback within 100ms, landing state, undo/back. Name the states you will implement.
5. **What I'm NOT adding**: explicitly list tempting extras you are leaving out.

If the task is a small tweak (one control, copy change), compress to 2–3 lines — but it still exists.

---

## Step 2 — Canon check (before code, EVERY touch)

**First — find the approved board for THIS surface** (per-touch, not once per session; this is the AGENTS.md hard gate; owner ruling 2026-10-21). The visual source is ONE: the approved board in `docs/ui/redesign/canvas/`. Resolve the route or component through **`docs/ui/redesign/board-index.md`** → board (phone / `Desk*` / states) → the D-decisions that refine it. Open the board and the spec, and implement what the board shows. `docs/ui/**/mockup.html` is not a source where the index names a board.

- **You do not draw or guess.** No new `mockup.html`, spec pictures or glyphs; no layout, spacing, colour, state or text that is not on the board. Only the invisible is yours: domain, data, tests, slicing, order, technique.
- **No board, or the board does not cover this state → STOP at that place.** One line to the team chat: `нет доски: <screen/component> · <state> · <where in code>`. Take another slice. The owner has the board drawn; you put it into `canvas/` and implement it.
- A picker, date or time field is a **template with its own board** (`FlowSelect` → `SelectPhone` / `SelectDesk` / `PickerRules`; date and time → `DatePhone` / `TimePhone` / `DateTimeDesk`) — find it in the index, never draw a variant.
- The PR carries a `Board:` line with the board file, and 390 and 1440 px screenshots beside the board, same states.
- `flowos canon <component|route>` still prints the old paths until flowos-ops resolves through the index — go by the index.

Then load the reference material above. Key rules:

- Use existing Flow* components; never restyle ad hoc or invent a parallel pattern.
- Forms ≤ 640px max-width; no full-width inputs or buttons on desktop.
- Icons: three optical tiers (Small/Medium/Large) from the icon set — no placeholders, no tiers mismatched to render size.
- Loading/feedback: tiered by wait time; motion ONLY for transient loading/entrance; skeletons match final layout dimensions (zero layout shift).
- If the needed pattern doesn't exist in references, STOP and flag it as an open design question in the PR instead of inventing silently.

---

## Step 3 — Implement

- Static by default. No animation on persistent elements.
- All interactive elements get the full state set as you build: default / hover / focus-visible / active / disabled, plus loading where async.
- Every async region: skeleton matching final layout (150ms show-delay — fast responses never flash).
- Every list/table: real empty state (message + relevant action) and error state with retry.
- Timezone, currency (UAH display / kopecks storage), localization-ready strings.
- Touch targets ≥ 44 × 44 px (hit area, not glyph); 48px for primary CTAs.
- Mobile specifics (see layout-ergonomics.md): native date/time pickers on touch; sheets not dialogs on phone; back control top-left; no hover-only affordances; body ≥ 16px.

---

## Step 4 — Self-review checklist (run BEFORE opening the PR)

Render and actually look (screenshot at 1440px and 390px, both themes), then verify each line. Quote the checklist in the PR with ✓/✗:

> **How to take screenshots**: load the `/verify` skill — it has the raw-CDP `cdpshot.js` script, dev server startup command, and login credentials. Neither the Chrome DevTools MCP (no network access) nor Playwright (bundled `playwright-core` can't launch this host's Chromium) work here — `cdpshot.js` is the only working method.

**Layout & hierarchy**
- [ ] One clear primary action; secondaries don't compete
- [ ] No full-width inputs/buttons on desktop; forms ≤ 640px
- [ ] Spacing rhythm consistent (label→input→help; field gaps even)
- [ ] Rationale block present in PR; deviations from references flagged explicitly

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
