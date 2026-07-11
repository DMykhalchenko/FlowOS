# Component Canon — display rules for controls, components, icons, avatars

Trace IDs: TRC-UI-CONTROLS-001 · TRC-UI-LIGHTNESS-001 · TRC-FEED-VOCAB-001 · TRC-AVATAR-001 · TRC-ICON-ADAPTER-001
Related: #1414, #1537

The single authoritative reference for **how a FlowOS control/component looks and behaves**. Derived from the эталон docs in `docs/product/` (the TRC-* above) — where this doc and a mockup disagree, the эталон wins; where the эталon is silent, this doc is the rule. Builders read this before touching `src/Web/**` UI.

**The former `docs/ui/brand-assets/` folder has been removed** (2026-07-07); its favicon/brand-mark source assets now live under [`components/FlowWordmark/brand/`](components/FlowWordmark/brand/) (`brand/favicon/`, `brand/wordmark-mono.svg`) — see `page-canon.md`'s header note. The illustrations below are historical and not kept in sync; prefer this doc + the per-page/component `mockup.html` files as the actual source of truth.

**Visual canon (illustrations, historical — see note above):** the per-component mockups (`FlowLineField` / `FlowSelect` / `FlowCreatePanel` — §2/§4a, controls + states; the old `controls-showcase.html` is removed), `components/FlowIcon/mockup.html` + `components/FlowAvatar/mockup.html` (icons + avatars), `docs/ui/pages/me/feed/mockup.html` (feed-item — flat scroll list, no 3D, §6a), `docs/ui/pages/calendar/mockup.html` (calendar — ratified; the old `15-calendar.html` is retired), `components/FlowAvatar/mockup.html` (avatar aura), the auth render. Tokens: `src/Web/FlowOS.Web/wwwroot/css/radzen-theme.css` (`:root`) — see also `washi-tokens` in the `frontend-ux` skill.

---

## 0. The two load-bearing laws

1. **Lines, not boxes (TRC-UI-CONTROLS-001).** A control is expressed by a line where adjacency requires one — never a frame around a control for its own sake. The line is **alive**: state is the line's behaviour (a field's underline grows `scaleX 0→1`; a feed-item's **bottom border lights up to the take line** at the «зараз» focus), held as a controlled value (state / CSS var), not a static `border`. A line may carry **minimal glow** by depth (raised → faint glow on the line); soft volume by light, not by form.

2. **Boundaries by tone, like VS Code (TRC-UI-LIGHTNESS-001).** Zones/planes are separated by a **quiet step of tone**, never by a divider line, frame, or drop-shadow. Ladder: `--paper-deep → --paper → --paper-1 → --paper-2 → --sel / --take-lo`. **No `box-shadow` for depth, no inner borders.** The only permitted decorative line is the focus underline. Translucent/raised surfaces use **frosted glass** (translucency + `backdrop-filter: blur`), not shadow. Curved edges/auras = tonal gradients, never strokes. **Contrast floor:** decoration may dissolve; structure is a soft step; **content & actions always hold full contrast** (deepen tone on weak screens, never add a line).

> Consequence: **no fills.** A solid `--take` fill подложка is not used on controls. Primary/confirm = lit text + take-line + glow (see Buttons). Status/selection = tonal plane or coloured text, not a filled pill.

3. **Lines and tone, not cards (the default for everything).** Any **list, suggestion, empty-state, or grouped content** is a **feed list** — plain tonal line-rows separated by hairlines, carrying an alive **bottom-border line that lights at the «зараз» focus** (§6, §6a) — **never stacked rounded boxes/cards**. *(The vertical стрічка renders these line-rows as a **scroll-driven flat list** — flat again smith 2026-07-11, #2382, see §6a's reversal history: it never adds frames; rows stay lines, not boxes, and recede by opacity + line-width alone, no 3D. The **horizontal gallery** still uses its own scale-based barrel — a separate mechanism, untouched by #2382; do not assume the two are in sync until someone verifies the gallery too. Other lists — settings, pickers — are the flat line-row form of the same law.)* A rounded `--paper-1` plane is reserved for the **dock / FlowPlate button-group** and the **Guide strip** only; it is never a content card. **Empty/sparse feeds carry no special blank layout** — **assist rows continue the same list** (§6a) to fill the column, so an empty feed and a full feed look identical. New surface, unsure how to render it? **Lines + tone. If you reach for a box, stop.** Canonical render: `docs/ui/pages/me/feed/mockup.html` (flat scroll list, §6a).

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

## 4a. Editing surface (flat line-field form + action dock)

**Ratified, smith 2026-07-07 — supersedes the drum/Guide editing-surface this section used to describe.** Every create/edit surface reached from the create-menu (§6b) or an edit affordance uses **ONE form pattern**: a flat line-field form under the header, actions on a **bottom action dock**. The drum (feed-ring turned sideways, ✓ per block, Guide help-strip) is **retired for create/edit forms** — it distributed a form into blocks the flat form no longer needs. Never a master-detail list, never a long scrolling column, never a bordered form card.

- **Header.** Watermark + role · title (serif, ~23–24px) · one-line subtitle (`--sumi-3`). When the form is context-aware the subtitle carries a **context badge** (below).
- **Flat line-fields (lines, not boxes — §0).** Each field is **label (10px uppercase, `--sumi-3`) · value (15–16px, `--sumi`) · hairline underline (`--line-1` bottom border)** — no bordered card, no box, no floating label. A placeholder value sits in `--sumi-4`. Paired numerics use a **two-up row**: two fields side by side, split by a **vertical hairline** (`--line-1`) — e.g. Початок/Кінець, Місткість/Ціна, Занять/Строк, Ціна/На складі. A **discipline** field prefixes its value with the **element colour dot** (`--fire`/`--water`/… per §7 hues).
- **Bottom action dock (auth-dock parity, §4).** Actions live on a floating dock at the foot of the surface — **never a full-width button**, never a centred `form-actions` row. Equal-width keys, blurred `--dock` background, radius 16, keys separated by a **vertical hairline**; each key = **icon + label stacked**, the confirm key take-coloured. **Create** = `Скасувати · Створити` (confirm = take). **Edit** = `Скасувати подію` (leftmost, `--ouchre` danger) `· … · Зберегти` (confirm = take). The dock mirrors the auth-dock key geometry (equal keys, hairline slits, no full-width bar).
- **Учасники section.** Every create form can add учні/клієнти during creation. A **section label** «Учасники · N» (10px uppercase) heads a list of **participant rows** — 34px element-tinted avatar · name (bold) · type/detail line («учень · абонемент 6/8», `--sumi-3`) · remove **×** — followed by a **«Додати учня / клієнта» add-row**: a take-outlined `＋` avatar + take-coloured label. Empty → the section shows «Учасники · 0» and only the add-row.
- **Context-prefill (the form is context-aware).** Opened from the **calendar** → the **Дата** field is prefilled, highlighted (`--take-lo` background) with a **✓**, and a **«з календаря · <date>»** badge sits by the subtitle. Opened from a **client/CRM** → that client is prefilled as a participant in Учасники and a **«з CRM · <name>»** badge shows; date left to pick. The badge is `.ctxbadge` — `--take-lo` background, `--take` text, 10.5px bold, radius 7.
- **Validation.** Per-field, inline (line + label in `--ouchre` + message — never toast-only). A consequential conflict (e.g. a time overlap, or «N учнів записані — зміна сповістить» on an edit) surfaces as an inline hint / **confirmation bottom-sheet** (Змінити / Все одно …), not a silent accept.

Shared primitives (TRC-UI-CONTROLS-001, §2):
- **Segmented toggle** for a binary/short choice: `.seg` of `.o` options; the selected `.o.on` = `--take-lo` background + `--take` border & text (Без акаунту / Запросити як учня · За кількістю / Безліміт · В продажу / Прихований).
- **Chips** for multi-select (disciplines): `.chip` / selected `.chip.on` (`--take-lo` bg, `--take` text).
- **Two-up numeric row** — the paired-field primitive above.
- **Duration / range** may still use a full-width slider (line track + take fill/handle) where a numeric two-up doesn't fit.

Per-form field sets (from the эталон mockups):
- **Event / class** (create + edit): Дисципліна (+dot) · Назва (optional) · Початок/Кінець (two-up) · Зал · Місткість/Ціна (two-up) · Учасники. **Edit** adds **Викладач** (host-only), a booked-count subtitle, an «N учнів записані — зміна сповістить» hint, and the danger **«Скасувати подію»** dock key.
- **Series (Серія) / Masterclass (Майстер-клас):** both are event-types picked from the create-menu (§6b) and reuse the **Event shell** above. **Series** adds a **recurrence** control — segmented «щотижня / щомісяця» (or day-of-week set) + an **until** line-field (date or occurrence count); its Дата/Час become the *first* occurrence. **Masterclass** stays one-off and may add a level/short-description line-field. Neither introduces a new shell.
- **Client (CRM):** Ім'я · Тип (segmented: Без акаунту / Запросити як учня) · Контакт · Дисципліни (chips, optional) · Нотатка.
- **Membership:** Назва · Тип (segmented: За кількістю / Безліміт) · Занять/Строк (two-up) · Ціна · Дисципліни (chips) · Клієнт (optional).
- **Product:** Фото · Назва · Опис · Ціна/На складі (two-up) · Статус (segmented: В продажу / Прихований).
- The **same pattern** covers add-teacher/instructor, payment, collaboration, and studio/hall forms — they reuse the shell (flat line-fields + action dock + optional Учасники/context-prefill); no bespoke layout.

Canonical render: [`components/FlowCreatePanel/mockup.html`](components/FlowCreatePanel/mockup.html) (event create + edit and the client / membership / product family, plus the two context-prefill variants).

## 5. Calendar (`FlowCalendar`, TRC-CALENDAR-001)

- Month grid of **rounded day cells separated by a gap** (not a hairline table grid). The **day number is fixed at the top of every cell** — an identical baseline across the row, so numbers never shift when event counts differ. Below it, **type-spines stack vertically** (one coloured line per event type — teacher: заняття `--take` · оплати `--el` · нові учні `--ai`; student: booked-record spines), **up to 5**; any remainder shows as a small **`+N`** count. **Today = take number; the active date is lifted by tone** (a raised tonal plane — `--paper-2`/`--sel`), never a border or shadow. Mobile calendar fills the full screen height.
- **Drill-in is date → day-feed → event detail** (ratified, smith 2026-07-08, #2245 — supersedes the "type-menu → typed feed" drill this section used to describe): selecting a date opens the **day-panel listing that day's classes as feed rows** (same row law as Стрічка, §6: person-focus, element-tinted avatar, flat list, no barrel) **+ the role-specific assist row** (teacher/host: «Створити заняття»; student: «Знайти заняття»). **Selecting a class opens [`EventDetail`](components/EventDetail/spec.md)** (Title · price(UAH) · booking CTA) — **not** a typed feed. Panel/detail placement follows the layout law via `FlowMasterDetail` (narrow → bottom-sheet; wide → master-detail; the detail never coexists with the day-panel on narrow — exactly one is open).
- **Mobile (narrow):** the calendar stays **full-screen, up to the dock** until a date is selected. **On selection a bottom-sheet slides up and pushes the calendar to the top half** (calendar compresses ~50/50; the sheet is never an overlay on top of it). Deselect/close the sheet → the calendar expands back to full height.

## 6. Feed-item (`FlowFeedItem`, z2 canon, TRC-FEED-VOCAB-001 / TRC-FEED-PROJECTION-001)

- **Flat scroll-driven list, no 3D (smith 2026-07-11, #2382 — third reversal: flat → barrel restored #1943 → barrel tuned #2372 → flat #2382; canon = newest by date).** The active feed is a **scroll-driven vertical list**: the row centred in the scrollport is the **«зараз» focus** (full opacity, take-lit border) while rows above/below **recede by opacity + the bottom-border line's width alone** — no `rotateX`, no `scale`, no `perspective`. Two rotateX/scale barrel attempts (#1943's restore, #2372's gentler tuning) both read as tilt/distortion on real content; product asked for the flat treatment instead. Pure CSS scroll-timeline (`view(block)`) — no JS, no per-row state. `FlowFeedItem` = the object composition; the list (`.fd`, `FeedPage.razor.css`) places it.
- **One unified grid, not N cards per type.** **Accent = the tuning-fork**: the graphic slot is the tallest object and **sets the row height**; every other size is `calc()`-derived from `--accent` — never per-breakpoint absolutes (essence stays ~15px, not scaled from the accent).
- **Accent shape distinguishes the entity** (both thin-contour, one light family): **person = circle** (interim; → nebula ring), **element-tinted** — coloured per the person's/event's discipline (wood/fire/earth/metal/water; §7 aura hues), a stable derived tint when no explicit discipline is projected, never a neutral/grey default · **feed-type = squircle** (`border-radius:33%`, no fill, type icon inside in type colour).
- **Person-focus row law (layout Smith 2026-07-09).** For an event/booking row the **left column stacks three lines** beside the accent: **studio** (context eyebrow, small `--sumi-3`, top) → **instructor's name** (the essence — `fc-title`, largest, full contrast; the person, not the venue, reads first) → **practice/class name** (detail line, `--sumi-3`; the location rides on this line when present). A row with **no named instructor** collapses to studio + the practice name as the essence (no separate detail line). The **right column** carries **time · occupancy (capacity dots / spots / «Заповнено») · booking state as a TEXT LABEL** («Заброньовано») — never a badge on the avatar. Roles are **semantic** — that is why an event, a payment and a CRM contact fit one frame.
- Each row is expressed by a **BOTTOM BORDER** (`--line-1`) that carries the list's depth — **wide + take-lit + glow at the «зараз» focus** (the scrollport centre), **converging (narrower) + quiet** as the row recedes to the rim. No frame around the card; no tonal fill — the lit converging border (+ opacity + avatar aura) is the focus signal. `prefers-reduced-motion` → the list flattens further to a fully evenly-lit static list (the base treatment is already flat, #2382).
- **Assist rows are feed rows, not a separate component.** An assist item (a suggested action — «Змінити дисципліни», «Додати подію», …) uses the exact same row law as a data row: accent + eyebrow/title/detail. It is marked as an assist purely by **its title's colour** (`--take`, the action tone) — never the green focus border, never a distinct card style, never a centred blank-state block. Assist rows sit inline in the stream, whether the feed is full (one assist among data rows) or empty (assist rows *are* the whole feed — §6a).
- **Trailing affordance — chevron or inline action (`AssistRow.Trailing`).** By default an action row ends in a **chevron** (it navigates or opens a menu). A **settings line-row** instead ends in an **inline control** — a «Змінити» button, a switch, or a read-only value — supplied via the row's `Trailing` slot, which **replaces** the chevron; the row then **saves itself inline** rather than navigating. With no `Href`/`OnClick` the row wrapper is static (only the trailing control is interactive), keeping the nested control valid. No parallel row component — the same `AssistRow` serves navigable and inline-action rows by swapping only its trailing edge (smith + Zenbook, 2026-07-07).
- **Feed = projection, not a list.** Sources project into this vocabulary; the item carries its **next move** (assist / forward-navigation). **Detail = the same feed-item expanded** via master-detail (§6b), not a separate component/page. (CRM/Bookings/Payments are projection providers — see `page-canon.md`.)
- **Light static sibling — `ProfileEventRow` (retrospective lists).** The role-scoped event lists on the **Profile** hero (§5a — student «Останні заняття», teacher «Де викладала», host «Заняття у студії») render as [`ProfileEventRow`](components/ProfileEventRow/spec.md): the same row law (accent + eyebrow/title/detail + hairline bottom border) at a **lighter, static** weight — 36px avatar, **no** capacity dots, chevron, perspective, or «зараз» focus. `Focus=Studio` swaps the circle for the squircle (place, not person); `Completed` grayscales the avatar and shows `✓ Відвідано`. It shares `FlowAvatar` + the washi tokens with `FlowFeedItem` but is a **record, not a next-move** — deliberately *not* a `FlowCard` variant, which would fork the tuning-fork sizing law (smith + Zenbook, 2026-07-07).

## 6a. Стрічка — flow-feed groups (ring of feeds + active flat list)

Visual canon: `docs/ui/pages/me/feed/mockup.html` (flat list, no 3D — smith 2026-07-11, #2382). This has flip-flopped three times: flat (smith 2026-07-07) → barrel restored (smith 2026-07-09, #1943) → barrel tuned gentler (#2372) → flat again (#2382, this canon). Canon = newest by date — the vertical стрічка is flat.

- **Стрічка = flow-feed GROUPS.** A flow-feed is a **subscription to role-related events** (a lens on the system's event stream). The page shows the groups as a **horizontal RING of feed tabs** at the top, **flush under the header** — a thin **symmetric** tonal band (equal top/bottom padding — never top-heavy), **side-fade mask** at both edges, separated from the feed below by a **hairline divider** (`--line-1`, itself faded by the ring's own edge mask so it never pokes past the faded band). Within the ring: the active tab is **centred and full**, neighbours **peek** (receding via **scale + opacity** — a barrel turned sideways, foreshortened by scale, **never `rotateY`/`perspective`**: labels must never tilt or distort), the ring **wraps** (after the last comes the first), with a **snap ratchet** (по одному by default) and **fixed vertical stripe separators** between labels. The ratchet reads as the **ring ROTATING** — the whole **track slides** one position, labels moving together, the new centre arriving from the edge (эталон `components/FlowRing/mockup.html` `.track{transition:transform}`); the stripes stay fixed. Label + count only (no sub-text). **On desktop the ring stays full-width above the master-detail split** (§6b) — it never shrinks to fit beside the pane. **Default active = «Актуальне»** — the **role-scoped commitment aggregate**: events tied to the active role by an **own or tracked/followed commitment**, on a **week ±** axis (future commitments above «зараз»; the past **~week** below, scrollable back → the **«в календар»** terminus — that past scroll-back **is «Історія»**, not a separate tab). For a student a **booking is a commitment**; teacher/studio see their role's commitments. **Feeds are role-scoped and never mix — the role switch is the only separator.** Other cells are narrower role-scoped lenses (student: «Мої вчителі» · «Мої студії»; teacher/host: Розклад · Нові учні · Студія). Activating a cell **displaces the current** — exactly one feed is active at a time. (Full IA: `pages/me/feed/spec.md` → Feed model, #2061.)
- **Count-gated search, fused flush to the ring (no gap — one continuous plate).** Shown only **past a threshold item count** (~8) — a short feed you can take in at a glance carries no search; it would just be noise. Creator feeds keep it always (it doubles as the anchor for the «Додати подію» assist row, not a toolbar button — see §6b). The plate's **edge-fade lives on a background layer** (an `::before` painted behind the content, masked at both edges to match the ring's fade) so the **magnifier icon and placeholder stay fully crisp** — only the plate's own tone fades, never the content sitting on it. **No title header** above the list — the active group is already named in the ring. **Empty feeds carry no toolbar** — only the suggested-action rows (assist rows, below).
- **Flat scroll-driven list, no 3D (smith 2026-07-11, #2382 — see §6's reversal history above).** The active feed is a **scroll-driven vertical list** below the ring (**edge-to-edge — full width, only minimal side gutters; never a narrow centred column**): rows **fade by opacity and the bottom-line's width alone** as they recede from the scrollport-centre «зараз» row (full opacity, take-lit). No `rotateX`, `scale`, or `perspective` — those distorted real content across two prior tuning passes (#1943, #2372). CSS scroll-timeline (`animation-timeline: view(block)`, `cover 0%..100%`). `@supports not (animation-timeline: view())` → the same flat, evenly-lit list with the animation simply disabled (progressive enhancement has nothing left to fall back from).
- **Ordering & focus:** time flows **top→bottom — upcoming/future above, history below**. The focus is the **single «зараз» item** (the one nearest *now*), sitting at the **scroll centre** when the list opens; items extend **both upward (future) and downward (past)** away from it — *not* a top-anchored list that only recedes downward. The **«зараз» row** reads by its **take-lit + converging bottom border** and the drum's full-size, full-contrast centre (§6). The drum **fills the column height** top→bottom (rows distribute across the cylinder — **never clumped in the middle with empty top/bottom**). An **empty** feed shows role-contextual **assist rows on the same drum** — they *are* the feed, so an empty feed reads like a populated one (no special blank layout, no centred assist block — §6); a **sparse but non-empty** feed shows its real rows and, past the threshold, the **«в календар»** terminus as its finite tail — end-of-feed is terminus-only, never a filler card (#1955). **Future ≠ completed:** past items are desaturated and carry a **✓ зроблено** + the **attendance** count (who came), not the booked ratio. History ends with a **«в календар»** terminus, not infinite scroll.
- **Lines only.** Each item is expressed by a **BOTTOM BORDER** (`--line-1`) — no frame, no card — whose **width converges as the row recedes** (the drum's foreshortening) and lights to the take line + glow at «зараз». The **horizontal ring** separates its labels with **visible vertical stripe separators** (`--sumi-4`, a **fixed px height** — a `%` height collapses to `0` on the auto-height flex bar, the long-standing reason they were invisible).
- **Empty feed → a suggested action** (assist — the feed offers what is relevant in it when it has nothing; future: prediction), never a blank state.
- **The gallery (profile) is the same drum, horizontal** — centre tile in focus. The vertical стрічка and the horizontal gallery now share the drum treatment (the 2026-07-07 flat interlude is over).
- `prefers-reduced-motion` → the drum flattens to an evenly-lit static list (no depth/parallax); the gallery drum flattens to a plain strip.

## 6b. Master-detail & nested create-menu (drill-in law)

- **Every feed-row drill-in — item-open or a nested menu — uses the same `FlowMasterDetail` component** (`Master`/`Detail` render fragments, `DetailOpen` bool, `Sheet` bool). **Narrow (mobile) → bottom sheet** (`Sheet="true"`): the sheet rises over the **dimmed** master list, which stays visible underneath (never fully replaced — the user keeps spatial context). **Wide (desktop) → side-by-side detail pane** beside the master list; **the ring stays full-width above the split** (§6a) — it is never squeezed to fit next to the pane. This is a **CSS breakpoint, never `if (IsMobile)`** — one component, two layouts.
- **Detail content is the event, actions on the contextual nav-dock.** The item-open detail (`EventDetail`, #2004) renders the event — focus = the teacher's name, class as sub-line, time · hall · capacity meter · **price(UAH)** · booking state. Its **booking actions morph the persistent nav-dock** rather than growing an inline button row: while a detail is open the dock replaces Стрічка·Календар·Профіль with **«Закрити» + the state action** (Записатися / Долучитись / Скасувати), re-entered on every state change and exited on dispose (`ShellDockState`). This is the same detail on the feed (`pages/me/feed`) and the calendar (§5, #2245) — one component, one action surface.
- **Nested create-menu.** A creator feed (teacher/host) carries a **«Додати подію» assist row** in the stream (not a toolbar button). Activating it opens a **second-level `FlowMasterDetail` drill-in** — same sheet/pane law — listing the event types (Заняття · Серія занять · Майстер-клас, **role-specific**: host adds «зал + викладач», teacher omits it) as **assist rows**. Picking a type proceeds to that type's create flow. The calendar reuses the identical pattern (§5): pick a date → that date's events as feed rows + a «Додати подію» assist row → the same nested menu, with the date pre-set.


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
