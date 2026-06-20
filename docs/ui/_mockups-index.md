# FlowOS — UI Mockups Index

Trace ID: TRC-UI-NORMALIZE-001 (see `ui-normalization-and-feed-plan.md` for the plan)

Interactive HTML mockups on the washi design system. Open in a browser. These are
**design mockups**, not implementation — owner-reviewed before any code.

All use the washi tokens from `app.css :root`. Shared patterns:
- **Capsule selector** (EN/UK segmented control, from `FlowLanguageSwitcher.razor.css`):
  shared border, butted segments, active = filled `--sumi`/`--paper`. Reused for
  day-picker, nav-island, facet-switcher, settings tabs, status control, attendance mark,
  future/past feed toggle.
- **Status control** on the feed card = that same EN/UK capsule. Active = completed
  status (booking filled dark, payment filled green); inactive = dimmed.
- **Diodes** (capacity, day-dots, indicators) = emitting LED-like, minimal glow.
- **Light language** (trust/mastery) = discipline colour expressed as light: card gradient
  fill (event light), orb-from-fog (light source: dense core → fade → dissolve, no edge),
  aura (base + temporary bonus). NO numbers, NO negative signals. rgba-stop gradients only
  (never color-mix+calc in stop positions — that renders blank).
- **Person-card row** (shared people-listing language) = avatar · discipline-dot · studio ·
  EstablishedAt date · chevron→profile. Used in profile "Мої учителі"; reuse wherever people
  are listed.
- **Context header** (operational screens) = slot context card at top (which slot, where,
  occupancy), then the list below. Used by booking + attendance.
- **Floating layer via transparency** = depth/popovers via CSS `backdrop-filter`, not
  Blazor server round-trips.

## Shell & feed package (latest — the OS-like direction)

The most recent and now-canonical UI direction. See product docs by Trace ID:
`../product/shell-os-navigation-feed-path.md` (TRC-SHELL-001, canonical),
`../product/feed-component-vocabulary.md` (TRC-FEED-VOCAB-001),
`../product/feed-projection-and-forward-navigation.md` (TRC-FEED-PROJECTION-001),
`../product/avatar-ouroboros-ring.md` (TRC-AVATAR-OUROBOROS-001),
`../product/calendar-grid-of-feed-stacks.md` (TRC-CALENDAR-001),
`../product/icon-adapter-solar-registry.md` (TRC-ICON-ADAPTER-001),
`../product/information-architecture-and-navigation.md` (TRC-IA-NAV-001),
`../product/trust-mutability-three-contributions.md` (TRC-TRUST-3CONTRIB-001),
`../product/verification-scenarios-and-quality-matrix.md` (TRC-VERIFY-SCENARIOS-001),
`icon-registry.solar.reference.json` (embed-ready Solar payload).

| File | Screen | Status |
|---|---|---|
| `_mockup-13-generic-feed-card.html` | Generic feed-item card (one frame, different fill per feed — event/CRM/payment, tables→cards). Accent = discipline gradient −20% (rgba fixed-stop), NOT a left bar. **Stack** = iOS-notification model: active feed on top + spine-steps below, tap a spine to displace. Path-header decorative; TOWARD link ("рух до"). | FINAL direction |
| `_mockup-14-avatar-ouroboros.html` | Avatar = ouroboros ring (TRC-AVATAR-OUROBOROS-001). Tapered open ring of discipline-light, first letter inside, gap ends continue the glyph (ligature). Growth (novice→master = arc lengthens, gap shrinks); size degradation (64/48/30 → dominant colour). Replaces the gradient-cube avatar. | FINAL direction (geometry pending; interim = plain circle) |
| `_mockup-15-calendar.html` | Calendar = month projection of the feed. Grid of dates, cells show symbolic count = feed TYPES (spines desktop / dots mobile). Date → **mini-menu** (squircle icons + text + count) → **launch** typed feed (separate step). Layout law: narrow=bottom-sheet, wide=master-detail. Top-bar + nav-dock present. | FINAL direction |
| `_mockup-16-dock-edge.html` | Window-edge study: content **fades** into the background at the dock level (FADE vs BLUR compared; **FADE chosen** — cheap, clean, weak-Android safe). | FINAL (fade chosen) |
| `_mockup-17-shell-final.html` | Shell: top-bar (facet · context · bell · gear) + content + floating nav-dock. Dock button form IDENTICAL on all devices (vertical icon-over-label); only dock WIDTH adapts (mobile = card width; desktop = proportional). FADE under dock. Shows 4 buttons — **dock is now 3** (Стрічка·Календар·Профіль) per TRC-SHELL-001; spec text wins. | FINAL (dock revised to 3) |
| `_mockup-18-feed-path-detail.html` | Home = feed-path: week projection, focus on nearest event ("наступний крок"), Тиждень/Місяць toggle, "+ Подія". Master (feed) fixed ~400px, does NOT stretch; detail elastic = the focused event (default nearest), not a separate digest. Click a card → focus + detail follow. | FINAL |
| `_mockup-19-card-grid-accent.html` | Feed-item COMPOSITION LAW: accent = tuning-fork (tallest object, sets row height; everything `calc()`-derived from `--accent`). Person accent = circle (later ouroboros), type accent = squircle. Rectangle splits left 2/3 + right 1/3; role-stripes Контекст·Суть·Подробиці (right reorderable). Same frame, different content (event/CRM/payment). Accent-size slider shows proportional rescale. | FINAL direction |

## Current mockups (numbered by user flow)

| File | Screen | Status |
|---|---|---|
| `_mockup-00-landing.html` | Landing (Claude variant: pain→product→how→devices→roles→promises). Device showcase (phone/tablet/desktop = one PWA, not 3 apps). | FINAL (owner-approved direction) |
| `_mockup-01-flowfeed-week.html` | FlowFeed week view — day-picker capsule, week/month toggle, day-grouped cards, first card expanded, nav-island. | FINAL (superseded look by _mockup-18 feed-path) |
| `_mockup-02-flowfeed-month.html` | FlowFeed month view — 7×6 grid overview, day-dots, today capsule, click-day→day feed below. | FINAL (superseded look by _mockup-15 calendar) |
| `_mockup-03-feed-card.html` | Feed card (v11) — avatar-left (practitioner-first), name, address+capacity diodes; right = time + relative time + EN/UK status capsule; chevron expand. | FINAL (superseded look by _mockup-13 + ouroboros) |
| `_mockup-04-settings.html` | Settings = onboarding (tabs incl. Ролі). Mandatory-core gate, EN/UK toggles, Тиша (quiet-hours + pause-during-classes). Roles tab = facets. | FINAL |
| `_mockup-05-schedule.html` | Schedule (admin) — slot states Draft/Open/Cancelled, capacity diodes, **venue** (studio/own-place/online) + space-switcher (active tenant), actions → booking/attendance. | FINAL |
| `_mockup-06-booking.html` | Slot bookings (admin) — slot context header, booked clients list (payment type + status), add booking, cancel with **cancellation-window** note (late-cancel path). | FINAL |
| `_mockup-07-attendance.html` | Attendance (admin) — Present/NoShow/Pending via EN/UK mark capsule; Present+membership consumes visit; deliberate "presence→trust" hint + "Завершити заняття" (seal). | FINAL |
| `_mockup-08-profile.html` | Profile — one person = core + role extension. Working facet switch (учитель/учень); metrics + role block change with facet. Student facet shows "Мої учителі" (real Relationships edge). **Aura CSS deferred to impl.** Avatar should adopt ouroboros (_mockup-14). | FINAL direction |
| `_mockup-11-past-feed-light.html` | Past-event feed (reuse of feed card; Майбутні/Минулі toggle). **TRUST/LIGHT model**: card gradient fill = event light; right info block; expand = "передати світло" by role + 24–48h window; trust on own card NOT shown; light to recipient aura aggregate. NO numbers, NO negativity. | FINAL direction |
| `_mockup-12-shell-navigation.html` | Early shell/nav exploration — superseded by the shell & feed package (13–19). | SUPERSEDED |
| `_mockup-design-system.html` | Phase-1 system normalization — form proportion, у-син LEDs, discipline tag-cloud. | FINAL (first pass) |

## Trust-model iterations (superseded — see TRUST/LIGHT model; archive when convenient)
| File | What | Status |
|---|---|---|
| `_mockup-09-my-students.html` | "My students + IsTrusted toggle" list. | SUPERSEDED |
| `_mockup-09-trust-through-events.html` | +/−/0 ratings over shared events. | SUPERSEDED |
| `_mockup-09-trust-handshake.html` | Handshake-strength slider + window. | SUPERSEDED |
| `_mockup-09-trust-triyin.html` | Triple yin-yang rotating selector. | SUPERSEDED |
| `_mockup-10-trust-feedback-page.html` | Per-event feedback PAGE. | SUPERSEDED by in-card expand (_mockup-11) |

## Archived (`_archive/`)
- `_mockup-activate-facets.html` — standalone Activate page; superseded by Roles tab in settings.
- `_mockup-landing-alt-declaration.html` — owner's declaration-first landing variant.
- `flow-line-system-spec_declined.md` — flow-lines, declined (removed 100%).
- `_aura-block-draft.txt` / `_conn-test.txt` — drafts/scratch.
- `*.md.gdoc` (in `docs/product/_archive/`) — Drive-connector stubs of session docs; native `.md`
  versions are canonical in `docs/product/`. The Google Docs they point to can be deleted manually.

## Phase status
- **Phase 6 — profiles + trust/light: DONE.**
- **Phase 7 — shop: deferred to end (owner).**
- **UI shell/feed package (this session): design DONE.** Analysis+planning prompt prepared:
  `../ai/prompts/ui-shell-feed-analysis-planning.md` (TRC-AI-PROMPT-UISHELL-001). Implementation
  via Claude Code (vertical slices + tests, hard-rules), staged per that prompt.
- **Verification (after implementation):** `../ai/prompts/demo-environment-bogus-seed.md`
  (TRC-AI-PROMPT-DEMOSEED-001) then `../ai/prompts/verification-walkthrough-quality-matrix.md`
  (TRC-AI-PROMPT-VERIFY-001).

## Backend dependencies
**Feed-projection split** (TRC-FEED-PROJECTION-001): base feed-item (Id·Title·feed-time·accent·status·
primary-action·source-ref) vs event-flavoured IFeedItem; projection rules (event→whose feed);
per-day type-presence read-model for the calendar (date→set of feed-types). Replace FlowDataGrid call
sites with feed projections, one module at a time.

**Operational/profile projection** (existing): extend `StudentFeedSlotDto` (avatar, address+geo,
price/payment-status, BookedCount); `VenueRef` on `ScheduleSlot`; profile all-time metrics aggregate.

**Trust/light extension**: polarity/light-strength on `IssueTrustSignal`; ~24–48h window; light/bonus/
aura aggregation; ledger-vs-visualise criterion; participants-on-card vs `TrustSubjectRef.Opaque`.
**3-contribution gate** (TRC-TRUST-3CONTRIB-001): eligibility on distinct contribution NATURES (Умови·
Знання·Допитливість), presence-only, independent third, exposure linear-by-role-count, mastery +1 always.

## Open verification notes
- Attendance "seal": `SealActOccurrence` exists in domain but `AttendanceAdminClient` exposes only
  Mark — confirm sealing path before the button.
- "Late cancellation": `cancellationWindow` exists but no distinct late enum — likely derived, not stored.
- **CSS gradient root cause (confirmed):** `color-mix(... var/calc)` in a gradient stop renders blank.
  Use `rgba(var(--el-rgb), α)` fixed-position stops; intensity via opacity/scale/blur. Profile aura
  still did not render after this fix → DEFERRED to impl (suspect mask+blur+opacity; re-check on data).
- **Avatar/icon shapes:** person = ouroboros ring; feed-type = squircle thin-contour. Keep distinct.
