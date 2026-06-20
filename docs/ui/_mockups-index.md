# FlowOS — UI Mockups Index (shell & feed package)

Trace ID: TRC-UI-NORMALIZE-001 (shell/feed addendum)

Interactive HTML mockups for the OS-like shell + feed surface. Open in a browser. Design mockups,
owner-reviewed, not implementation. All use the washi tokens.

## Canonical product docs (by Trace ID)
- `../product/shell-os-navigation-feed-path.md` — TRC-SHELL-001 (canonical shell)
- `../product/feed-component-vocabulary.md` — TRC-FEED-VOCAB-001 (feed/feed-item/stack + composition law)
- `../product/feed-projection-and-forward-navigation.md` — TRC-FEED-PROJECTION-001
- `../product/avatar-ouroboros-ring.md` — TRC-AVATAR-OUROBOROS-001
- `../product/calendar-grid-of-feed-stacks.md` — TRC-CALENDAR-001
- `../product/icon-adapter-solar-registry.md` — TRC-ICON-ADAPTER-001
- `../product/information-architecture-and-navigation.md` — TRC-IA-NAV-001
- `../product/trust-mutability-three-contributions.md` — TRC-TRUST-3CONTRIB-001
- `../product/verification-scenarios-and-quality-matrix.md` — TRC-VERIFY-SCENARIOS-001
- `icon-registry.solar.reference.json` — embed-ready Solar icon payload (TRC-ICON-ADAPTER-001)

## Mockups

| File | Screen | Status |
|---|---|---|
| `_mockup-13-generic-feed-card.html` | Feed-item card (one frame, fill per type; gradient −20% accent, NOT a left bar). Stack = iOS-notification model (active top + spine-steps below; tap a spine to displace). Path-header decorative; TOWARD link. | FINAL direction |
| `_mockup-14-avatar-ouroboros.html` | Avatar = ouroboros ring. Tapered open ring of discipline-light, first letter inside, gap ends continue the glyph. Growth (novice→master); degradation (64/48/30 → dominant colour). | FINAL direction (geometry pending; interim = plain circle) |
| `_mockup-15-calendar.html` | Calendar = month projection. Grid of dates, cells show type-spines (desktop bars / mobile dots). Date → mini-menu (squircle icons + text + count) → launch typed feed. Layout law (narrow=sheet, wide=master-detail). Top-bar + nav-dock. | FINAL direction |
| `_mockup-16-dock-edge.html` | Window-edge study: content fades into the background at the dock level. FADE vs BLUR compared; **FADE chosen**. | FINAL (fade chosen) |
| `_mockup-17-shell-final.html` | Shell: top-bar (facet · context · bell · gear) + content + floating nav-dock. Button form identical on all devices (vertical); only dock width adapts. FADE under dock. Shows 4 buttons — **dock is now 3** (Стрічка·Календар·Профіль) per TRC-SHELL-001; spec text wins. | FINAL (dock revised to 3 in doc) |
| `_mockup-18-feed-path-detail.html` | Home = feed-path: week projection, focus on nearest ("наступний крок"), Тиждень/Місяць toggle, "+ Подія". Master fixed ~400px (no stretch); detail elastic = focused event (default nearest). Click card → focus + detail follow. Circle avatar, dock-3, active-feed in top-bar. | FINAL |
| `_mockup-19-card-grid-accent.html` | Feed-item COMPOSITION LAW: accent = tuning-fork (tallest, sets row height; everything `calc()`-derived from `--accent`). Person accent = circle (later ouroboros), type accent = squircle. Rectangle splits left 2/3 + right 1/3; role-stripes Контекст·Суть·Подробиці (right reorderable). Same frame, different content. Accent-size slider shows proportional rescale. | FINAL direction |

## Phase status
- UI shell/feed package: design DONE. Analysis+planning prompt:
  `../ai/prompts/ui-shell-feed-analysis-planning.md` (TRC-AI-PROMPT-UISHELL-001).
- Verification (after implementation): two prompts —
  `../ai/prompts/demo-environment-bogus-seed.md` (TRC-AI-PROMPT-DEMOSEED-001) then
  `../ai/prompts/verification-walkthrough-quality-matrix.md` (TRC-AI-PROMPT-VERIFY-001).

## Notes
- Person accent = circle/ouroboros; feed-type accent = squircle. Keep distinct on every device.
- Icons = Solar (MIT) via the embedded adapter (TRC-ICON-ADAPTER-001); inline SVG, offline-safe.
- CSS gradients: use `rgba(var(--el-rgb), α)` fixed-position stops (color-mix+calc in a stop renders blank).
