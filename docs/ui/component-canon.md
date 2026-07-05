# Component Canon — display rules for controls, components, icons, avatars

Trace IDs: TRC-UI-CONTROLS-001 · TRC-UI-LIGHTNESS-001 · TRC-FEED-VOCAB-001 · TRC-AVATAR-001 · TRC-ICON-ADAPTER-001
Related: #1414, #1537

The single authoritative reference for **how a FlowOS control/component looks and behaves**. Derived from the эталон docs in `docs/product/` (the TRC-* above) — where this doc and a mockup disagree, the эталон wins; where the эталon is silent, this doc is the rule. Builders read this before touching `src/Web/**` UI.

**Visual canon (illustrations, not the law):** `brand-assets/pages/controls-showcase.html` (controls + states), `brand-assets/pages/icons-avatars.html` (icons + avatars), `brand-assets/pages/feed-barrel-z2.html` (feed-item), `brand-assets/pages/15-calendar.html` (calendar), `brand-assets/washi-mobile.html` (avatar aura), the auth render. Tokens: `src/Web/FlowOS.Web/wwwroot/css/radzen-theme.css` (`:root`) — see also `washi-tokens` in the `frontend-ux` skill.

---

## 0. The two load-bearing laws

1. **Lines, not boxes (TRC-UI-CONTROLS-001).** A control is expressed by a line where adjacency requires one — never a frame around a control for its own sake. The line is **alive**: state is the line's behaviour (a field's underline grows `scaleX 0→1`; a feed-item's **bottom border lights up to the take line** at the «зараз» focus), held as a controlled value (state / CSS var), not a static `border`. A line may carry **minimal glow** by depth (raised → faint glow on the line); soft volume by light, not by form.

2. **Boundaries by tone, like VS Code (TRC-UI-LIGHTNESS-001).** Zones/planes are separated by a **quiet step of tone**, never by a divider line, frame, or drop-shadow. Ladder: `--paper-deep → --paper → --paper-1 → --paper-2 → --sel / --take-lo`. **No `box-shadow` for depth, no inner borders.** The only permitted decorative line is the focus underline. Translucent/raised surfaces use **frosted glass** (translucency + `backdrop-filter: blur`), not shadow. Curved edges/auras = tonal gradients, never strokes. **Contrast floor:** decoration may dissolve; structure is a soft step; **content & actions always hold full contrast** (deepen tone on weak screens, never add a line).

> Consequence: **no fills.** A solid `--take` fill подложка is not used on controls. Primary/confirm = lit text + take-line + glow (see Buttons). Status/selection = tonal plane or coloured text, not a filled pill.

3. **Perspective & lines, not cards (the default for everything).** Any **list, suggestion, empty-state, or grouped content** is the **feed barrel** (perspective depth — `translateZ`/`rotateX` around the drum axis + alive **bottom-border lines that light at the focus**, a focused item, others receding and fading) or plain tonal line-rows — **never stacked rounded boxes/cards**. A rounded `--paper-1` plane is reserved for the **dock / FlowPlate button-group** and the **Guide strip** only; it is never a content card. **Empty-states fill the screen**, with the **active action lowest** (front, thumb zone) and the rest receding **upward behind it** — nothing below the active. New surface, unsure how to render it? **Lines + tone + perspective. If you reach for a box, stop.** Canonical render: `brand-assets/pages/feed-empty-roles.html`.

---

## 1. Press / interaction model

- **Press = sunken key** everywhere: tone shifts inward (`--key-press`) and the content sinks `1–1.5px`. No shadow, no frame; **separators do not move**.
- Every interactive element implements: default · hover · focus-visible · active · disabled (+ loading where async). `prefers-reduced-motion` → alive lines/animations become static. Touch target ≥ 44px hit-area (48px primary). Body/input ≥ 16px on mobile (no iOS auto-zoom).

---

## 2. Fields & selection

| Control | Rule |
|---|---|
| **Line field** (`FlowLineField`) | Bottom line only, **no box**. Floating label (`:not(:placeholder-shown)` / `:focus`, not `:valid`). On focus the take underline grows `scaleX 0→1` from centre + minimal glow. Resting line = `1px --line` (quiet); never a heavy 1.5px `--line-1` slab. **Search** = same field with a leading line-icon. **Error** = line + label in `--err` + message; **disabled** = reduced opacity, no interaction. Input ≥ 16px. |
| **Select** | Line + chevron, no box; label small above. |
| **Checkbox / radio** | Native, `accent-color: --take`. No custom box chrome. |
| **Switch** | Track = tone (`--paper-deep` off / `--take-lo` on); knob = tone (`--sumi-4` → `--take`). No fill slab. |
| **Chips** (multi-select) | **No per-chip подложка** — a tonal plane is reserved for *button groups* (dock-plate, FlowPlate→menu), never one fill per control. Unselected = plain text (a tap target, no box); selected = tonal plane + text **in the item's semantic colour**. For disciplines (`DisciplinePicker`): a flat, logically-ordered wrap; each selected discipline tones in **its у-сін element colour** (`--wood/--fire/--earth/--metal/--water`), and the element itself is **never labelled** — colour is the only signal. |
| **Segment** | State = **moving line** (spring), not a filled pill. Centre hairline divider; if the divider sits on the semantic axis (page centre) → `grid: 1fr auto 1fr`, divider centred. No solid base line unless adjacency requires it. |
| **Tabs** | Line-underline on the active tab (take, with minimal glow); the underline moves between tabs. |
| **Stepper / slider** | Stepper: `− value +`, ghost keys. Slider: line track (`--line-1`) + take fill + take handle (tone dot). |

## 3. Buttons (NO fill)

- **Primary / confirm = take-coloured text, NORMAL weight, NO glow** (smith, this session) — the take **colour alone** marks the primary. **No bold, no `text-shadow` glow, no fill, no underline.** Distinguished from secondary/ghost purely by the take colour. (Supersedes the earlier "lit key = take bold text + glow + underline" — the green bold text was rejected.) Press = sunken (panel-through).
- **Dock-plate keys** (`FlowDock` / `FlowPlate`): keys on a grouping plate, **no fill**; the accent (confirm) key stands out by **take colour only** (same weight as its neighbours — no bold/glow). Vertical hairline slits between keys (static, fading to the ends). The plate is a tonal plane (`--paper-1`), not a shadowed island. Press = sunken; slits don't move.
- **Ghost / secondary** = transparent, `--sumi-2`; tone-on-press only.
- One primary action per surface; everything else is secondary/ghost.

## 4. Status, feedback, grouping

| Element | Rule |
|---|---|
| **Status** | Coloured **dot + text** in the status tone (`--take` ok · `--ouchre` warn · `--ai` info · `--sumi-3` neutral). **No pill background (no подложка).** Status = colour **and** dot/text, never colour alone. |
| **Empty state** | Line-icon (empty tier) + message + the one relevant action (primary key). |
| **Toast / inline feedback** | A tonal plane (`--paper-1`), dot + text, dismiss ×. No shadow. |
| **Loading** | Spinner (take ring) for async; skeletons reserve exact final dimensions (zero layout shift), 150ms show-delay. |
| **Group / collapse** | A group header is a collapse toggle: **expanded shows `−`, collapsed shows `+`** (muted glyph, not a coloured tick). Feed groups collapse as the iOS-notification stack (`FlowFeedGroup`), not via a decorative mark. |
| **Grouped actions** | **Full-width single-action buttons are forbidden** — including the one-action "do X" bar a mockup might show. A surface that would otherwise need them (or a long scroll of labelled sections) resolves its actions one of **two canon ways**: **(a)** group them onto a **FlowPlate** (tonal plate + hairline slits, sunken keys) whose key **invokes a menu** of actions (like the calendar day → menu / the contextual dock); or **(b)** show the **one primary action inline and defer the rest to a bottom-sheet** opened from a «Деталі» / overflow key (the feed-item pattern, §6). **Never a stack of full-width buttons**; **no obvious section eyebrows** for self-evident content (a gallery needs no "Галерея" label). |
| **Scrollbar** | Where a scroll is unavoidable, the scrollbar is **thin and brand-tinted** (`--take-lo` thumb on a transparent track; `--take` on hover; `scrollbar-width:thin`). Prefer grouping/menus over long scroll so it rarely shows. |

## 4a. Editing surface (drum + contextual dock + Guide)

One surface serves **settings, the onboarding-gate, and every create/edit form** — never a master-detail list and never a long scrolling column:

- **Drum on top.** The feed-ring component turned sideways: active cell **centred**, neighbours displaced and dimmed, **wrap-around ring** (±1 window), stripe slits between, detail below. Cells are **categories** (settings) or **form blocks/tabs** (create/edit — e.g. Опис · Учасники · Час). A filled block shows a **✓**; never numbered steps. The drum distributes a form into even blocks instead of one tall scroll.
- **Contextual dock.** While the surface is open, the nav-dock keys (Стрічка/Календар/Профіль) are **replaced by three actions**: **Закрити (left) · Guide (centre) · Зберегти/Створити (right)**. The save key is the **lit key** (take + glow); Закрити is neutral (disabled during a hard gate); Guide toggles the help panel.
- **Guide panel — no inline clutter.** Explanatory/help text is **hidden by default**, revealed by **Guide** as a tonal strip (`--paper-2`) **under the top panel**. The detail carries **only controls** (chips, line-fields, slider) — never paragraphs of hint text.
- **Validation.** Per-field, inline (line + label in `--err` + message — never a toast-only). A consequential conflict (e.g. a time overlap on save) raises a **confirmation bottom-sheet** (Змінити / Все одно …), not a silent accept.

Form-specific controls (TRC-UI-CONTROLS-001, §2):
- **Duration / range = a full-width slider** (line track `--line-1` + take fill + take handle + value), not a segment of fixed options.
- **Recurrence picker = a Тиждень/Місяць toggle** over the same data: **Тиждень** = a vertical **feed-barrel** day list (perspective, selected days toned); **Місяць** = the **`FlowCalendar`** grid (selected dates toned). Same language, two representations.
- **Calendar clears the dock.** A fixed interactive surface (a calendar, a picker) **reserves space above the floating dock** and is never overlapped by it — only flowing **feed** content fades under the dock. On mobile, size/compact the grid so the last row sits above the dock.

Canonical renders: `brand-assets/pages/onboarding-gate.html` (settings / gate — page-canon §5), `brand-assets/pages/create-session.html` (create form).

## 5. Calendar (`FlowCalendar`, TRC-CALENDAR-001)

- Month grid of **rounded day cells separated by a gap** (not a hairline table grid). The **day number is fixed at the top of every cell** — an identical baseline across the row, so numbers never shift when event counts differ. Below it, **event lines stack vertically** (one line per event, coloured per feed-type: class `--take` · payment `--ouchre/--el` · students `--ai`), **up to 5**; any remainder shows as a small **`+N`** count. **Today = take number; the active date is lifted by tone** (a raised tonal plane — `--paper-2`/`--sel`), never a border or shadow. Mobile calendar fills the full screen height.
- Drill-in is **separate steps**: date → mini-menu (squircle type-icons + text + count) → launch that typed feed. Menu/feed placement follows the layout law (narrow → bottom-sheet; wide → master-detail; the launched feed never coexists with the calendar on narrow).
- **Mobile (narrow):** the calendar stays **full-screen, up to the dock** until a date is selected. **On selection a bottom-sheet slides up and pushes the calendar to the top half** (calendar compresses ~50/50; the sheet is never an overlay on top of it). Deselect/close the sheet → the calendar expands back to full height.

## 6. Feed-item (`FlowFeedItem`, z2 canon, TRC-FEED-VOCAB-001 / TRC-FEED-PROJECTION-001)

- **Perspective is applied to EVERY object in the item — with NO distortion (ratified, smith; эталон `brand-assets/pages/flow-feeds.png`).** The **line** (bottom border), the **text**, and the **avatar** all take the perspective *together*, by distance `N` from the «зараз» focus: objects **scale** (one factor per row) and the **line shortens** (right edge anchored → left edges converge to an off-screen-right point), plus a **contrast/opacity fade**. Nothing is skewed/rotated (§6a: rotation must never distort the text you read). Focus = full size, avatar aura, lit take line under it. Two layers: `FlowFeedItem` = the object composition; `FlowFeed` = the drum that places the composition with this perspective.
- **One unified grid, not N cards per type.** **Accent = the tuning-fork**: the graphic slot is the tallest object and **sets the row height**; every other size is `calc()`-derived from `--accent` — never per-breakpoint absolutes (essence stays ~15px, not scaled from the accent).
- **Accent shape distinguishes the entity** (both thin-contour, one light family): **person = circle** (interim; → nebula ring) · **feed-type = squircle** (`border-radius:33%`, no fill, type icon inside in type colour).
- Rectangle beside accent: **left 2/3 = Контекст · Суть · Подробиці** stacked (canonical order, a stripe renders iff data present); **right 1/3 = same role-stripes, reorderable**. Roles are **semantic** — that is why an event, a payment and a CRM contact fit one frame.
- Each row is expressed by a **constant full-width BOTTOM BORDER** (`--line-1`), no frame around the card — *not* a width-converging line (the barrel's `rotateX` does the foreshortening, §6a). **Focus row = its bottom border lit to the take line + glow** (+ avatar aura); no tonal fill. Barrel motion (`translateZ`/`rotateX` by distance from centre, with a **flat readable band** holding the focus + neighbours upright — §6a) animates `transform`+`opacity` only; `prefers-reduced-motion` → flat fade.
- **Feed = projection, not a list.** Sources project into this vocabulary; the item carries its **next move** (assist / forward-navigation). **Detail = the same feed-item expanded**, not a separate component. (CRM/Bookings/Payments are projection providers — see `page-canon.md`.)

## 6a. Стрічка — flow-feed groups (ring of feeds + active drum)

Visual canon: `brand-assets/pages/flow-feeds.html` (supersedes the intermediate `strichka.html` / `feed-projections.html`). Per-role populated feeds: `feed-teacher.html` · `student-feed.html` · `host-feed.html`. Toolbar + create-sheet reference: `feed-create-sheet.html`. Empty states: `feed-empty-roles.html` · `feed-empty-teacher.html`.

- **Стрічка = flow-feed GROUPS.** A flow-feed is a **subscription to role-related events** (a lens on the system's event stream). The page shows the groups as a **horizontal RING of feed tabs** at the top — a tonal panel **separated from the feed by tone + a soft shadow**: the active tab is **centred and full**, neighbours **peek** (receding via **scale + opacity** — a barrel turned sideways, foreshortened by scale, **never `rotateY`/`perspective`**: labels must never tilt or distort, §6a), the ring **wraps** (after the last comes the first), with a **snap ratchet** (по одному by default) and **fixed vertical stripe separators** between labels. The ratchet reads as the **ring ROTATING** — the whole **track slides** one position, labels moving together, the new centre arriving from the edge (эталон `flow-feeds.html` `.ftrack{transition:transform}`); the stripes stay fixed. Label + count only (no sub-text). **Default active = «Актуальне»** — the **role-scoped commitment aggregate**: events tied to the active role by an **own or tracked/followed commitment**, on a **week ±** axis (future commitments above «зараз»; the past **~week** below, scrollable back → the **«в календар»** terminus — that past scroll-back **is «Історія»**, not a separate tab). For a student a **booking is a commitment**; teacher/studio see their role's commitments. **Feeds are role-scoped and never mix — the role switch is the only separator.** Other cells are narrower role-scoped lenses (student: «Мої вчителі» · «Мої студії»; teacher/host: Розклад · Нові учні · Студія). Activating a cell **displaces the current** — exactly one feed is active at a time. (Full IA: `pages/me/feed/spec.md` → Feed model, #2061.)
- **Feed toolbar (between ring and drum, only when the feed has items).** A tonal plate (`--paper-1`, rounded) holding, left→right: the **scroll-mode тумблер** (по одному / вільно — a canon Switch, §2) · the **лупа** (search) · **«Створити»** on the right. **No title header** above the drum — the active group is already named in the ring. **Search is adaptive:** a full line-field when there is room (consumer feeds); when the bar is crowded (a creator feed carrying «Створити») it **collapses to an icon**, and a tap **expands it across the bar** leaving room for a **✓ confirm** (✕ resets). **«Створити» (creator feeds only) opens a bottom-sheet** of event types (Заняття · Серія занять · Майстер-клас) — the sheet is **role-specific** (host shows «зал + викладач»; teacher omits it, being the single instructor/space). **Consumer feeds** (Актуальне · Мої записи · Оплати · Нові учні) **omit «Створити»** and keep the full search field. **Empty feeds carry no toolbar** — only the suggested-action drum.
- The **active feed expands into the vertical drum** below (**edge-to-edge — full width, only minimal side gutters; never a narrow centred column**): items **roll around the drum's horizontal axis** (`perspective` + `translateZ`/**`rotateX`** by distance from centre — *not* a vertical lift, *not* mere scaling). Exactly **one in-focus «зараз» item** faces the viewer (largest, full contrast, take line + glow, carrying its «детальніше» next-move); others recede with **atmospheric fade** + a soft **depth shadow**. Focus/hover = **motion** (coming forward), never a background fill.
- **Flat readable band — rotation must never distort the text you read.** A true `rotateX` tilt foreshortens text, so the **focus row and its immediate neighbours** (the centre band) stay **upright at `rotateX(0)`, full-size and crisp**. Only the **outer, already-faded rows** tilt and **curl over / under** the drum, where the foreshortening reads as *depth*, not distortion. (Implemented as an `fd-depth` keyframe plateau across the centre of the `view()` timeline.)
- **Top rows slide out from under the bar.** The **toolbar is an opaque `--paper-1` plate lifted above the drum** (`z-index` + soft downward shadow); the drum is **pulled up behind it** (negative top margin, short top mask fade) so the **upper rows tuck under the toolbar and emerge from beneath it** — never a dead gap below the bar. The sticky **ring** occludes content the same way.
- **Lines, not width-convergence.** Each item is expressed by a **constant full-width BOTTOM BORDER** (`--line-1`), **not** a narrowing/thinning line — the barrel's `rotateX` already foreshortens it as the row recedes. The **«зараз» focus is expressed *only* by its bottom border** lighting up to the **take line + glow**. The drum **edges roll off** via a soft mask. The **horizontal ring** separates its labels with **visible vertical stripe separators** (`--sumi-4`, a **fixed px height** — a `%` height collapses to `0` on the auto-height flex bar, the long-standing reason they were invisible).
- **Ordering & focus:** time flows **top→bottom — upcoming/future above, history below**. The focus is the **single «зараз» item** (the one nearest *now*), **held at the centre** of the drum; items recede **both upward (future) and downward (past)** away from it — *not* a top-anchored list that only recedes downward. The drum **fills the column height** top→bottom (items distribute across it — **never clumped in the middle with empty top/bottom**). When a feed is **sparse**, the **assist cards continue the same drum** to fill the height, so an empty feed and a full feed look identical (no special blank layout). **Future ≠ completed:** past items are desaturated and carry a **✓ зроблено** + the **attendance** count (who came), not the booked ratio. History ends with a **«в календар»** terminus, not infinite scroll.
- **Empty feed → a suggested action** (assist — the feed offers what is relevant in it when it has nothing; future: prediction), never a blank state.
- **The gallery (profile) is the same drum, horizontal** — centre tile in focus.
- `prefers-reduced-motion` → both drums flatten (no depth/parallax; plain list/strip).

## 7. Avatar (default) — TRC-AVATAR-001

- **Default = a plain thin ring + initial** (serif) on a **backing** (подложка). The ring is a **single thin `1px` closed circle** (`--sumi-4`) — no gap, **no segmented arc** (the nebula geometry is dropped, smith). The disc backing is **frosted glass** (translucent `rgba(--paper2-rgb, ~.5)` + `backdrop-filter: blur`) so the aura shows through. Initial holds full contrast; active/focus → ring + initial to `--take`.
- **Glow = aura-disc of discipline-light** (KEPT — the same treatment everywhere): a radial gradient of the person's **discipline colours** (wood/fire/earth/metal/water), **diffuse with no defined outer edge** (soft falloff + blur, dissolving into paper). **Intensity ← practice** (novice faint → master strong); **hue ← disciplines**; saturation ← Довіра. Shows accumulated light across disciplines, not the current event's discipline. **On cards it is a miniature** of the profile aura (smaller blur/inset), never a different treatment.
- **Profile hero variant:** on the profile page the aura is a **nebula background** — uneven, wispy clouds of the person's discipline colours behind/through the frosted avatar (not a neat radial). Ambient identity, not a metric; trust is never rendered as a number.
- **No nebula ring.** The former "future nebula open ring (tapered arc, gap per glyph, arc length by mastery)" direction is **dropped** (smith, this session). Discipline signalling lives entirely in the aura, not in ring geometry.

## 8. Icons (`FlowIcon`, TRC-ICON-ADAPTER-001)

- Geometric **line** icons, `stroke: currentColor`, viewBox `0 0 24 24`. Requested by **semantic name** (`feed`, `calendar`, `profile`, `class`, `payment`, `students`, `bell`, `search`, `settings`, …) via the **Solar adapter** (`IIconRegistry`, embedded JSON, inline SVG, offline-safe) — never a Solar glyph name at the call site.
- **Optical tiers**, sized to context: inline ~14 · nav ~18–20 · card/summary ~22 · empty-state ~34. Stroke-width context-driven; one accent fill permitted, otherwise no fills.
- **Type icons sit in a squircle** (thin contour, type colour). **Person = nebula/circle, not from the icon set.** Icons may carry an optional take-glow when they ARE the accent; never colour-as-meaning alone.
- **Accent containers are one family:** type → **squircle**, person → **nebula/circle**, **shell-chrome actions and standalone / empty-state lead icons → crest** — a thin `currentColor` ring via the global **`.s-crest`** utility (single source in `app.css`; padding-only → no layout shift; no fill; inherits state colour, resting `--sumi-2` → focus/active `--take`). **NavDock keeps its own bare icons** (top-bar and nav-dock may diverge); never on data-dense list rows. See icon-system-spec §Container shapes (TRC-ICON-ADAPTER-001).

---

## 9. Themes, motion, accessibility

- **light + dark, one law** (token sets only; text in dark is warm `--sumi`, never pure white).
- One component per form-factor; only what doesn't fit changes (mobile overflow → bottom-sheet). Layout decided by CSS breakpoint / container query, **never** a C# `if(IsMobile)`.
- `prefers-reduced-motion` → alive lines/animations static. `prefers-contrast` → deepen tone, **don't add lines**. AA contrast for content/labels/placeholders in both themes.

## 10. Blazor & Razor conventions

FlowOS is **Blazor Server, `InteractiveServer` only** — no WebAssembly or `InteractiveAuto`. State is read through per-module `I*AdminClient` services injected into pages (scoped service + cascading auth state), not a global store. Do **not** introduce Fluxor/Redux, SignalR hubs, or browser-storage state libraries without an ADR.

**Naming:** shared primitives use the `Flow` prefix. Public website components use explicit public names (no `Flow` prefix). Names describe UI responsibility, not module internals.

**State contract** — every reusable component supports the states it can naturally display: `loading`, `empty`, `disabled`, `readonly`, `validation error`, `permission denied`, `destructive confirmation`, `success/failure feedback`.

**Large lists:** use `Virtualize` (or `FlowDataGrid` paging) for unbounded tenant data — client/booking/payment lists can grow large. Give repeated rows a stable `@key`. Override `ShouldRender` only with a measured reason.

**Lifecycle & disposal:** components that hold a `Timer`, `DotNetObjectReference`, or JS-interop handle implement `IAsyncDisposable` and dispose them. Trust the null annotations; resolve tenant via the cascading `Task<AuthenticationState>` as the existing admin pages do.

**Resilience:** the app shell wraps page content in an `ErrorBoundary`. Pages still render their own `forbidden` / `loading` / `empty` states explicitly rather than relying on the boundary for expected conditions.

**Render mode:** pages are interactive via the app's default `InteractiveServer` mode. Do not annotate per-page `@rendermode` unless a page genuinely needs to differ.

**Dialogs:** modal dialogs are not primary workflow containers. Confirmation dialogs are allowed for destructive or irreversible actions only. Multi-step business workflows use dedicated pages or panels. Confirmation copy must name the resource and consequence.

## 11. Enforcement (architecture guards)

Rules that are machine-checked live in `tests/Architecture/FlowOS.Tests.Architecture/Web/`:

| Rule | Guard |
|---|---|
| Interactive elements ≥ 44px touch target | `SystemPageTouchTargetGuardTests` (CSS `min-height: 44px`) |
| No inline `style="…"` (CSP `style-src 'self'`) — use scoped CSS | `InlineStyleCspGuardTests` |
| Auth inputs ≥ 44px / ≥ 16px; OAuth brand colours; provider deferral | `AuthMethodChooserGuardTests` |

To add when the canon stabilises (flag, don't silently skip): **no solid `--take` fill on buttons** (assert no `background:var(--take)` on `.key-*`/`.adk`), **status has no pill background**, **input font-size ≥ 16px on `.lf input` / `.lf-input`** (the #1533 follow-up). A rule without a guard is a convention; note it as such.
