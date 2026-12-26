# Component Canon — display rules for controls, components, icons, avatars

Trace IDs: TRC-UI-CONTROLS-001 · TRC-UI-LIGHTNESS-001 · TRC-FEED-VOCAB-001 · TRC-AVATAR-001 · TRC-ICON-ADAPTER-001
Related: #1414, #1537

The single authoritative reference for **how a FlowOS control/component looks and behaves**. Derived from the эталон docs in `docs/product/` (the TRC-* above) — where this doc and a mockup disagree, the эталон wins; where the эталon is silent, this doc is the rule. Builders read this before touching `src/Web/**` UI.

**The former `docs/ui/brand-assets/` folder has been removed** (2026-07-07); its favicon/brand-mark source assets now live under [`components/FlowWordmark/brand/`](components/FlowWordmark/brand/) (`brand/favicon/`, `brand/wordmark-mono.svg`) — see `page-canon.md`'s header note. The illustrations below are historical and not kept in sync; prefer this doc + the per-page/component `mockup.html` files as the actual source of truth.

**Visual canon (illustrations, historical — see note above):** the per-component mockups (`FlowLineField` / `FlowSelect` / `FlowCreatePanel` — §2/§4a, controls + states; the old `controls-showcase.html` is removed), `components/FlowIcon/mockup.html` + `components/FlowAvatar/mockup.html` (icons + avatars), `docs/ui/pages/me/feed/mockup.html` (feed-item — flat scroll list, no 3D, §6a), `docs/ui/pages/calendar/mockup.html` (calendar — ratified; the old `15-calendar.html` is retired), `components/FlowAvatar/mockup.html` (avatar aura), the auth render. Tokens: `src/Web/FlowOS.Web.UI/wwwroot/css/radzen-theme.css` (`:root`) — see also `washi-tokens` in the `frontend-ux` skill.

---


> **Slug fields — DEC-414 (owner 2026-11-17):** an address is never an empty field to type first. It is derived from the name by the one shared transliteration, follows the name until edited, and shows as a row «Адреса сторінки · flowos.in.ua/…/<slug> · вільна ✓ ›» that opens the field on tap — by itself only when the derived address cannot be used, with the reason and a free suggestion.

## 0. The two load-bearing laws
> **D13 (DEC-202, owner 2026-10-12) — layers over content are glass; a solid fill is used nowhere.** Everything that lies over content (dock, sheets, FAB, fan, popovers) is a translucent surface tone + `backdrop-filter: blur(18px) saturate(1.15)` + a 1px border + a soft shadow (values: *D13 glass and gradient values* in §9 below). **Law 2's «no `box-shadow` for depth» governs zones in the page's flow; a layer over content carries the soft shadow of the glass rule.** The «Consequence: no fills» note below stands and is **extended**: the named exception §3a is withdrawn (primary actions are tinted glass, §3).


1. **Lines, not boxes (TRC-UI-CONTROLS-001).** A control is expressed by a line where adjacency requires one — never a frame around a control for its own sake. The line is **alive**: state is the line's behaviour (a field's underline grows `scaleX 0→1`; a feed-item's **bottom border lights up to the take line** at the «зараз» focus), held as a controlled value (state / CSS var), not a static `border`. A line may carry **minimal glow** by depth (raised → faint glow on the line); soft volume by light, not by form.

2. **Boundaries by tone, like VS Code (TRC-UI-LIGHTNESS-001).** Zones/planes are separated by a **quiet step of tone**, never by a divider line, frame, or drop-shadow. Ladder: `--paper-deep → --paper → --paper-1 → --paper-2 → --sel / --take-lo`. **No `box-shadow` for depth, no inner borders.** The only permitted decorative line is the focus underline. Translucent/raised surfaces use **frosted glass** (translucency + `backdrop-filter: blur`), not shadow. Curved edges/auras = tonal gradients, never strokes. **Contrast floor:** decoration may dissolve; structure is a soft step; **content & actions always hold full contrast** (deepen tone on weak screens, never add a line).

> Consequence: **no fills.** A solid `--take` fill подложка is not used on controls. Primary/confirm = lit text + take-line + glow (see Buttons). Status/selection = tonal plane or coloured text, not a filled pill. Two named exceptions exist, and each is narrow: the choice chip (§0a) and the public-surface primary (§3a).

3. **Lines and tone, not cards (the default for everything).** Any **list, suggestion, empty-state, or grouped content** is a **feed list** — plain tonal line-rows separated by hairlines, carrying an alive **bottom-border line that lights at the «зараз» focus** (§6, §6a) — **never stacked rounded boxes/cards**. *(The vertical стрічка renders these line-rows as a **scroll-driven flat list** — flat again smith 2026-07-11, #2382, see §6a's reversal history: it never adds frames; rows stay lines, not boxes, and recede by opacity + line-width alone, no 3D. The **horizontal gallery** still uses its own scale-based barrel — a separate mechanism, untouched by #2382; do not assume the two are in sync until someone verifies the gallery too. Other lists — settings, pickers — are the flat line-row form of the same law.)* A rounded `--paper-1` plane is reserved for the **dock / FlowPlate button-group** and the **Guide strip** only; it is never a content card. **Empty/sparse feeds carry no special blank layout** — **assist rows continue the same list** (§6a) to fill the column, so an empty feed and a full feed look identical. New surface, unsure how to render it? **Lines + tone. If you reach for a box, stop.** Canonical render: `docs/ui/pages/me/feed/mockup.html` (flat scroll list, §6a). **[`docs/ui/pages/workspace/spec.md`](pages/workspace/spec.md)** is the one other surface with a rounded `--paper-1` fill (squircle tiles) — it is a **button group** (an app-launcher grid), the same category as the dock/`FlowPlate` this law already names, not a second exception invented for it.

## 0a. Named exception — choice controls (`OptionPicker`, TS-001, owner ruling 2026-09-17)

**§0's "no fills" consequence is suspended for ONE category: a control whose whole job is picking
one value from a small, enumerable set (a chip).** This is a named, dated exception — not a
retraction of §0, which stays the law for everything else (buttons, status, lists, cards). It exists
because the alternative this exception replaces was worse in a way §0 itself cannot see: a native
`<select>`/`FlowSelect` on touch sizes to its own content (`width` unset on `.fs-native`, browser
default `shrink-to-fit`), so four selects in one column drew four different right edges, and picking
a longer option label visibly resized the tap target mid-interaction — measured live on
`/admin/schedule/new`'s redesigned block layout (#5844 follow-up), not theorised.

**What changed, concretely:** `OptionPicker<TValue>` (see [`components/OptionPicker/`](components/OptionPicker/spec.md))
replaces `FlowSelect` as the canonical choice control. Its **Inline** mode, **from four radios up**
(#6727, owner ruling 2026-10-01 — two or three speak §2's Segment language instead, with no fill at
all, so the exception below does not reach them), renders `.opt-chip` —
border + a **filled** `--take-lo` background + `--take` border on selection — which is a real,
deliberate fill on a control, the exact shape §0.2 names as forbidden ("Status/selection = tonal
plane or coloured text, not a filled pill"). **This is that pill**, ratified for this one case
because §0's own "coloured text" alternative does not solve the widths-and-jitter problem a chip's
fixed geometry does. Its **Sheet** mode keeps §2's line + chevron trigger (unchanged law) and opens a
native `<dialog>` — no new visual language there. Its **Static** mode (one option — nothing to pick)
renders the existing "label: value · Змінити" idiom (§4a's own Місткість override), not a control at
all.

**Scope of the exception — narrow, by construction:** it covers `OptionPicker`'s own `.opt-chip`
class alone. It does not license a filled pill anywhere else (buttons stay §3 NO-fill, status stays
dot+text, feed rows stay line-lit) — a filled control found outside `OptionPicker` is still the §0
violation it always was. `FlowSelect` is retired as the primitive for a NEW choice field; existing
call sites migrate to `OptionPicker` (tracked per surface, not a single flag-day rewrite — see the
component spec's own migration note).

**The action pill is a third, board-drawn case (#10149).** The tinted pill that ends a «Потребує дії» row (`.na-pill`) and a «Події» row (`.mn-pill`) — «Відмітити», «Обрати новий час», «Взяти місце», «Нагадати» — is drawn by the boards `Inbox`, `Actual`, `ActualMovedPending` (D52-R15) with a stronger tint than `--take-lo` / `--take`: light `rgba(110,140,74,.24)` fill, 1px `rgba(88,115,58,.6)` line; dark (`InboxDark`, `ActualDark`) `rgba(159,187,124,.24)` / `.62`. The boards win (AGENTS.md → board-index hard gate), so the tint lives in its own tokens `--take-pill-bg` / `--take-pill-line` (`radzen-theme.css`, both themes) and the global `--take-lo` / `--take` stay as every other surface draws them. Same narrow scope: these two classes alone.

---

## 1. Press / interaction model

- **Press acts on the VISIBLE shape, not on the cell** (owner 03.11, #9435): a control with a drawn shape (pill, round key, filled button, segment chip) answers inside that shape — the tone of the pill, `--glyph-press` in a round key; a control with none (dock key, rail key, header icon, account-menu item, text button) draws NO plane, its content sinks `1–1.5px` and that is all. **List rows keep their tone** (a feed row, «Потребує дії», `AssistRow`, a calendar day, people rows, `FlowListRow`, `FlowClassRow`): a row is a visible band between two lines. No system tap flash (`-webkit-tap-highlight-color: transparent` on `html`). No shadow, no frame; **separators do not move**.
- Every interactive element implements: default · hover · focus-visible · active · disabled (+ loading where async). `prefers-reduced-motion` → alive lines/animations become static. Touch target ≥ 44px hit-area (48px primary). Body/input ≥ 16px on mobile (no iOS auto-zoom).

## 1a. Hover is pointer-only; touch gets the press (#4053, owner ruling 2026-08-13)

**Every `:hover` rule in `src/Web` is wrapped in `@media (hover: hover)`. No exceptions, no per-rule
judgement.** The row above has listed hover among the five states since the canon existed and said
nothing about what hover *means* on a device that cannot hover — which is the majority of this app's
traffic. It means this:

- **Hover is a refinement for a pointer that can rest somewhere without committing.** A touch device
  has no such gesture, so hover is not a state it has. `:active` — §1's sunken key — is the state a
  finger produces, and it is what a touch surface gets.
- **A hover rule may never be an element's only feedback**, because the guard removes it entirely on
  touch. Guarding a control that has no `:active` does not fix a lie; it makes the control inert. The
  two halves are one rule: **guard the hover, write the press.**
- **`@media (hover: none)` is not the inverse and does not substitute.** Use the positive guard; it
  composes with the rest of the file and it is the form the enforcement check greps for.

**Why mechanical rather than per-rule.** On touch, `:hover` *latches* on the tapped element until the
next tap elsewhere. The narrow version of this ruling — *guard only the rules that paint a value the
surface uses to mean something* — was rejected: it decides nothing a reviewer can check, and this
canon has already watched that shape decay once (§4's scrollbar row was honoured by four hand-copied
blocks and nowhere else, with the hover half in none of them, until #3355). A rule stated as "wrap
every `:hover`" is greppable; a rule stated as "wrap the meaningful ones" is a preference.

**What the latch actually costs, measured.** The feed's «зараз» focus is a *law of the row list*
(§0.1, §6a), not a decoration — the lit bottom-border says *this row is now*. A feed row opens its
detail **in place** (§6b, no navigation), so an unguarded hover leaves the tapped row lit at the full
focus values behind the sheet and after it closes: a second row claiming to be «зараз». That is a
false statement about state, not a cosmetic residue, and it is why this is a canon question rather
than one stylesheet's patch.

**The state of the app when this was ruled** (2026-08-13, `src/Web`, excluding `obj/`): **170 `:hover`
occurrences across 62 files; zero `@media (hover: hover)` anywhere**; `:hover` was unguarded in every
one of them, including `FlowCard`'s `.fc-open` chevron tint (#3987) and the feed's focus line (#4047).
Against that, **19 `:active` occurrences total, and 52 of the 62 hover-carrying files had no `:active`
at all** — so the latching hover was, in practice, the only tap feedback most controls had. The
`:active` half is therefore **phased**: this ruling lands the guard app-wide together with the press
for every control the guard would otherwise leave dark, and the remaining §1 press coverage is tracked
separately. A guard shipped without that pairing would trade a lie for silence.

**Verification — the guard is measurable, and the obvious instrument is a no-op.** A rule that nobody
can measure is how #3997 shipped dead for months, so the ruling carries its own probe. CDP
`Emulation.setEmulatedMedia` **accepts** `{name:'hover',value:'hover'}` and **silently ignores it** —
measured 2026-08-13, with `prefers-color-scheme=dark` flipping through the identical call as the
control, and a bogus feature name accepted just as quietly (so "no protocol error" proves nothing on
its own). The lever that works is a **launch flag** on the Chrome container:
`--blink-settings=primaryHoverType=2,availableHoverTypes=2,primaryPointerType=4,availablePointerTypes=4`,
under which `(hover: hover)` matches and a guarded rule fires on a real CDP mouse-move, while the
default container leaves it dead. Both configurations and the `--hover=` assertion flag are documented
in the `verify` skill; **a screenshot run that does not assert which of the two it is talking to is
not evidence about a hover rule.**

---

## 2. Fields & selection
> **D13-W5 (DEC-204) — the form-control vocabulary has three types and no pills.** A single choice of 2–4 short options → an **underlined segment** (organiser, format, duration, repeat, date strip). A value from a long list → a **pick row** «label · value · ›» (type, discipline, start, teacher, hall). On/off → a **switch**. Pill chips remain only for multiple choice in filter cards.


| Control | Rule |
|---|---|
| **Line field** (`FlowLineField`) | Bottom line only, **no box**. Floating label (`:not(:placeholder-shown)` / `:focus`, not `:valid`). On focus the take underline grows `scaleX 0→1` from centre + minimal glow. Resting line = `1px --line` (quiet); never a heavy 1.5px `--line-1` slab. **Search** = same field with a leading line-icon. **Error** = line + label in `--err` + message; **disabled** = dashed line and muted ink, the reason in words beside it, no opacity on the whole control, no interaction (D41-S4, DEC-333, #8472). Input ≥ 16px. |
| **Select** | Line + chevron, no box; label small above. **The no-box rule reaches into the native dropdown, so the popup needs its own colours:** Chromium paints a native select's popup from the owner element's **used `background-color`**, and a control stripped to a line has a transparent one — which lands a white plate under dark-theme text, narrower than the field (Chromium sizes it to the content box). `color-scheme` is declared and correct; it is not what this popup reads. The global `select option { background-color: var(--paper-1); color: var(--sumi) }` in `radzen-theme.css` is therefore load-bearing, not decoration — **deleting it re-breaks every native select in the product at once**, and it is deliberately on `option` rather than on `select`, because an opaque background on the control IS the box this row forbids (#5150, photographed on Chrome 152). |
| **`OptionPicker<TValue>`** (TS-001, §0a) | The choice-control primitive for every field — **`FlowSelect`/`.select-row`/`--select-w` are fully retired** (#5848 migrated the last call site; `--select-w`'s own 240px never applied to the NATIVE `<select>` a touch device actually showed, which is the defect this primitive replaces the whole row-grouping scheme to fix). Full contract: [`components/OptionPicker/spec.md`](components/OptionPicker/spec.md). One line here: presentation (Static/Inline/Sheet) is **derived from option count**, never chosen per call site, and every mode is `width:100%` — a control's footprint never depends on which value is selected. Several `OptionPicker`s in the same row group into a plain `.op-row` (`display:flex; flex-wrap:wrap; gap: var(--space-4)`) rather than each occupying its own full-width line — every child is already `width:100%`, so unlike the retired `--select-w` row this needs no fixed per-control width to keep right edges aligned. |
| **Time field** (`FlowTimeField`) | **Always 24-hour.** A line + chevron trigger showing `HH:MM` (`—:—` while empty), ≥44px (§1); pressing it opens the **15-minute chips** (D47-P3, boards `TimePhone`, `DateTimeDesk`, `PickerRules`; #10828 layer 3d-1): below 1024px a **sheet** (`Скасувати · Час · Готово`, the parts of the day **Ранок · День · Вечір** and the chips four to a row, a chip is a draft that `Готово` applies, `Ввести інший час` types the rest); from 1024px a **popover** under the field — a combobox where the person types digits (`1900` → `19:00`) and the list narrows, typing wins (D52-D1: a window never opens a window). `MinuteStep` decides which quarter hours exist (30 → `:00 :30`, 60 → `:00`); a minute the step cannot represent is refused with its reason under the field. What the hall has taken is shown by `Busy` and `DurationMinutes` (#10828 layer 3d-3): a taken chip — taken on ANY of a series' days — is struck through and dashed, pressing it chooses nothing and a line under the chips names the days («Зайнято 2 з 6 днів: …»); a chip a class of the chosen length would run into is toned and says into what; **Вечір** begins at the host's «Вечір з» (`EveningFromMinutes`, 17:00 without one) and **Ранок** runs to 12:00; a typed time inside a taken stretch is refused with the stretch named. Only a caller that knows the hall passes it (the create-class wizard's step «Коли»). **Never a native `<input type="time">` and never a native `<select>` pair**, on any form factor: the input's 12h/24h form follows the *browser's UI locale*, which the app cannot set (verified live against `uk-UA`/`uk`/`en-GB`/`de`, #3301, found again on the quiet-hours rows #3421), and a select pair made the person scroll a 24- then 60-row browser-drawn list that the app could not style (#5150/#5151, #6827). Every cell is our text, which is what guarantees 24h. This is correctness, not style: `10:00 PM` misread as `10:00` sets a window twelve hours wrong and nothing surfaces the error. |
| **Checkbox / radio** | Native, `accent-color: --take`. No custom box chrome. |
| **Switch** | Track = tone (`--paper-deep` off / `--take-lo` on); knob = tone (`--sumi-4` → `--take`). No fill slab. |
| **Chips** (multi-select) | **No per-chip подложка** — a tonal plane is reserved for *button groups* (dock-plate, FlowPlate→menu), never one fill per control. Unselected = plain text (a tap target, no box); selected = tonal plane + text **in the item's semantic colour**. Still the pattern for a short, always-visible, non-discipline multi-select inline in a form (`component-canon.md` §4a — e.g. a client/membership record's optional discipline tags shown as a summary, not a picker). For the discipline **picker** surfaces themselves (settings, onboarding, gate), see **Discipline multiselect** below — `DisciplinePicker` is deleted (#2469) and no longer the reference implementation. **Not the same law as `OptionPicker`'s `.opt-chip` (§0a)** — this row governs a plain-text/tonal MULTI-select tag; `OptionPicker` is a bordered-and-filled SINGLE-select control, the named §0a exception. Do not cite this row to justify a fill on a multi-select chip, and do not cite §0a to justify one here. |
| **Discipline multiselect** (`DisciplineMultiSelect`, #4104) | **Trigger = the canon Select shape** (line + chevron, small label above, **no box** — §0's flatten law applies here same as anywhere else; a bordered input-with-floating-label chrome, however common elsewhere, is not this system's language). Clicking the trigger opens a **panel** using the same no-JS-interop idiom as `FlowAccountMenu`/`CreateMenu` (§6b): a bool flips, an invisible full-viewport catch-click + Escape + re-clicking the trigger all close it — no portaling, no new stacking-context sheet. **Panel contents, top to bottom:** an optional line-field search (reused from the old `DisciplineChips` toolbar) when the list is long; a **«Обрати всі» select-all row** with a **native tri-state checkbox** (`accent-color: --take` per this section's Checkbox row — all/none/indeterminate, `indeterminate` set via the DOM property, HTML has no attribute for it); then **one row per discipline, ordered by taxonomy `Element`**. ~~**A discipline row is NOT a checkbox row**~~ **SUPERSEDED (#4118, owner ruling 2026-08-15).** The 2026-08-14 scoping ruling below is kept for its history but no longer holds: a discipline row is now a `FlowCheckbox` (native input, `accent-color: --take`, same idiom as select-all) plus a small **element-identity dot** (`.dms-dot`, ~8px circle, the raw `--wood/--fire/--earth/--metal/--water` token) before the name — not the element-toned plane + check glyph described below. The dot is decorative and carries no text, so #3595's AA-contrast `-ink`-twin requirement (written for *label* text) does not apply to it; the base tone alone clears the 3:1 non-text-contrast threshold. The **element is still never spelled out in words** — the dot's colour is the only signal, same as before. Select-all's own tri-state checkbox is unchanged; every row now shares its checkbox idiom instead of using a separate one. **`Cloud` mode (#7150, owner ruling 2026-10-07).** On the teacher and student discipline *settings* pages only, the checkbox list gives way to a **tag cloud** — wrapping toggle tags following this section's **Chips** row law (selected = element-toned plane + `-ink` label + check glyph, ≥44px hit area, `aria-pressed`; unselected = plain text + dot **plus, as a recorded TRIAL, a thin `--line` border** — a deviation from this section's no-box rule, owner 2026-10-07, reverts with one declaration) — for compactness; this supersedes the 2026-08-15 «rows ARE checkbox rows» ruling for those two pages, and `Dropdown`/`Inline` consumers keep the checkbox rows. Full rule and what it must keep from the chips' own fixes: `docs/ui/components/DisciplineMultiSelect/spec.md` → *Cloud mode*. **Capped selection (`MaxSelected`, #5318).** A personal-role consumer (settings, gate — never studio/admin taxonomy) may pass a cap: select-all is replaced by a live `N / Max` count, a not-yet-selected row disables once the cap is reached (with a `title` stating why), and a note states the limit below the list. **The panel has a floor width, and it scrolls in ONE axis (#5475).** The control's root carries `min-width: min(280px, 100%)` and the panel's row list an explicit `overflow-x: hidden` — because both defaults fail here and neither failure is authored anywhere. A `.dms` with no width, placed as a **flex item** (`PractitionerDirectoryPage`'s filter row), sizes to `max-content`, and its widest content is not the trigger's value but the **uppercase label above it** — 152px on every viewport, panel included, since the panel is pinned `left:0;right:0` to that root. And a box that declares `overflow-y:auto` alone has its other axis computed from `visible` to `auto` by CSS, so the horizontal scrollbar nobody wrote appears the moment one name is wider than the box. **A filter panel may never be narrower than one of its own option rows**; a long name wraps (`overflow-wrap: anywhere` on the name) rather than opening a second scroll axis.
  <br><br>*Original 2026-08-14 ruling, superseded above:* it kept the existing element-colour law verbatim (resolving the `DisciplineMultiSelect` vs native-checkbox conflict raised at scoping): unselected = plain tonal-free row + name; selected = the row **tones in its element colour** (`--wood/--fire/--earth/--metal/--water`, label in the `-ink` twin per #3595) **+ a trailing check glyph** (not a checkbox input) — identical visual law to the `Chips` row above and to the retired `.ob-disc-row`, just hosted inside a dropdown panel instead of a flat wrap or an always-open list. |
| **Segment** | **Also the shape of an `OptionPicker` with 2–3 radios** (#6727, owner ruling 2026-10-01): equal columns across the field, labels wrap inside their column — no threshold, no fallback to chips — and the same active label and line as below; from the fourth radio it is chips (§0a). Active label = **`--take-ink` bold + minimal glow** (`text-shadow: 0 0 8px var(--take-glow)`) — the same active-cell text language `FlowRing` uses (§6a, `.fr-active-label`) — never a filled pill (#6340, reconciling the two). The **moving line** (spring) stays underneath as the control's POSITIONAL cue: unlike the ring, a segment does not recentre itself on selection, so the line is the non-colour channel a low-vision or colour-deficient reader tracks (WCAG 1.4.1) — it is unaffected by this change and stays `--take`. Centre hairline divider; if the divider sits on the semantic axis (page centre) → `grid: 1fr auto 1fr`, divider centred. No solid base line unless adjacency requires it. |
| **Tabs** | Same law as **Segment** above, and today the same component: active tab label = `--take-ink` bold + minimal glow; the underline (`--take`) stays as the positional cue and slides between tabs. `FlowSegmented` is the shipped implementation of both this row and Segment (see its spec.md) — there is one active-tab visual language, not two. |
| **Stepper / slider** | Stepper: `− value +`, ghost keys. Slider: line track (`--line-1`) + take fill + take handle (tone dot). |

## 3. Buttons (NO fill)
> **D13-L6 (DEC-202).** The **main action is tinted glass**: green (`--take`) ≈40% + `blur(14px)` + a 1px light border. A solid fill is not used anywhere — neutral glass and a fill were rejected. Active states: a dock key — a light underlay (`ink` 7%); a FAB with an active narrowing — glass + a 1.5px green outline (not a dark circle).


- **Primary / confirm = take-coloured text, NORMAL weight, NO glow** (smith, this session) — the take **colour alone** marks the primary. **No bold, no `text-shadow` glow, no fill, no underline.** Distinguished from secondary/ghost purely by the take colour. (Supersedes the earlier "lit key = take bold text + glow + underline" — the green bold text was rejected.) **This is button-specific, not a general rule** — §2's Segment/Tabs rows deliberately carry the take-ink bold+glow language `FlowRing` §6a uses (owner ruling, #6340): a button's colour answers *which action is primary*, one-shot; a tab/segment's colour answers *which one is currently selected*, a persisted state the ring, the segmented control and a feed row all need to say in one voice. Do not cite this section against §2, and do not cite §2 to reopen this one. Press = sunken (panel-through).
- **Dock-plate keys** (`FlowDock` / `FlowPlate`): keys on a grouping plate, **no fill**; the accent (confirm) key stands out by **take colour only** (same weight as its neighbours — no bold/glow). Vertical hairline slits between keys (static, fading to the ends). The plate is a tonal plane (`--paper-1`), not a shadowed island. Press = sunken; slits don't move.
- **Ghost / secondary** = transparent, `--sumi-2`; tone-on-press only.
- One primary action per surface; everything else is secondary/ghost.

### 3a. Named exception — the filled public primary (owner ruling 2026-09-30, #6670)
> **Superseded by DEC-202 (D13-L6, owner 2026-10-12): the filled public primary is replaced by tinted glass; this exception is withdrawn.** The text below is kept as the record of #6670.


**On a public marketing surface the ONE primary action may be a filled key.** Inside the
authenticated app §3 above is unchanged and stays the law. This is a named, dated exception of the
same kind as §0a, not a retraction of §3.

**Why this reopens §3, and on what evidence.** #5859 refused a filled landing primary and recorded
that §3 should be reopened only on a click-through count (`pages/index/spec.md` → *What was
refused*). This exception reopens it on different evidence: an external web designer's review of the
landing, forwarded by the owner on 2026-09-30. The review said the buttons do not look like buttons,
and that it is unclear what a click does or which action comes first. The owner ruled on that
review directly. **Do not cite #3513 or #5859 against this section.** They record the state before
the ruling, and the index spec marks the refusal as superseded. The reason for the split is the
audience. An authenticated user knows the take-coloured text key from a few seconds of using the
app. An anonymous visitor has not learned that language, and on a page they are deciding whether to
trust, a key that does not read as a key costs the click.

**Which surfaces.** The exception covers a surface under `LandingLayout` whose job is to convert a
visitor, and whose primary action is a single button-shaped key:

| Surface | Filled key |
|---|---|
| `/` (`Home`) | the hero primary, and the same action repeated in the closing block. It is one action shown twice, not a second primary |
| `/pricing`, `/bring-flowos` | the page's one sign-up primary, when its spec names one |
| `/practitioners` | **none.** The page primary is opening a row (#4966). A filled «Create a profile» would push a visitor who is looking for a teacher towards registering as one. The exception allows at most one filled key; it does not require one |
| `/p/*`, `/s/*` and the booking/purchase/conversion forms | **not covered.** Their persistent action is §4a's standalone foot-action dock (#5452, #2635). Extending the fill there needs that page's spec to rule it, not this row |
| the booking widget (`/embed/s/{Slug}`, ADR-0024) | the sheet's one confirm key per step, and the trigger on the studio's site — **filled with the studio's own colour**, not `--key-fill` (owner ruling 2026-10-10, #7248). Its page spec rules it, as the row above requires. Not glass: the fill is opaque, and its label ink is whichever of `#ebe2cf` / `#181712` holds 4.5:1 on it; a colour where neither does is refused when the studio saves it (`components/BookingWidgetSettings/spec.md`) |
| header nav («Почати», «Увійти») | **not covered.** A nav row is siblings of equal rank, not a primary |

**The material is glass (owner ruling 2026-09-30, #6688).** On staging after #6672, the hero showed three
keys and only one had a plate, so the two role entries did not read as keys. The keys on a §3a surface are
therefore frosted glass: a translucent plane with a `blur(10px)` backdrop, the nav dock's own treatment.
The primary is the same glass tinted green. The two differ in colour only, not in shape or size. The
glass is lighter than the nav dock's `--dock`: measured on the flat hero, `--dock` separates from `--paper`
by 1.09:1 in light and 1.11:1 in dark, and the owner chose the lighter frost from a three-way mock.

**Glass must be visible in dark (#6693, owner review 2026-09-30).** The dark `--key-glass` is
`rgba(238,229,211,.16)` (hover `.24`). At .065 it separated from `--paper` by ~1.05:1 and the secondary keys
looked like links. Any future change to these tokens is measured against the real page background in both themes.

**Public header controls (#6693).** A `LandingLayout` bar carries a language switcher (`Separated`, `EN | UA`)
and a theme toggle at its end. This is chrome, not a §3a key: no fill, no glass.

**One lit key per surface.** Every other key on the surface is a glass key (`--key-glass`), with its
label in `--sumi` (#6693: `--sumi-2` fell to 3.6:1 on the denser dark glass). A second audience's entry (learn, host — #6672) is a labelled secondary, never a
second green key. §4's full-width ban still applies: every key sizes to its label and is never
`display:block` or stretched to the column.

**One token set, shared with the consent notice.** The consent notice's «Прийняти всі» (§12) was
the only filled key on these pages before this ruling. The landing primary and the notice primary
read the same tokens. The exception defines one set rather than adding a second one:

| Token | Value | Measured contrast |
|---|---|---|
| `--take-glass` | `color-mix(in srgb, var(--take) 40%, transparent)` + `blur(14px)` + a 1px light border (#7310, D13-L6; was `--key-fill`, `--take-hi` at 78%, #6688) | label `--take-glass-ink` (`--sumi`): measured live, see the PR |
| `--take-glass-ink` | `var(--sumi)` | — |
| `--take-glass-hover` | `--take` at 54%, denser glass | as above |
| `--key-glass` | light `rgba(255,255,255,.25)` · dark `rgba(238,229,211,.065)` (#6688) | `--sumi-2` label: light 6.47:1, dark 6.25:1 |
| `--key-glass-hover` | light `rgba(255,255,255,.40)` · dark `rgba(238,229,211,.10)` | `--sumi-2` label: light 6.77:1, dark 5.68:1 |

Contrast is measured with the glass composited over `--paper`, the surface these keys sit on. A glass
key placed over anything darker (light theme) or lighter (dark theme) than `--paper` must be measured
again, because the plate takes its tone from what is behind it.

**The tint is `--take-hi`, not `--take`, because `--take` fails AA.** The label sits on the fill, and
`--ink-on-take` on `--take` is 3.70:1 in light, below the 4.5:1 text floor. On `--take-hi` it is
4.71:1. The same reason rules out §1's `--key-press` darkening for hover and press, which would move
the light-theme fill towards `--take`. Since #6688 the hover makes the glass denser (78% → 88% tint)
instead of darkening it. That moves the plate towards `--take-hi` itself, which is the 4.71:1 floor above,
and at 88% it holds 5.43:1 (light) and 6.54:1 (dark).

**States and geometry:**

- **Rest:** `--take-glass` background with `backdrop-filter: blur(10px)` (plus the `-webkit-` prefix),
  `--take-glass-ink` label, font weight **500**. Zen Kaku Gothic
  Antique has 400/500/700 only, so a declared 600 renders as 700 (measured in #5858). No
  `text-shadow`, no underline, no border.
- **Hover** (inside `@media (hover: hover)`, §1a): `--take-glass-hover`.
- **Press:** `--take-glass-hover` plus a 1px sink (`transform: translateY(1px)`). This is §1's sunken
  key, expressed by the denser glass rather than a darker overlay, for the contrast reason above.
- **Glass keys (the secondaries):** the same geometry, blur, weight, focus ring and sink. The plate is
  `--key-glass` at rest and `--key-glass-hover` on hover and press, and the label is `--sumi-2`.
- **Focus-visible:** `2px solid var(--take)` outline, 2px offset. That is 3.60:1 (light) and 6.49:1
  (dark) against `--paper`, above the 3:1 non-text floor.
- **Disabled:** none. A public primary is a link, and a link has no disabled state. A surface that
  cannot offer the action does not render the key.
- **Geometry:** `min-height: 48px` (§1's primary size), padding `12px 20px`, radius `var(--r-sm)`,
  width set by the label. A trailing glyph (the hero chevron, #4738) inherits `--take-glass-ink`.
- **The plate edge is not a contrast claim.** Neither the green plate nor the glass plate reaches 3:1
  against `--paper`. A key is identified by its label, which holds AA on every plate above, so the plate
  edge carries no information a reader must find. Nobody should raise this to 3:1 by adding a border; §0.2 forbids the line.

The CSS lives in the implementation task (#6672), which adds the tokens to `radzen-theme.css`, adds
`.lp-btn-fill` (`app.css`) for the landing's filled key and moves `.cc-key-primary` onto them.
`.lp-btn-primary` stays §3's take-ink text key: it is the header's «Почати», which this section does
not cover. This section was written before that code, spec-first. #6688 moves the tokens to glass,
adds `--key-glass`/`--key-glass-hover`, and adds `.lp-btn-glass` for the role entries in place of
`.lp-btn-ghost`.

## 3c. Error-screen pill — the board's pair (owner ruling 2026-10-24, #8431)

The full-width pill on `/error/403`, `/error/404` and `/error/500` is drawn on the boards as
`#58733a` behind `#f9f5ee` (4.9:1). **The board wins over the `--take-dark` / `--ink-on-take` pair
here** (decision of 2026-10-21: the board is the only visual source), so in the light theme the pill
uses `--cta-fill` / `--cta-ink`, defined in `radzen-theme.css`. The boards draw no dark theme, so
there the pair falls back to `--take-dark` / `--ink-on-take`. The tokens are scoped to these screens;
every other filled take surface keeps the pair above.

## 3b. Key-row overflow (#6835, owner request + ruling 2026-10-02)

A **key row** — equal keys, glyph over caption, hairline between — never wraps to a second line of its own accord. When its keys do not fit one line it steps down a fixed ladder, by the row's own width:

1. **Full** — glyph + caption on every key.
2. **Icon-only** — the captions hide on **all keys at once** (never mixed, never one by one); keys stay one line and keep a **≥ 44px hit area** (§1) and their accessible name.
3. **Grouped** — if even bare keys do not fit, the keys that may hide split into **equal groups** (9 where 6 fit → 5 + 4, not 6 + 3); the row shows the first group and a toggle (≥ 44px, `aria-expanded`, a named count, present only when something is hidden) that reveals the rest.

An action of the surface that sits in the row (the public plate's Follow and Share) is **pinned**: it never hides and keeps its name when its caption does. The rule is measured once, in `key-row-fit.js`, and written to attributes only — see [`components/FlowKeyRow/spec.md`](components/FlowKeyRow/spec.md) for the ladder, the equal-group arithmetic, and why a container query cannot express it. Per-page CSS for this is not allowed: a surface renders its row through the shared contract or not at all.

This revises, for the overflow case only, the #5514 rulings on the public plate («все кнопки должны выглядеть одинаково», icon-only retired, «wraps rather than squeezing or scrolling»): in state 1 nothing changes; the icon-only look returns **only** as the overflow state, for every key of the row at once, which is what keeps «одинаково» intact.

## 4. Status, feedback, grouping

| Element | Rule |
|---|---|
| **Status** | Coloured **dot + text** in the status tone (`--take-ink` ok · `--ouchre-ink` warn · `--ai` info · `--sumi-3` neutral — the **-ink** twins, because the base tones are fills: `--ouchre` is 2.82:1 as text and `--take` 3.60:1, #3590/#3393). **No pill background (no подложка).** Status = colour **and** dot/text, never colour alone. |
| **Empty state** | Line-icon (empty tier) + message + the one relevant action (primary key). |
| **Counter at zero** | A counter beside a tab, a segment or a header key (the bell, the envelope) is **not drawn at zero**: the label stands alone, «Повідомлення», never «Повідомлення · 0» (D29-E6, D29-K13, DEC-286 item 7). **Exception — only where an approved board draws the zero**, because the zero is itself the answer: the segments of a roster («Ходять 0», #8286; `FlowFeedGroupBar.ShowZeroCounts`) and the segments of «Мої викладачі» («Мої · 0 · Обрані · 0», board `MyTeachersEmpty`, D52-X93). A new exception needs its board first. |
| **Toast / inline feedback** | A tonal plane (`--paper-1`), dot + text, dismiss ×. No shadow. |
| **Loading** | Spinner (take ring) for async; skeletons reserve exact final dimensions (zero layout shift), 150ms show-delay. |
| **Group / collapse** | A group header is a collapse toggle: **expanded shows `−`, collapsed shows `+`** (muted glyph, not a coloured tick). Feed groups collapse as the iOS-notification stack (`FlowFeedGroup`), not via a decorative mark. |
| **Grouped actions** | **Full-width single-action buttons are forbidden** — including the one-action "do X" bar a mockup might show. A surface that would otherwise need them (or a long scroll of labelled sections) resolves its actions one of **two canon ways**: **(a)** group them onto a **FlowPlate** (tonal plate + hairline slits, sunken keys) whose key **invokes a menu** of actions (like the calendar day → menu / the contextual dock) — **inside a detail sheet that menu is an inline sub-row, never a sheet** (§6b, #6433); or **(b)** show the **one primary action inline and defer the rest to a bottom-sheet** opened from a «Деталі» / overflow key (the feed-item pattern, §6). **Never a stack of full-width buttons**; **no obvious section eyebrows** for self-evident content (a gallery needs no "Галерея" label). **A surface with only ONE action — nothing to group, nothing to defer — is not routed through (a)/(b) at all; it is simply §3's one primary action** (take-coloured, NORMAL weight, no fill, no glow, no underline). The full-width-bar ban above still binds a solo action exactly as it binds several: a lone CTA styled `display:block`, padded and radius'd to look like a button is the same forbidden geometry with one action instead of many, not an exception to it (#5449 — the studio front-door CTA shipped bold + full-width and satisfied neither §3 nor this row). **A solo action that must also stay PERSISTENT while the surface scrolls beneath it** (a fixed/sticky CTA, not an in-flow one) cannot take the plain-text shape above: text floating with no background plate over arbitrary scrolling content is illegible, not merely undecorated — that need is what distinguishes it from the in-flow case, not a re-opening of the full-width-bar ban. For that case only, the solo action takes §4a's already-ratified **standalone foot-action dock** (bounded width, `--dock`-blurred tonal plate, radius 16, one take-coloured NORMAL-weight key — never a button, never full width), generalized from a form's submit trigger to a page's persistent one (#5452 — the practitioner page's sticky «Book a session» CTA, second public instance after `ConversionForm`, #2635). **One ratified exception (DEC-158, #6913): the sign-in page's confirm key** — a column-width, ≥48px in-flow button directly under the last field, because a fixed dock there was not found by users and sat under the iOS keyboard. It is an auth-door exception, not a pattern for other surfaces. |
| **Scrollbar** | Where a scroll is unavoidable, the scrollbar is **thin and brand-tinted** (`--take-lo` thumb on a transparent track; `--take` on hover; `scrollbar-width:thin`). Prefer grouping/menus over long scroll so it rarely shows. **This is ONE global rule on the universal selector in `app.css`** (Firefox `scrollbar-width`/`scrollbar-color` + WebKit `::-webkit-scrollbar*`) — a scrolling surface is compliant **by existing**. **Never re-declare it in a `.razor.css`.** A surface designed to show **no** scroll chrome opts out **by name** with **`.scroll-chrome-none`** on the element — today the **Gallery** drum (a scrollbar would cut its edge mask) and the **feed** (Smith 2026-07-07; named by the shell's `.flow-content:has(.me-feed)` because the class cannot reach `MainLayout`'s element) — never by out-specifying the global rule. Until #3355 this row was honoured by four hand-copied blocks and nowhere else, with the hover half in none of them: the canon existed and decided nothing. |

## 4a. Editing surface (flat line-field form + action dock)

**Ratified, smith 2026-07-07 — supersedes the drum/Guide editing-surface this section used to describe.** Every create/edit surface reached from the create-menu (§6b) or an edit affordance uses **ONE form pattern**: a flat line-field form under the header, actions on a **bottom action dock**. The drum (feed-ring turned sideways, ✓ per block, Guide help-strip) is **retired for create/edit forms** — it distributed a form into blocks the flat form no longer needs. Never a master-detail list, never a long scrolling column, never a bordered form card.

- **Header.** Watermark + role · title (serif, ~23–24px) · one-line subtitle (`--sumi-3`). When the form is context-aware the subtitle carries a **context badge** (below).
- **Flat line-fields (lines, not boxes — §0).** Each field is **label (10px uppercase, `--sumi-3`) · value (15–16px, `--sumi`) · hairline underline (`--line-1` bottom border)** — no bordered card, no box, no floating label. A placeholder value sits in `--sumi-4`. Paired numerics use a **two-up row**: two fields side by side, split by a **vertical hairline** (`--line-1`) — e.g. Початок/Кінець, Місткість/Ціна, Занять/Строк, Ціна/На складі. A **discipline** field prefixes its value with the **element colour dot** (`--fire`/`--water`/… per §7 hues). **A two-up row that pairs DATETIME fields (Початок/Кінець) collapses to a single column below the `sm` breakpoint** (dropping the vertical divider): two full datetime values do not fit side by side on a phone (#2887). Numeric pairs — whose values are short — keep the two-up at every width.
- **Bottom action dock (auth-dock parity, §4).** Actions live on a floating dock at the foot of the surface — **never a full-width button**, never a centred `form-actions` row. Equal-width keys, blurred `--dock` background, radius 16, keys separated by a **vertical hairline**; each key = **icon + label stacked**, the confirm key take-coloured. **Create** = `Скасувати · Створити` (confirm = take). **Edit** = `Скасувати подію` (leftmost, `--ouchre-ink` danger — the text-safe twin, #3590) `· … · Зберегти` (confirm = take). The dock mirrors the auth-dock key geometry (equal keys, hairline slits, no full-width bar). **An in-panel step is an editing surface too (#6834):** a form opened inside a sheet/panel (e.g. the calendar day-panel's session proposal) hides the rest of that panel's body and puts its Cancel/Save on the dock — never an in-form button row; the step owns its dock token and Exits it on dispose.
- **Учасники section.** Every create form can add учні/клієнти during creation. A **section label** «Учасники · N» (10px uppercase) heads a list of **participant rows** — 34px element-tinted avatar · name (bold) · type/detail line («учень · абонемент 6/8», `--sumi-3`) · remove **×** — followed by a **«Додати учня / клієнта» add-row**: a take-outlined `＋` avatar + take-coloured label. Empty → the section shows «Учасники · 0» and only the add-row. **When the class has a price, the detail line's second segment is a settlement marker** — «не оплачено» / «оплачено в студії» / «безкоштовно» — dashed-underlined text, never a pill or a trailing button (a row already has one control, the `×`), opening a bottom sheet on narrow and the same rows inline on wide. It defaults to **«не оплачено» under every tenant payment policy**: the other two assert a fact (money received, charge waived) and a default may not assert one. An **unpriced class shows no marker at all** — no price, no order, nothing to settle, and «безкоштовно» would claim a waiver that never happened. See [`components/FlowParticipants/`](components/FlowParticipants/spec.md), #3416, DEC-071 (as refined 2026-07-31) + DEC-072.
- **Context-prefill (the form is context-aware).** Opened from the **calendar** → the **Дата** field is prefilled, highlighted (`--take-lo` background) with a **✓**, and a **«з календаря · <date>»** badge sits by the subtitle. Opened from a **client/CRM** → that client is prefilled as a participant in Учасники and a **«з CRM · <name>»** badge shows; date left to pick. The badge is `.ctxbadge` — `--take-lo` background, `--take` text, 10.5px bold, radius 7.
- **Picker rows** (#4795, superseded by TS-001/#5848 — `FlowSelect`/`.select-row` fully retired). Where a form carries more than one `OptionPicker`, they group into one or more `.op-row`s (§2) in the order they already appear, rather than each occupying its own full-width line. `OptionPicker` renders its label and control as children of **one** root element (`.op-field`) so a consuming page never needs its own per-field wrapper `div` to keep the label/control pair together in a grid or flex row.
- **Validation.** Per-field, inline (line + label in `--ouchre-ink`, or `--rose-ink` for an error, + message — never toast-only). **The -ink twin, not the base tone (#3590):** `--ouchre` measures 2.82:1 on `--paper` and `--rose` 3.23:1 in dark, so a validation message painted in either was unreadable exactly when someone was stuck. The base tones stay for the field's line and any tinted plane. A consequential conflict (e.g. a time overlap, or «N учнів записані — зміна сповістить» on an edit) surfaces as an inline hint / **confirmation bottom-sheet** (Змінити / Все одно …), not a silent accept.

Shared primitives (TRC-UI-CONTROLS-001, §2):
- **Segmented toggle** for a binary/short choice: `.seg` of `.o` options; the selected `.o.on` = `--take-lo` background + `--take` border & text (Без акаунту / Запросити як учня · За кількістю / Безліміт · В продажу / Прихований).
- **Chips** for multi-select (disciplines): `.chip` / selected `.chip.on` (`--take-lo` bg, `--take` text).
- **Two-up numeric row** — the paired-field primitive above.
- **Duration / range** may still use a full-width slider (line track + take fill/handle) where a numeric two-up doesn't fit.

Per-form field sets (from the эталон mockups):
- **Event / class** (create + edit): Дисципліна (+dot) · Назва (optional) · Початок/Кінець (two-up) · Зал · Місткість/Ціна (two-up) · Учасники. **Edit** adds **Викладач** (host-only), a booked-count subtitle, an «N учнів записані — зміна сповістить» hint, and the danger **«Скасувати подію»** dock key. **#5606 — Місткість is no longer a form field on this shell's live instance** (`docs/ui/pages/admin/schedule/new/spec.md`): it is read from the selected Зал (with a narrow, capped override), not typed, so the two-up pairing this line still lists as "Місткість/Ціна" now pairs a read-only value with Ціна rather than two typed fields — this per-form enumeration otherwise predates #2154/#2171/#2173/#3261 and is not fully reconciled here (see that page spec's own drift note). **Учасники's position in this list — right after the numeric pair — is the one this enumeration always specified**; the live page had drifted to render it at the very end (after later-inserted optional fields) until #5606 restored the DOM order to match.
  **#5844 — four further changes to this same live instance**, owner-confirmed against #5606's own rulings (`docs/ui/pages/admin/schedule/new/spec.md` has the full rationale):
  1. **Дата and Початок split into two independent controls** over the same underlying value (`FlowDateTimeField`'s new `DateOnlyMode`/`TimeOnlyMode` pair, [`components/FlowDateTimeField/spec.md`](components/FlowDateTimeField/spec.md)) instead of one combined datetime picker — Дата full-width, Початок paired with a new **Тривалість** duration select in a two-up row. Тривалість drives a computed, always-visible **«до HH:MM»** end-time hint; a **«змінити вручну»** toggle reveals the existing raw Кінець picker for a non-standard duration, decoupling End from the duration derivation until the toggle is turned back off.
  2. **Викладач now sits BEFORE Простір**, reversing #3261's original "де · хто" (where · who) ordering rationale. The new rationale: teacher is the scarcer resource (a studio has a default space almost always; who is teaching is a real decision every time), so "хто · де" reads in decision-priority order. This is a restated rationale for a changed order, not a silent reshuffle — a future reader should not find two orderings each claiming to be the reason.
  3. **Місткість's override control (revealed via "Змінити", #5606 item 3) is now a real 48px-tall input** (`type="number" inputmode="numeric"`), same visual weight as Ціна's `FlowLineField` beside it — the derive-from-hall default and the hall-capped ceiling are UNCHANGED; only the override's own visual/input shape changed. This is the resolution of #5844's open question 1: capacity is not retyped as an always-free-typing field (that would re-litigate #5606's owner ruling), the override control is simply made to look like a real field once revealed.
  4. **Учасники and Оформлення (Опис + Обкладинка) move into `FlowAccordion` sections** (above), collapsed by default in create mode. Оформлення defaults **open** in edit mode when a cover already exists (own upload or the inherited hall photo); Учасники's create-only visibility (#2154 — this section has never rendered in edit mode at all) is unchanged, so its accordion has no edit-mode default-open case to define. Обкладинка's own preview shrinks from the existing 16:9 tile to a **96×64 thumbnail + Add/Replace button row**, matching the smaller footprint an optional, now-collapsible section calls for. The free-class/no-provider/trial-no-price notes (#2981/#5010/#5571) merge into **one sentence** (whichever applies; multiple conditions concatenate into one paragraph rather than stacking as separate ones) shown after the Ціна field is first touched (blur), not on every render — narrowing the visual weight of an advisory note that never blocks save.
- **Series (Серія) / Masterclass (Майстер-клас):** both are event-types picked from the create-menu (§6b) and reuse the **Event shell** above. **Series** adds a **recurrence** control — segmented «щотижня / щомісяця» (or day-of-week set) + an **until** line-field (date or occurrence count); its Дата/Час become the *first* occurrence. **Masterclass** stays one-off and may add a level/short-description line-field. Neither introduces a new shell.
- **Client (CRM):** Ім'я · Тип (segmented: Без акаунту / Запросити як учня) · Контакт · Дисципліни (chips, optional) · Нотатка.
- **Membership:** Назва · Тип (segmented: За кількістю / Безліміт) · Занять/Строк (two-up) · Ціна · Дисципліни (chips) · Клієнт (optional).
- **Product:** Фото · Назва · Опис · Ціна/На складі (two-up) · Статус (segmented: В продажу / Прихований).
- **Learning path (create + edit, spec-first #5241):** Назва · Слаг · Кроки (ordered sub-list reusing [`ContentBlockEditor`](components/ContentBlockEditor/spec.md)'s own reorder/remove/edit-inline interaction — each step: Назва, optional lesson/class-type pickers, Обов'язковий). **Unlike every other row here, lifecycle (Draft/Published/Archived) is NOT a form field** — it is a status-gated **dock** (`docs/ui/pages/admin/learning-paths/spec.md`), the `admin/content` shape, because three real transition rules (one of which refuses outright below a step count) do not fit «Види абонементів»'s single segmented Status field.
  **Кроки's empty state carries a starter-preset picker (#6128), not just an empty-state sentence.** While Кроки holds zero steps **and the path itself does not yet exist** (create mode only — a preset's tap issues `CreateLearningPathCommand`, so it has no honest meaning once a path already exists: an existing path is saved by «Зберегти», not re-created), the empty state offers **2–4 named preset actions** — flat text triggers, take-coloured, **no border/fill/pill** (the same non-bordered shape the existing «+ Додати крок» trigger already uses, deliberately not `.chip`/`.seg`, whose filled-plane treatment asserts a *retained* selection state a fire-once trigger never holds). **Single-select-fire**: tapping a preset is not a selection that waits for a separate confirm — the tap *is* the action. It issues `CreateLearningPathCommand` (from the form's own already-filled Назва/Слаг — the same required fields any create submit needs, so an empty Назва/Слаг surfaces the ordinary per-field validation instead of a silent no-op) then one `AddStepCommand` per preset step, in order, carrying that preset's own `IsRequired` flags, then proceeds exactly as an ordinary create-and-save (navigates to the new path's own edit mode). A **one-line hint** sits below the triggers (§4b's mandatory inline-hint tier — the trigger row is not self-evident from name alone), stating that a preset only seeds the list and every step stays editable afterwards. **The picker disappears the moment ≥1 step exists** — absent, not disabled, the same posture the dock's «Опублікувати» key already takes above a zero-step Draft. The four presets ship as data (`LearningPathPreset`), never as menu chrome — see `docs/ui/pages/admin/learning-paths/spec.md` for the seed list. Naming: never the bare identifier `Template` — `LearningPath` itself is already "the authored curriculum template" (`docs/architecture/domain/content-hub-blueprint.md` §B2) — UI copy is free to say «шаблон».
- The **same pattern** covers add-teacher/instructor, payment, collaboration, and studio/hall forms — they reuse the shell (flat line-fields + action dock + optional Учасники/context-prefill); no bespoke layout.
- **First PUBLIC instance — `ConversionForm` (#2635).** The public locale-density conversion form ([`components/ConversionForm/`](components/ConversionForm/spec.md)) reuses §4a's *visual language* (flat line-fields; a foot action with the dock geometry — blurred `--dock`, radius 16, take-coloured confirm) but is **outside the authenticated shell**, so its action is a **standalone foot action**, not a `ShellDockState` dock key. §4a's dock is shell-based; an unauthenticated page has no shell. This adaptation is intentional and scoped to public §4a surfaces.
- **Second public instance — persistent single-action sticky CTA (`/p/{slug}`, #5452).** A public storefront page that needs one ever-present action ("book") is the **degenerate case of §4's Grouped-actions rule**: resolution (a) needs a menu behind the key, resolution (b) needs other actions to defer, and a single persistent action has neither — it is not a third invented shape, it is the same standalone-foot-action adaptation `ConversionForm` already uses (above), generalized from a form's *submit* trigger to a page's *persistent* one. Shape: fixed to the viewport foot, centred, **bounded width** (never full-width — §4), a `--dock`-blurred tonal plate (`backdrop-filter: blur`, radius 16), one take-coloured (`--take-ink`) key at **NORMAL weight** — no bold, no `text-shadow` glow, no fill (§3) — plus safe-area bottom clearance. A one-key plate draws **no vertical hairline slit** (§3's slit rule separates ≥2 cells). **Absent entirely** — not disabled, not dimmed — when the surface has nothing for it to do, the same posture every other conditionally-present region on these pages already takes. Distinguished from the plain in-flow solo action (§4's Grouped-actions row, #5449) by exactly one fact: this action is **fixed/sticky**, overlaying scrolling content, which plain text cannot do legibly without a background plate.
- **A settings category carries no dock of its own — autosave-inline (§2, `AssistRow.Trailing`) is the default for every row-based category — except while a hard/soft activation gate holds it open, when Save/Guide/Close is the gate's own dock and disappears the moment the gate clears (#5611).**

**Editing-surface accordion (`FlowAccordion`, #5844).** §4a's own law is "flat line-fields, always
visible" — every field is on screen at once, by design, because a form never used to carry a section
genuinely optional on the common path. `CreateSlotPage`'s Учасники and Оформлення sections are the
first to qualify (owner walkthrough, 2026-09-13): both are skippable on a first-run mobile create and
crowd the screen when always expanded. `FlowAccordion` (see [`components/FlowAccordion/`](components/FlowAccordion/spec.md))
is the narrow, named exception — it does **not** retract "always visible" for the required cluster
above, which stays exactly as this section already describes. It reuses §4's generic **"Group /
collapse"** law (expanded shows `−`, collapsed shows `+`, muted glyph, never a coloured tick),
applied to a form section instead of a feed group, so a form and a feed share one collapse vocabulary
rather than inventing a second. **Default-open state is caller-computed, not the component's own
guess** (`Expanded`/`ExpandedChanged` are plain two-way parameters): a page decides collapsed-by-
default for create mode and open-by-default for edit mode when the section already holds data (e.g.
Оформлення opens when a cover already exists) — the component itself carries no create/edit awareness.

**Also used on one §5a SETTINGS category now (#6952), a named extension of the primitive, not a retraction
of §5a.** «Безпека» (`SecuritySettingsBody`) groups its six concerns — ключі · телефон · email · пароль ·
привʼязки · Приватність — into `FlowAccordion` sections per the settings-reorg registry
(`docs/ui/pages/settings/spec.md`, owner 2026-10-04). The category keeps §5a's inline-save row-law
inside each section (no dock; rows self-save or native-POST); the accordion only collapses a long flat
body. Default-open stays caller-computed (`SecuritySettingsBody` opens exactly the section an arriving
redirect or the account-key gate concerns — see its spec). The primitive's own law is unchanged; this
only records that its consumers are no longer §4a-only.

Canonical render: the old `mockup.html` (removed, #8174 — see `board-index.md`) (event create + edit and the client / membership / product family, plus the two context-prefill variants).

## 4b. In-product help — two tiers, no hover (#4799)

FlowOS has exactly two in-product help mechanisms, and no others are canon:

1. **Inline hint — a fact or a state, never a caption (#7162, owner ruling 2026-10-08).** An `AssistRow`
   that is an **action** (it has an `Href` or `OnClick`: «Додати подію», «Запросити учня», «Надіслати
   повідомлення») carries **no `Detail` line**. The title names the act; what the person needs to know before
   or while acting lives on the page the row opens (the form head, §4a, or the detail sheet, §6b). A `Detail`
   is allowed only on a row that reports a **fact or a state** (a status, a count, a value: «Увімкнено»,
   «3 кроки», «user@studio.com») and it is **one line that fits at 360px — at most 40 characters in uk**.
   A sentence that has to be clipped to be shown is not a hint, it is a defect: delete it, or shorten it to a
   fact. `DetailContent` (state indicators) wraps and is outside the budget. The guard is
   `AssistRowDetailBudgetGuardTests`.
2. **Guide panel (`FlowDock`'s Довідка key, §4a).** Reserved for **editing surfaces** — a
   form complex enough that no single line covers it (the disciplines gate, platform-content
   editor). Toggled, not always-open; its fallback label is already localized (#3011) and
   this ruling does not change that mechanism.

**No tooltip.** A hover-triggered explanation is explicitly rejected: §1a already rules
hover is pointer-only and FlowOS is mobile-first, so a help mechanism that depends on hover
is invisible on the majority of sessions by construction. A tap-to-reveal "?" affordance is
also rejected here — it is a second control competing with the row's own tap target, which
is exactly the duplication §6b's nested-create-menu retirement (#3304) argued against.

**Where a hint goes when it leaves the row (#6271, epic #6263, owner ruling 2026-09-26).** The owner's
goal for the practitioner surfaces is less always-visible text. The two tiers above are unchanged, and no third
mechanism is added: still no tooltip, no "?" key, no long-press. What changes is the rule for **which**
rows keep a `Detail` line. A hint leaves a row by the first rung of this ladder that applies:

1. **Delete it** when it restates the title (a tautology is not a hint: «Додати товар» / «Додати товар до
   магазину»). This is the exemption above, applied rather than newly granted.
2. **Retitle, then delete** when the hint carries one fact the title can absorb **within one line at
   390px** (AssistRow truncates its title to one line): «Записати отриманий платіж», not «Записати платіж» +
   «Зафіксувати платіж, який уже отримано».
3. **Move it to the destination** when the fact matters at the moment of acting, not at the moment of
   choosing: the form head (§4a) or the detail sheet (§6b) that the row already opens. «Вручну», the paste
   sources of the schedule import, and «you are this class's teacher» belong there. The row keeps its title.
   The tap the operator already takes is where they read it. This amends tier 1's "mandatory" for these rows
   only: a moved hint is not a hint gap.
4. ~~**Keep it on the row**~~ — **retired (#7162).** The audience scope, the «offer to someone else» and the
   explained-empty-cell cases that rung 4 kept are now rungs 1–3 as well: an action row keeps no caption, and
   what the person must know before choosing belongs to the destination.

**What is never secondary text:** status words, count badges, empty-state messages (§4: an empty state is
STATE, not help) and FlowCard data tiers (#5938's territory: channels, lines, constant eyebrows).

**Assist eyebrows** (`FeedAssist.Ctx.*`) that repeat the context («Почати», «Команда», «Зв’язки») are deleted
under §4's "no obvious section eyebrows" clause. «Pro» stays, because it marks a tier, and that is state.

**A `title=` that carries information nothing else shows is a defect** under §1a: it is invisible on touch,
and to a screen reader when it sits on an `aria-hidden` node. It is not a way to move text off the row.

The per-row verdicts for the workspace and its feed cells are in `pages/me/feed/spec.md` → *Secondary text
(#6271)*. #6272 applies them.

**No "link to docs."** FlowOS ships no in-app-linkable documentation surface today; a
doc-link mechanism is deferred, not decided against — tracked as a follow-up, not invented
here.

**Exempt:** `FeedAssistLink` (the inline "Змінити дисципліни →" refinement text) — it edits
context already stated by the surrounding assist card's own message, not a standalone
action, so it carries no separate hint of its own (`FeedAssistLink.cs`'s own doc comment).

## 4c. Client-facing presentation overlay (`FlowPresentationOverlay`, #6455)

> **RETIRED (#10670).** `FlowPresentationOverlay` was deleted with `/admin/payments/checkout`, its one caller; the payment link's QR now shows inside the sheet «Посилання на оплату» (board `PayLinkQr`). The pattern below is kept as history; a new caller restores the component.

A **third dialog kind**, distinct from both §4's confirmation dialogs and §6b's drill-in sheets — first
identified as a canon gap by #6455 (no existing pattern covered it). It exists for exactly one job: putting
a generated code or address on screen for the **payer**, not the operator, when the operator hands their own
device across a desk or counter. Today's one caller is `/admin/payments/checkout`'s monobank result — see
`pages/admin/payments/checkout/spec.md` → *Behaviour* for the call site.

- **Not a confirmation** (§4's own rule: "confirmation dialogs are allowed for destructive or irreversible
  actions only") — nothing here is being confirmed, and no action is taken on dismissal.
- **Not a drill-in** (§6b) — the operator did not navigate INTO this content, they are showing existing
  content TO someone else. So its exit key is **«Закрити» (`close` glyph)**, never «Назад» — §6b's own
  distinction: "`close` is reserved for a dialog/overlay you dismiss, not something you drilled into."
- **Full-viewport, not a bottom sheet or a centred card** — the content it shows (a QR code) must be legible
  at arm's length across a counter, competing with nothing: no admin nav, no page chrome, no secondary text
  beyond what identifies the transaction (amount). Same native `<dialog>` + `showModal()` mechanism as every
  other FlowOS dialog (`window.flowosDialog`, #4529) — full-bleed sizing is the ONLY thing that
  distinguishes it from `OptionPicker`'s own `.op-sheet` chrome, not a new dismiss/focus-trap mechanism.
- **Reached from a `FlowIcon="visibility"` trigger beside the content it will present** (proximity — the
  trigger sits next to the on-screen plate it enlarges, not on a separate control elsewhere on the page).
- **Preserves whatever the presented content's own theme rule is.** A QR plate that is deliberately
  dark-on-light in both themes (§ the checkout spec's own QR paragraph) stays that way inside the overlay —
  the overlay's own chrome (background, close key) follows the app theme; the content it wraps does not
  inherit that decision from the overlay.
- **Dismissal is §4d's contract**: swipe-down on a phone, the scrim / backdrop tap, and — from 600px — Escape. There is no × in the overlay. Nothing to confirm or discard on the way out.

### 4a-event. Event form — control order, organiser, Pro lock, all-at-once validation (#7170, #7208)
> **D13 (DEC-204) — the form is a five-step wizard** (1 Що за заняття · 2 Коли · 3 Де · 4 Хто й скільки · 5 Перевірка); header «Нове заняття · крок N з 5», a five-segment progress (a tap jumps), step title Cormorant 24. **Dock:** step 1 «Скасувати · Чернетка · Далі»; steps 2–4 «Назад · Чернетка · Далі»; step 5 «Назад · Чернетка · Створити». **Edit is the same wizard**, opened on the overview: dock «Скасувати · Зберегти»; «Змінити» opens a step: «Назад · Зберегти»; no progress and no «Чернетка». The control order of #7170 maps to the steps — the page spec's step table (`pages/admin/schedule/new/spec.md` → *Wizard*) is the authority on which row sits in which step. «Організатор» is a **pick row** opening the sheet «Хто організовує» (**D21-O1, DEC-249 — supersedes** the "underlined segment again" that D13 wrote here, and the two-segment `FlowSegmented`); the underlined segment is for 2–4 short options (format, duration, repeat, payment, place). From 1024: three columns — steps list · fields · live card preview. Format «Онлайн + офлайн» and «Пауза» stay conditional on DEC-196 / DEC-192.


The three event forms (`/admin/schedule/new` + `{SlotId}/edit`, `/practitioner/events/new`, `/practitioner/events/{SlotId}/edit`) share ONE control order, so a control sits in the same place on all of them. **There are no group captions** (#7208, owner ruling 2026-10-08): the five small `FlowFormGroup` headings that used to introduce the groups («Що», «Коли», «Де та з ким», «Умови», «Оформлення») were removed — each labelled only the one to three lines under it, and a flat form of line-fields (§0) does not need a heading for every pair of lines. The order, which is what #7170 actually ratified, is unchanged except for the first two rows:

1. **Організатор** (where the person has a choice — see [`EventCreateModeSwitch`](components/EventCreateModeSwitch/spec.md)), then **Викладач** (where the form has it): who organises and who teaches are two answers, and they sit together so the difference is visible.
2. **Тип** (where the form has it), **Дисципліна**.
3. The timing block (`EventTimingFields`), then series recurrence when the form is a series.
4. **Формат** (it decides what follows), then Простір (offline) / Посилання (online) / Адреса (venue-less offline).
5. Місткість, Ціна, Учасники.
6. Опис, Обкладинка.

A form without a control simply skips it; the order of the rest does not change. The two `FlowAccordion`s of the studio form (Учасники, Оформлення — #5844) stay as they are.

**A Pro function is shown, never hidden.** A control the organiser's plan does not include is drawn disabled with a «Pro» badge (the `FlowSegmented` `LockedIndex` + `LockedHint` treatment — the online Формат today) and a line under it that **names whose plan is needed** and links to the plan page: «Потрібен Pro «<назва>»» for the studio as organiser, «Потрібен ваш особистий Pro» for the person. The server refusal (`platform.pro_required`) stays as the backstop; the badge is the courtesy that spares a person filling the whole form to learn it on Save. The entitlement is the slot OWNER's — the organiser's — not the caller's.

**Save reports every missing required field at once** (#7208). The dock's confirm key stays active (#3650) and pressing it with problems does not stop at the first one: all the missing or invalid required fields are listed in the form's status line together, one short sentence each, so the person fixes them in one pass. It is still validation on Save, never an inert key.

**`OptionPicker`'s add action is set apart from the options.** In inline mode the «Додати …» action is its own row under the chips: a `--line-1` hairline spanning the chips, then the action left-aligned in the accent ink with a plus — so it cannot be read as one more name to choose (it used to be a small text link at the chips' right edge and merged with them; a dashed chip in the option row, tried in #6727, read as a value). Sheet mode is unchanged.

**Adding a teacher or a space never leaves the form.** «Додати викладача» / «Додати простір» open a `FlowSheet` (§4d) holding the same fields as the create page (instructor: name + optional photo; space: name, capacity, equipment, optional photo); on success the sheet closes and the new entry is already selected, so everything typed on the form is kept. The standalone create pages stay for the roster/venues lists. The empty-picker first-run path (no halls at all → `_requiresSpaceOnboarding`) keeps its page link.

## 4d. Sheet close contract (#6831, owner request + rulings 2026-10-02)
> **D13 (DEC-202, DEC-207, owner 2026-10-12).** **Layer order, bottom to top: content → filter button → sheets (z27/28) → dock (z29/30) → banners → gate** — the dock is **above** the sheet (corrects DEC-189 item 1, which had them the other way round; code is the reference). A sheet is a gradient of the background's bottom tone (`#f4eee4 → #ece3d2` light, `#2c2b24 → #211f1a` dark), a top border, no «white plate»; the scrim is ≈50% light with a 2px blur. **«from 640px» below reads «from 600px»** (one breakpoint scale). **Class sheet (D13-L2):** cover (or gradient) with the studio logo plate; a statistics strip drawn as graphics (capacity dots, price, format mark); rows «преподаватель» and «студія»; one cancellation-terms line. «Пауза» is a dock key of the host's slot sheet (DEC-192 F2). Titles — Cormorant 24.

> **From 1024 px a sheet is the right-hand side panel (D52-D1, owner 18.11, #10828).** `FlowSheet` is the 440 px panel by default — 12 px from the top, right and bottom, the page in sight, no blur — and a centred window stays ONLY for a confirmation or a short choice, which says so with `Centered="true"`. Every `Centered` call site is named, with its kind, in `FlowSheetPresentationGuardTests`; the list can only shrink. Two kinds on it are debts, not rules: a tool window (crop, time, option picker, help, push — they become steps or popovers of the panel they were opened from) and a sheet opened over another sheet (it becomes a step that replaces the content of the one panel). A step is drawn once, by `PanelStepChrome` — «‹ <where it came from>» on top, the title, the content, and the round keys «Назад · <action>» in the plate at the panel's foot, the same two keys being the shell dock's below 1024 px; the map of `AddressMapPicker` (`AddressMapStep`), the push instruction and the contextual help are drawn on it, and the hall rules and the host's «Замінити» are steps too. **A panel never opens a panel:** when a second panel opens over one, the panel beneath is hidden (not removed — what it holds is there when the upper closes) from 1024 px; a centred window and the full-viewport overlay are not panels. The picker sheets (`OptionPicker`) are popovers from 600 px, so their sheet is a phone sheet only and says nothing about `Centered`. **A panel that stands beside its list page is not modal (#13054).** `fsh-sheet--beside-list` («Мої запити», «Мої оплати», «Мої абонементи»): from 1024 px the scrim takes no pointer and the focus is free to leave, so a row, a tab or a head key acts at the first click and a click outside does not close; it closes by Esc while the focus is inside. Below 1024 px nothing changes: a bottom sheet on a phone, a centred dialog from 600 px. `fsh-sheet--aside` is gone — the panel is the default.

> **Picker sheets hide the dock (owner 2026-10-21, boards `SelectPhone`, `SelectPhoneMulti`, `PickerRules`).** A sheet that is a PICKER — a choice from a list (`OptionPicker`), a time (`FlowTimeField`; D47) — is modal and carries its own «Скасувати · Готово» in its head, so **the page's dock is not shown while it is up** (`FlowSheet HidesDock`; the dock leaves the DOM and returns when the sheet closes). An ACTION sheet (the short sheets below, `RentRequest`, `HostingRequest`) is the other case: the dock stays and its keys become the sheet's own («Назад · Відхилити · Підтвердити») — `ShellDockState.EnterOver`.

> **D14 (DEC-211, DEC-212, DEC-213, owner 2026-10-12) — short sheets.** An action that needs **one choice or one input** is a short sheet, not a screen (D14-S3). Four shapes, all with the dock keys of §4a:
> - **Take a seat from the queue** — eyebrow «Місце тримаємо до 18:00» · title · time line · a choice row «Оплата: А Абонемент · залишиться 2 ›»; dock «Назад · Відмовитись · Взяти місце».
> - **Reply** — sender and time · the quote (Cormorant 22) · what it refers to · the field «Ваша відповідь»; dock «Назад · Надіслати» (deferred until a conversation model exists).
> - **Pay** — eyebrow with the deadline («Оплатіть до пт», terracotta) · title · one line «day · time · teacher»; a radio list of ways (Карткою · На місці · Абонемент) with the sum on the right, an unavailable way muted with a one-phrase reason; dock «Назад · Оплатити 450 ₴» (the sum is in the key); cancellation terms stay in the class sheet.
> - **Хто прийшов** — title and the counter «4 з 6»; rows: avatar · name (+ «вперше») · payment mark · the «присутня» switch (§2, D13-W5); a present row without payment gets the alert «250 ₴ не оплачено» and «Прийняти»; «+ Прийшла без запису» at the bottom; dock «Назад · Усі прийшли · Готово» (from 768 the panel's actions bar).

> **D16 (DEC-223, DEC-224, DEC-225, DEC-227, owner 2026-10-12) — empty states, hours strip, quota row, alarm.**
> - **Empty state** (`FlowEmptyState`): a dashed circle with a mark, one phrase, **at most one action** («Розклад порожній → Створити перше заняття»; «Усе прочитано» has none).
> - **Hours strip of a hall** (07–22, no labels, details on a tap): free — `--tint`, rented — `--take`, own schedule — `ink3`; the hour price and the evening price on the right.
> - **Quota row** («Залів для оренди · 1 з 1 · Pro — без ліміту»): a plain row in the premises wizard and in «Правила оренди»; a Pro user has no row. The numbers come from configuration (DEC-221).
> - **Alarm.** A terracotta banner above the feed («Тривога · 12:20 — Пауза · до укриття 3 хв» + «Маршрут»; the shelter is minutes on foot: «до укриття N хв», and «укриття в будівлі» for 0 — DEC-359); a class in the state «тривога» carries the line «Тривога · продовжимо після відбою»; the state is the slot's, not an action (as «Пауза», DEC-203 item 12).
> - **Hall rent is text, not a payment:** «600 ₴ залу напряму»; the dock key of the rental sheet is «Забронювати».


**Every sheet closes by the same two means, and neither is a button: swipe-down on a phone, a tap on the
surface outside the sheet (the scrim) everywhere.** Before this section each sheet invented its own exit: the
launcher swiped, the pickers carried a hand-wired × of their own, the detail sheets had only the dock, the
Platform sheets a text key inside the body. A person learns one gesture per sheet; this makes it one gesture.

| Form factor | Closes by | Never |
|---|---|---|
| **Phone (< 600px, bottom sheet)** | **swipe-down** (≥ 60px, started on the handle/head, or on content whose every scroller under the finger is at its top, and nothing scrolled during the gesture — D52-K18; a scroll never closes. The sheet follows the finger 1 : 1 and its scrim fades with it; let go past the line or thrown down it closes, else it goes back in 200 ms — D41-V3, #13548) **and a tap on the scrim outside the sheet** (Escape too, for a keyboard) | a ×, a header close button, a body «Закрити»/«Скасувати» text key, **a dock «Закрити» key** |
| **From 600px (a centred dialog that remains — a confirm, a picker; no swipe)** | **a click on the backdrop** and **Escape** | a ×, a header close button, a dock «Закрити» key |

- **No dock «Закрити» key (owner ruling 2026-10-02, reversing the first cut of #6831).** A phone has the
  swipe and the outside tap, and a wide screen does not get a sheet at all — a detail there is the
  master–detail pane (`FlowShell` spec), not an overlay — so a dock key whose only job was to close a sheet
  duplicated both exits and spent a dock slot on it. The dock is untouched while a sheet is up: it keeps the
  page's own keys. (The launcher's «Меню», which reads «Закрити» while the launcher is up, is not this key: it
  is the control that OPENED its sheet, toggling, exactly as before. The sign-in door's «інші способи» key was
  the same shape until DEC-156 removed it; its email sheet is opened by a row on the door and has no dock key
  of its own.)
- **A sheet that leaves a gesture surface visible above it shares the swipe with it (#6963).** The calendar's phone day-panel pushes the grid into the top half instead of covering it (§5), so the grid is both a paging surface (horizontal swipe turns the month) and the sheet's outside: a downward swipe there closes the sheet like the scrim tap does. Direction separates them — down closes, sideways pages — so the close gesture is never swallowed by the page-turn.
- **A sheet may never leave a person without an exit.** The two means above are not optional per sheet: a
  sheet that cannot be swiped (content that scrolls horizontally, a map that takes the gesture) still closes
  by the scrim tap, and a sheet whose scrim is covered by something else is a defect.
- **A drill-in** (§6b — a detail reached from a feed row) keeps its «Назад» + `back-arrow` dock key: leaving
  it is back-navigation, not dismissal (§6b), and it still swipes and closes on the scrim. A sheet that has its
  own dock keys (a form step's confirm) keeps them — they are primary actions, not a close.
- **The dock is above the sheet, not under it.** A native `<dialog>.showModal()` paints in the top layer and
  covers the dock, so the shared sheet is a positioned panel (`role="dialog"`, `aria-modal`) with its own
  scrim, stacked **below** the dock (`LauncherSheet` is the pattern) — the page's keys stay reachable. Focus
  moves into the sheet on open and returns to the trigger on close; Escape is handled by the sheet.
- **One shared mechanism, never per-sheet code.** `FlowSheet` draws the scrim and the panel and attaches the
  swipe: ONE module (`sheet-swipe.js`, generalised from `launcher-sheet.js`) calls back `SwipeClose` once.
  A sheet writes none of that itself. There is no sheet layer in `ShellDockState` any more.
- **Confirmation sheets that guard a destructive act** (the Platform and Practitioner confirm sheets) obey
  the same contract: dismissal is swipe / outside tap; the act itself stays a body key. Dismissal by any of
  the means above never performs the act.
- **Migrated by #6851:** the `FlowUpload` crop sheet and the `FlowParticipants` settlement list are
  `FlowSheet`s. The **sign-in email sheet** (DEC-156; the «інші способи» sheet before it) lives on the auth layout, which has no shell dock host
  to draw a `FlowSheet` into, so it takes the same means by the same module: `sheet-swipe.js` attaches to its
  panel, Escape is handled on it, and the scrim closes it. It is the one sheet that does not use the shared
  component, and says so here.
- **Anchored dropdowns are not sheets:** the `StudioClassesPage` filter panel (`.cls-filter-panel`, a list
  hung under its own trigger, on the public layout) and the `FlowDateTimeField` desktop popup (`.dtf-pop`, a
  calendar under its field, ≥768px only). Each is a popover anchored to the control that opened it, with no
  dock and no dimmed page — a transparent catch layer closes it on an outside click and Escape does too,
  which is the dismissal a popover has. Neither draws a ×. A popover that grows a scrim or a dock key has
  become a sheet and moves here.
- **Not sheets, so not this section:** a × that removes a row item (a participant's remove ×), a × that
  clears a query (`FlowHeaderSearch`) or a chip, a toast's dismiss, and the fixed banners (`CookieConsent`,
  `InstallPrompt`, `PasskeyPrompt`). Banners are not modal and do not cover the page.
- **Guard.** `SheetCloseContractGuardTests` fails the build for a sheet component that renders a `close`
  `FlowIcon` / literal `×` / `.*-close` button inside its panel.

## 4e. Short sheet and the «Ліміт» indicator (D17)

> **D17 (DEC-230, DEC-231, DEC-232, owner 2026-10-12).** A sheet that carries **one fact set and one choice** has one shape; it generalises the four shapes of §4d (D14) and replaces their eyebrows.
>
> | Part | Rule | ID |
> |---|---|---|
> | Title block | The title (Cormorant 26) and one line «who / where» (the teacher or the space · distance). No eyebrow above. | D17-K1 |
> | Time line | Between two rules: the interval «start – end» (Cormorant 32) on the left, **one** clarification on the right — the date, «сьогодні» or «через 12 хв». The duration is not written. | D17-K2 |
> | Fact rows | One fact per row «name · value», at most 2–3, then a choice or a switch if needed. Urgency is the **colour of the value** (terracotta «до пт», green «до 18:00»). | D17-K3 |
> | No captions | No explanatory text under the rows; a fact visible on the previous screen is not repeated. | D17-K4 |
> | Dock | «Назад · <action>», the sum or the verb is in the key (§4a). | — |
>
> Applied to: «Приєднатися», the hybrid booking, the hall rental, «Оплата», «Взяти місце» (D17-K5). Example of «Приєднатися»: «Ранкова віньяса / Марія Бондар» → «08:00 – 09:00 · через 12 хв» → «Google Meet · оплачено» (D17-O3).
>
> **The «Ліміт» indicator** (D17-Q2…Q4, DEC-231): on the step «Де», to the right of the caption «Формат», shown only when the format includes online. A dot — green: this week is free, terracotta: taken. A tap opens a glass panel: «Без Pro · 1 онлайн на тиждень», the status «вільно / зайнято», a strip of the month's weeks (past — grey, current — highlighted, future — outline) and the row «Pro — без ліміту. Офлайн — завжди без ліміту». A taken week turns the dock key «Далі» into «Активувати Pro»; «Чернетка» stays.
>
> **The student's feed** (D17-L1): no payment marks (₴ / А); the normal state is silent, an exception is a text on the right («не оплачено», terracotta). The host's lists keep the marks.

> **Examples of D18 (DEC-235, DEC-236).**
> - **The request of a rental (host):** «Марія Бондар / Камерний зал · Віньяса» → «18:00 – 19:30 · ср, 14 жовт.» → «Оренда · 525 ₴»; dock «Назад · Відхилити · Підтвердити» (D18-H2).
> - **Cancelling a rental (teacher):** «Камерний зал / Простір Дихання» → «18:00 – 19:30 · сьогодні» → «Безкоштовне скасування · минуло» → «Залишиться до сплати · 525 ₴» in terracotta; while the free window is open — «Безкоштовне скасування · до 18:00 вчора» and no sum. A class inside adds the label «Вечірня віньяса · 6 записаних», the segment «Скасувати заняття · Перенести онлайн» and the fact row «Записи · збережуться / скасуються»; dock «Назад · Скасувати оренду» in terracotta (D18-T1…T3).
> - **History rows of a rental** (D18-H6): «безкоштовно» — a green word; «скасовано вчасно» — the sum struck through; «пізнє скасування» — terracotta text, the sum stays.

> **Question sheets (D20-T3, DEC-245).** A sheet that asks puts **one question on the screen at a time** and does not ask what the system already knows (a student the teacher marked is not asked about presence; an empty set of roles removes the trust question). The answer controls are the segment and the circles of §4a; «Готово» opens «Зараховано» with only the parts that changed.

> **The consent line of a public sheet (D19-C4, DEC-240; text refined by DEC-281, #7408).** Under the main button of a **public** sheet (a guest booking, a plan purchase) there is one line «Записуючись, ви погоджуєтесь з умовами FlowOS і політикою приватності. Простір бачить ваші імʼя й телефон.» — the words «умовами FlowOS» and «політикою приватності» link to `/terms` and `/privacy`. This is the only exception to D17-K4 («no explanatory captions»); it does not extend to signed-in sheets. There is no checkbox: the basis is the performance of a contract. Marketing mailings («Новини простору», #7495) are a separate explicit opt-in, never folded into this line.

## 5. Calendar (`FlowCalendar`, TRC-CALENDAR-001)
> **D13 (DEC-207)** — views and phone rules are in `page-canon.md` §4 (Список · Тиждень · Місяць from 768, default Тиждень; Тиждень · Місяць on a phone; role colours on the event edge and as dots in the month cell).


- Month grid of **rounded day cells separated by a gap** (not a hairline table grid). The **day number is fixed at the top of every cell** — an identical baseline across the row, so numbers never shift when event counts differ. Below it, **type-spines stack vertically** (one coloured line per event type — teacher: заняття `--take` · оплати `--el` · нові учні `--ai`; student: booked-record spines), **up to 5**; any remainder shows as a small **`+N`** count. **Today = take number; the active date is lifted by tone** (a raised tonal plane — `--paper-2`/`--sel`), never a border or shadow. Mobile calendar fills the full screen height.
- **Drill-in is date → day-feed → event detail** (ratified, smith 2026-07-08, #2245 — supersedes the "type-menu → typed feed" drill this section used to describe): selecting a date opens the **day-panel listing that day's classes as [`CalendarDayRow`](components/CalendarDayRow/spec.md) rows** (§6's light interactive sibling, #6495 — person-focus, element-tinted avatar, flat list, no barrel, trimmed to photo+name/hall+discipline/time) **+ the role-specific assist row** (teacher/host: «Створити заняття»; student: «Знайти заняття»). **An assist row is offered only when its action is possible (#6832)** — none on a past day, one predicate per action (`components/FlowCalendar/spec.md` → *Assist rows*). **Selecting a class opens [`EventDetail`](components/EventDetail/spec.md)** (Title · price(UAH) · booking CTA) — **not** a typed feed. Panel/detail placement follows the layout law via `FlowMasterDetail` (narrow → bottom-sheet; wide → master-detail; the detail never coexists with the day-panel on narrow — exactly one is open).
- **Mobile (narrow):** the calendar stays **full-screen, up to the dock** until a date is selected. **On selection a bottom-sheet slides up and pushes the calendar to the top half** (calendar compresses ~50/50; the sheet is never an overlay on top of it). Deselect/close the sheet → the calendar expands back to full height.

## 6. Feed-item (`FlowFeedItem`, z2 canon, TRC-FEED-VOCAB-001 / TRC-FEED-PROJECTION-001)
> **D13 (DEC-201) — the row.** One line: `time · title · teacher short («Марія Б.») · online/hybrid mark · state`. A second line only for an **alert that needs an action** (colour `fire`). **One** state on the right; priority: now/paused → «yours» (booked, queued, attended) → capacity (5/8, Повно — §6d wording) → past. Up to **two marks** beside it (20px circle, outlined): `₴` green solid — paid, `₴` terracotta **dashed** — payment pending (the dash is a shape channel added in #8120, so the two never differ by colour alone), `А` — membership, `+2` — queue; the same marks in rows with a person. Past = muted unless it has an alert — **by ink and weight, not by `opacity: 0.6`** (the means is amended by #8120: `--sumi` at 0.6 is 3.69:1 on the light paper, below AA; `--sumi-2` at weight 500 is 5.99:1 / 7.25:1 — spec Decision 8); cancelled = struck through; moved = struck-through time + alert «Перенесено на …»; a host's past class shows «N присутні».

> **D14 (DEC-208, owner 2026-10-12) — the action row.** The row of an action list («Потребує дії», «Вхідні», the space's «Потребує дії»): **one row is one action**; a round type mark (36px, outlined; terracotta — urgent, green — an offer, neutral — information) · the time or who · what; **no second line**. The accent is only the action: a **tinted pill** on the right (`tint` 16% + 1px `tintBd`, §9), a short word or a sum («Відмітити», «Взяти місце», «450 ₴»); with no action the right side is the time. Details are in the sheet on a tap (from 768 the panel). Text in a people row is only for exceptions («вперше», «250 ₴ не оплачено»); the normal state is a mark and a switch. The unread state of a «Вхідні» row is a dot on the type mark, never bold (DEC-210).

> **D15 (DEC-214, DEC-217, owner 2026-10-12) — row swipes.** **Left only, at most two keys; the same actions are always in the sheet or the panel** (a swipe is an accelerator). Keys are tinted tiles (radius 14, 4px gap): green `tint` — a positive action, always first; terracotta ≈16% — a destructive one, always confirmed by a sheet; `keyOn` — a service one. One open row at a time, a tap outside closes it; the open row gets `bgBot`. Keys by role — host: not marked → «Відмітити»; paused → «Продовжити»; draft → «Опублікувати»; full → «Черга»; open → «Записати учня · Скасувати»; student: booked, not paid → «Оплатити · Скасувати запис»; paid → «Скасувати запис»; queued → «Вийти з черги»; «Вхідні»: «Прочитано · Сховати» (a row that already has an action button keeps it). The row reacts only after a threshold on the row itself, so the ring's horizontal swipe is not stolen (verify at implementation). A key whose domain action does not exist yet is not shown.


- **Flat scroll-driven list, no 3D (smith 2026-07-11, #2382 — third reversal: flat → barrel restored #1943 → barrel tuned #2372 → flat #2382; canon = newest by date).** The active feed is a **scroll-driven vertical list**: the row centred in the scrollport is the **«зараз» focus** (full opacity, take-lit border) while rows above/below **recede by opacity + the bottom-border line's width alone** — no `rotateX`, no `scale`, no `perspective`. Two rotateX/scale barrel attempts (#1943's restore, #2372's gentler tuning) both read as tilt/distortion on real content; product asked for the flat treatment instead. Pure CSS scroll-timeline (`view(block)`) — no JS, no per-row state. `FlowFeedItem` = the object composition; the list (`.fd`, `FeedPage.razor.css`) places it.
- **One unified grid, not N cards per type.** **Accent = the tuning-fork**: the graphic slot is the tallest object and **sets the row height**; every other size is `calc()`-derived from `--accent` — never per-breakpoint absolutes (essence stays ~15px, not scaled from the accent).
- **Accent shape distinguishes the entity** (both thin-contour, one light family): **person = circle** (interim; → nebula ring), **element-tinted** — coloured per the person's/event's discipline (wood/fire/earth/metal/water; §7 aura hues), a stable derived tint when no explicit discipline is projected, never a neutral/grey default (**discipline names set as small text** — `PractitionerDetail`'s hero line, #6839 — take the element's `-ink` twin, the AA scale, and an unbound discipline the neutral `--sumi-2`: an avatar or plane must never read as an element nobody asserted, but a word with no binding has nothing to tint) · **feed-type = squircle** (`border-radius:33%`, no fill, type icon inside in type colour).
- **Scope of the person-focus row law (#8120 — reconciling it with the D13 row above).** The D13 (DEC-201) one-line row **supersedes this law for the row of a class** (`FeedItemKind.Schedule`: the studio's «Розклад», «Актуальне», the calendar's day list) — the avatar accent, the studio eyebrow, the three-line column and the capacity dots are retired on that row; its anatomy, states, marks and the sources of its alert line are in [`FlowFeedItem/spec.md`](components/FlowFeedItem/spec.md) → *The class row — D13* and rendered in `class-row.mockup.html` (board `canvas/Statuses.html`, W1-M8-02). **The law below stays in force for every row whose subject is a person or a record** (a client, a student, a payer, a payment, an order, a membership) and for `ProfileEventRow`. **Shipped until #8121 builds the class row:** `FlowCard` still draws the person-focus row for classes, so the paragraph below is the live behaviour, not history.
- **Person-focus row law (layout Smith 2026-07-09).** For an event/booking row the **left column stacks three lines** beside the accent: **studio** (context eyebrow, small `--sumi-3`, top) → **instructor's name** (the essence — `fc-title`, largest, full contrast; the person, not the venue, reads first) → **practice/class name** (detail line, `--sumi-3`; the location rides on this line when present). A row with **no named instructor** collapses to studio + the practice name as the essence (no separate detail line). **The same collapse fires on a CONSTANT tier, not only an absent one (#5948):** when the context eyebrow is identical on every row of the cell's LOADED set (≥2 rows), it is not row data and no row renders it — measured on «Клієнти», 63 rows all reading «Активний». Constancy is decided over the loaded set, never the viewport or the search-filtered view, so the eyebrow never appears or vanishes while scrolling or typing (`FeedEyebrowPolicy`); a cell whose eyebrow varies, even by one row, is untouched. The accent letter still reads the eyebrow. **Where the dropped value is shown once is an OPEN owner question** — the ring contract stays «label + count only» (§6a), so nothing is hoisted until it is ruled. **A guest instructor's eyebrow appends `" · гість"`** (#4936/DEC-105 — `IEventFeedItem.IsGuestInstructor`, populated by `DiscoveryFeedSource` from an Active `StudioCollaboration` at the row's tenant): the row is otherwise identical to a resident's, and the eyebrow is the only place that legibly says the studio's own audience is looking at a hosted guest, not an employee — text only, one neutral ink (§6a-ink below), no colour or badge — **except when the row's tenant is the viewer's own operating tenant (DEC-131, #5740): the marker is viewer-relative, and a studio's own operator is not the "studio's audience" it exists to inform.** See `FlowFeedItem/spec.md` → *Guest instructor marker*. **The detail line's glyph belongs to the PROJECTION, not to the slot** (#4023) — it is a location pin for an event because that detail *is* a place, and a projection whose detail is not a place names its own glyph; and **the accent's letter falls back to the essence when the context eyebrow is blank**, because a blank eyebrow is a legitimate projection state and a literal «?» beside a well-named row is not — and **the letter must always name the ENTITY, never a STATUS** (#4046 / DEC-081): a projection whose eyebrow carries a state word (a withdrawn plan's «Знято з продажу», a payment/debt/slot/page/client-relationship status) is not eligible for the letter either, and falls through to the essence the same way a blank eyebrow does; only an eyebrow that IS a name (a studio on an event row) may feed the letter. The **right column** carries **time · occupancy (capacity dots **with** the `booked/total` ratio beside them / spots / «Заповнено», #3342 — the dots and the number are one block, never alternatives) · booking state as a TEXT LABEL** («Заброньовано») — never a badge on the avatar. Roles are **semantic** — that is why an event, a payment and a CRM contact fit one frame.
- **#5941 — the centre-lit converging border is RETIRED; «зараз» is a persistent marker.** The lit line marked whatever sat at the scrollport centre — a scroll position, not a property of content — so after the first scroll the future/past boundary had no mark at all. It is re-founded on «зараз»: each row is now one quiet even `--line-1` hairline, and the take-lit 2px line + glow belongs to `FeedNowMarker`, a separator placed in the list at the future/past boundary that survives scrolling and whose captions («↑ попереду · зараз · було ↓») state the axis direction. The opacity ladder (§6a-floor) is untouched. Superseded text follows, kept for the record: Each row is expressed by a **BOTTOM BORDER** (`--line-1`) that carries the list's depth — **wide + take-lit + glow at the «зараз» focus** (the scrollport centre), **converging (narrower) + quiet** as the row recedes to the rim. No frame around the card; no tonal fill — the lit converging border (+ opacity + avatar aura) is the focus signal. `prefers-reduced-motion` → the list flattens further to a fully evenly-lit static list (the base treatment is already flat, #2382).
- **The «зараз» focus row's essence line is `--take-ink` bold + glow, not `--sumi` (#6340, reconciling with `FlowRing`'s active-cell language, §6a).** `.fc-focus .fc-title` breaks from §6a-ink's "one neutral ink" rule *deliberately*: at the focus row the title is no longer a neutral run, it is the row's own active-object signal — the same `--take-ink` + `text-shadow: 0 0 8px var(--take-glow)` pairing `FlowRing`'s `.fr-active-label` and `FeedNowMarker`'s `.fd-now-label` already ship. §6a-ink's "one ink" rule is untouched everywhere else in the ladder: every receded depth (`.fc-depth-1`…`.fc-depth-4`) keeps `--sumi`, and this never threads onto `.fc-studio`/`.fc-practice`/`.fc-loc`, which stay neutral at every depth including focus. It is a second, independent channel added to the line that already gets a size bump (`.fc-focus .fc-title`, ×1.06), not a new line and not a new signal elsewhere in the row.
- **Assist rows are feed rows, not a separate component.** An assist item (a suggested action — «Змінити дисципліни», «Додати подію», …) uses the exact same row law as a data row: accent + eyebrow/title/detail. It is marked as an assist purely by **its title's colour** (`--take`, the action tone) — never the green focus border, never a distinct card style, never a centred blank-state block. Assist rows sit inline in the stream, whether the feed is full (one assist among data rows) or empty (assist rows *are* the whole feed — §6a). See §4b — an action row has no Detail line; a Detail states a fact or a state in at most 40 characters.
- **Trailing affordance — chevron or inline action (`AssistRow.Trailing`).** By default an action row ends in a **chevron** (it navigates or opens a menu). A **settings line-row** instead ends in an **inline control** — a «Змінити» button, a switch, or a read-only value — supplied via the row's `Trailing` slot, which **replaces** the chevron; the row then **saves itself inline** rather than navigating. With no `Href`/`OnClick` the row wrapper is static (only the trailing control is interactive), keeping the nested control valid. No parallel row component — the same `AssistRow` serves navigable and inline-action rows by swapping only its trailing edge (smith + Zenbook, 2026-07-07).
- **Feed = projection, not a list.** Sources project into this vocabulary; the item carries its **next move** (assist / forward-navigation). **Detail = the same feed-item expanded** via master-detail (§6b), not a separate component/page. (CRM/Bookings/Payments are projection providers — see `page-canon.md`.)
- **Light static sibling — `ProfileEventRow` (retrospective lists).** The role-scoped event lists on the **Profile** hero (§5a — student «Останні заняття», teacher «Де викладає», host «Заняття в студії») render as `ProfileEventRow` (deleted, D52-E14): the same row law (accent + eyebrow/title/detail + hairline bottom border) at a **lighter, static** weight — 36px avatar, **no** capacity dots, chevron, perspective, or «зараз» focus. `Focus=Studio` swaps the circle for the squircle (place, not person); `Completed` grayscales the avatar and shows `✓ Відвідано`. It shares `FlowAvatar` + the washi tokens with `FlowFeedItem` but is a **record, not a next-move** — deliberately *not* a `FlowCard` variant, which would fork the tuning-fork sizing law (smith + Zenbook, 2026-07-07).
- **Range-pick mode (#6843).** The same grid doubles as the app's date-RANGE picker (`RangeMode`, `MinDate`/`MaxDate`, `OnRangeChanged` — see the FlowCalendar spec): two taps, the span as a tonal band, past and out-of-horizon days disabled. A form that needs a window uses this, never a pair of native `type="date"` inputs — the native control renders in the browser's locale, which the app cannot set, so a misread date silently sets the window wrong (the date-side twin of the native-time ban, #3301).
- **Light interactive sibling — `CalendarDayRow` (calendar day-panel, #6495).** `FlowCalendar`'s Month-mode day-panel renders its rows as [`CalendarDayRow`](components/CalendarDayRow/spec.md): the same row law (accent + essence/detail + hairline bottom border) at a **lighter** weight — 36px avatar, **no** capacity dots, **no** relative-day label, **no** booking/tracked distinction (#5943 — that stays one tap away in `EventDetail`), **no** depth ladder or «зараз» focus — but, unlike `ProfileEventRow`, it keeps an **`OnOpen` callback** (not `Href`): the day-panel's entire drill-in is selecting a row to open `EventDetail`. The studio eyebrow follows the same constant-collapse rule `FlowCard.HideEyebrow` already uses (#5948, `FeedEyebrowPolicy`), decided over the day's own loaded set. **Week-mode's list keeps `FlowCard` unchanged** — it is architecturally the multi-day mini feed drum (shared `fcal-depth` ladder, its own «зараз» marker), not the bounded single-day list this sibling targets. A lifecycle status indicator (open/live/awaiting-close/closed) was asked for alongside this trim but needs data plumbing `IEventFeedItem` does not carry today — split out as a follow-up (see the component's own spec → *Discrepancies*).

## 6a. Стрічка — flow-feed groups (ring of feeds + active flat list)
> **D13 (DEC-200) — the filter.** A **56px FAB** (right 16, bottom 96) → a **fan** of categories (right 20, bottom 166, `column-reverse`) → a **category card** as a sheet. A tap on the scrim with a card open returns to the fan; «×» on the FAB closes all. **Search is the category «Пошук»** (the card links «Шукати в усіх стрічках»); there is no search in the header. The view **«Відкриті»** is the default, not a narrowing, no badge; it means *not a draft and (not done or has an alert that needs an action)* — a finished class with «Відмітьте присутніх» stays visible (D13-F6). An active narrowing shows a summary line under the tabs with «Скинути»; the FAB badge = the number of active categories. **From 768** the categories are a row above the list and the card is a popover at its button. Filter-card title — 22px. This supersedes the plate-as-filter and the «`?q=` in the header» wording below (DEC-184/185). The full contract is §6a-filter below and `components/FlowFilter/spec.md`. «Under the tabs» is positional: the line is a row of the list at its «зараз» end, not in the pinned stack (spec Decision 4; page-canon §6 → *A narrowing names itself*).


Visual canon: `docs/ui/pages/me/feed/mockup.html` (flat list, no 3D — smith 2026-07-11, #2382). This has flip-flopped three times: flat (smith 2026-07-07) → barrel restored (smith 2026-07-09, #1943) → barrel tuned gentler (#2372) → flat again (#2382, this canon). Canon = newest by date — the vertical стрічка is flat.

- **«Актуальне» is the nearest events only (#6833, owner ruling 2026-10-02).** Its window is running-now → `now + 7d`, nearest first — no ended events (the pending trust-reflection row is the one exception, on its own lookback). Repeated tracked classes of one teacher collapse to the next occurrence with a «ще N» hint (`IEventFeedItem.SeriesMore`); own commitments are never collapsed. Full ruling: [`pages/me/feed/spec.md`](pages/me/feed/spec.md).
- **Стрічка = flow-feed GROUPS.** A flow-feed is a **subscription to role-related events** (a lens on the system's event stream). The page shows the groups as a **horizontal RING of feed tabs** at the top, **flush under the header** — a thin **symmetric** tonal band (equal top/bottom padding — never top-heavy), **dissolving into the page tone at both edges — as an opaque tonal gradient, never a `mask`** (§6a-edge below), separated from the feed below by a **hairline divider** (`--line-1`, faded out at its own ends so it never pokes past the dissolving band). Within the ring: the active tab is **centred and full**, neighbours **peek** (receding via **scale + a quieter ink** — a barrel turned sideways, foreshortened by scale, **never `rotateY`/`perspective`**: labels must never tilt or distort — and **never a group `opacity`**, which composites the peek label below AA: measured 2.25:1 live, #3571), the ring **wraps** (after the last comes the first), with a **snap ratchet** (по одному by default) and **fixed vertical stripe separators** between labels. The ratchet reads as the **ring ROTATING** — the whole **track slides** one position, labels moving together, the new centre arriving from the edge (эталон `components/FlowRing/mockup.html` `.track{transition:transform}`); the stripes stay fixed. Label + count only (no sub-text). **On desktop the ring stays full-width above the master-detail split** (§6b) — it never shrinks to fit beside the pane. *(This is the FEED ring, whose master-detail is a row drill-in; the SETTINGS surface reuses this ring look on narrow but **suppresses** it on wide, because its master list already is the category nav — `page-canon.md` §5b rule 5.)* **Default active = «Актуальне»** — the **role-scoped commitment aggregate**: events tied to the active role by an **own or tracked/followed commitment**, on a **week ±** axis (future commitments above «зараз»; the past **~week** below, scrollable back → the **«в календар»** terminus — that past scroll-back **is «Історія»**, not a separate tab). For a student a **booking is a commitment**; teacher/studio see their role's commitments. **Feeds are role-scoped and never mix — the role switch is the only separator.** Other cells are narrower role-scoped lenses (student: «Мої вчителі» · «Мої студії»; teacher/host: Розклад · Учні · Студія). Activating a cell **displaces the current** — exactly one feed is active at a time. (Full IA: `pages/me/feed/spec.md` → Feed model, #2061.)
- **SUPERSEDED BY §6a-filter (DEC-185 / DEC-200, owner 2026-10-12, spec-first #8114) — in force in code until slice S2 (#7313) moves the period and sub-view axes into the filter.** From then on the plate holds **nothing** (the period is the category «Період», the sub-view the category «Вид», «Прочитати все» an assist row — D12-B5), so an always-present empty plate has no subject and its fixed height (#3332, #7218) is reopened by S2 together with the guards that pin it (`FeedTopOccluderCssGuardTests`, `FeedWideOffsetTests`). The narrowing's own line is a row of the list at its «зараз» end, not part of the pinned stack, which keeps the geometry #3332 protects. The paragraph below is the shipped behaviour and stays as the record (canon-changes.md R20).
- **The plate, fused flush to the ring (no gap — one continuous plate) — present in EVERY cell and every state once an actor is resolved, at ONE fixed height.** It sits in the **pinned header**, so its presence is a **geometry** decision, not a content one (#3332, Smith 2026-07-28): the pinned stack once measured **157px** in a busy cell and **109px** in a quiet one, so switching cells moved the whole feed by **48px** — and a ring exists so that changing cells changes the content and nothing else. **What it holds changed in #6172 (owner-ratified 2026-09-24):** on a cell with a «зараз» axis, the **period scope «Сьогодні · Тиждень · Усе»** (`FlowSegmented`, §2 — every segment but «Усе» looks forward from «зараз», which is how it absorbs #6140's «Показати минуле»); on every other cell, **nothing — an empty plate of the same height**, never an inert control (an inert control reading as a working one is what #6167 was filed about). **The search is no longer here:** it searches every cell the actor reaches, so it belongs to no one cell and lives in the top-bar (`page-canon.md` §1, `FlowHeaderSearch`); a cell reached from it opens already filtered (`/me/feed?group=…&q=…`). With the search out of the pinned stack, #5593's deferred count-gate question has no subject left. *(The «в календар» terminus keeps its own count-gate — it scrolls with the content and moves nothing that is pinned; `pages/me/feed/spec.md`.)* The plate **dissolves at its edges the same way the ring band does** (§6a-edge below) — only its own tone transitions, never the control on it. **No title header** above the list — the active group is already named in the ring. **Empty feeds carry no CREATE toolbar** — the «Додати подію» assist row is the one create affordance (#2497), not a toolbar button (see §6b); the plate itself stays, per the geometry rule above.
- **§6a-subview — a sub-view is a FILTER, never a sibling cell [target: the category «Вид» of §6a-filter, DEC-185; «on the plate» and «ONE axis at a time» are shipped behaviour until S2, canon-changes.md R19] (#6263 Principle B, owner 2026-09-25; spec-first #6267).** When one cell's rows split into views an operator switches between — issued memberships vs. the plan catalogue, bookings vs. the waitlist, open classes vs. drafts — the split lives **inside** the cell, as a **sub-view axis on the plate**, not as a second ring cell with its own button. The ring names jobs (page-canon §6 → *Ring composition*); a sub-view is not a job.
  - **Two distinct bases justify a split, and a fold must name which one it rests on (#6296).** «Абонементи»'s issued/plans split is a **same-subject** split — "a plan and a membership are one subject: the offer and one purchase of it" — one continuous relationship read two ways. «Студії»'s leases/requests split (#6296, folding «Запити» and «Оренда приміщень») is a **same-job** split instead: two *different* aggregates (`Leasing.HostLease`, `Practitioner.StudioCollaboration`) that answer one recurring question — "what is in flight between me and the studios" — asked from either side, never the same live thing at once. Both are legal grounds for a sub-view; neither is §6a-subview's only basis, and a fold that is same-job rather than same-subject should say so rather than silently riding on the same-subject wording.
  - **The plate shows ONE axis at a time.** On a cell that declares sub-views, the plate's centre carries the **sub-view selector** (`FlowSegmented`, §2 — same sliding line, same 76px segment floor, same centred span the period scope uses on a plain cell). The period scope does not vanish: it collapses into a **44px period key** anchored **beside the axis's left edge** (4px gap — anchored to the axis, not the plate, so the axis stays centred whether the key is there or not; Medium-tier **`filter`** icon — never `calendar`, which is the dock's «Календар» navigation; accessible name «Період: <active>», `aria-expanded`). **While a period is narrowed the key is lit** (`--take` ink + a 6px dot) **and the list's first line names it** — «Період: Тиждень · Усе», the «Усе» action being the same restore the period-filtered-empty state carries. The key says *that* a filter is on; the line says *which*. *(#6382, owner ruling 2026-09-27: the key used to sit at the plate's left end with a `calendar` glyph, 216px from the axis at 1440, and a narrowed period left the plate pixel-identical to «Усе» — measured on staging.)* Tapping the key swaps the centre to «Сьогодні · Тиждень · Усе»; picking a period swaps the sub-view axis back. **The plate stays 48px** (#3332) and «Прочитати все» keeps its right-end place (#6257). Measured live on staging at 390px (#6382, 2026-09-27): two 88px segments span 107–283px; «Розклад»'s three segments span **74–316px**, because their labels are wider than the 76px floor (the computed 81–309 assumed the floor); «Прочитати все» at 334–378px by its CSS. The key, beside the axis: 59–103px on two segments, 26–70px on «Розклад»; 584–628px at 1440. No overlap. **One behaviour at every width**; 1440px shows the same plate, centred in the list column.
  - **Why not both axes inline:** a second segmented beside the period needs 456px at the segment floor against 314px available with «Прочитати все» present. **Why not chips in the ring's peek or a sheet:** the first rebuilds the sibling cells this rule removes (§6a-group: a ring cell names a live feed), the second hides the active sub-view and costs two taps for the axis used most.
  - **The period follows the ACTIVE sub-view, not the cell.** `HasTimelineAxis` is computed from the active sub-view's role. A **timeless** sub-view (a catalogue — «Види» of «Абонементи») shows **no period key** and applies no period filter; the persisted period cookie is untouched and applies again on the dated sub-view.
  - **URL:** `?group=<cell>&view=<sub-view>`. No `view` → the cell's **default** (first) sub-view; an unknown `view` → the default, silently, exactly as an unknown `group` falls back. Switching sub-view rewrites the URL with `replace: true`; switching ring cell drops `view`. A **retired cell id** keeps working **permanently** through an alias map in `FeedGroupPolicy` — `?group=<old id>` lands on `?group=<parent>&view=<sub-view>` (the epic's redirect rule; an alias is never removed, since old links and bookmarks outlive the fold). In order of evaluation it is resolved **before** the facet switch (`FeedPage`'s #2479 rule), so the facet that owns the parent is the one activated. An alias may name a **different parent per facet** when the old cell served two facets (a Teacher's drafts belong to «Розклад», a Host's to «Студія» — #6269); each fold's own spec states its mapping. The last sub-view is remembered per cell for the circuit, not persisted.
  - **Each sub-view renders its own create assist row** (`fd-ct`, §6b) — the plate gains no create control. **Header search** (`?q=`) filters within the **active** sub-view; the period stops applying under a search as it already does, the sub-view does not (it is a part of the list, not a narrowing of it).
  - **Counts:** the ring badge is the **sum** over the cell's sub-views, and «Прочитати все» marks the **whole cell** read — the plate's count and the ring badge stay one number (#6257). A per-segment count is **not** part of this rule.
  - **Cost, stated:** changing the period on a cell with sub-views is two taps instead of one. Accepted — the period is persisted and rarely changed; switching sub-view, the frequent move, drops from a ring ratchet (or a section exit and re-entry — «Бронювання» and «Черга» sat in different sections) to one tap.
- **§6a-filter — the unified filter: FAB → fan → card (D13-F1…F6, D13-A5, D13-L4/L7; DEC-184/185/188/200; spec-first #8114).** One narrowing control on every list surface except the profile (D11b); the full contract is [`components/FlowFilter/spec.md`](components/FlowFilter/spec.md), the render the old `mockup.html` (removed, #8174 — see `board-index.md`), the boards `canvas/FeedFan.html`, `FeedCard.html`, `FeedSearch.html`, `FeedNarrowedDark.html`. The rules that bind other components:
  - **Shape.** A 56px **glass** FAB (right 16, bottom 96) opens a **fan** of 48px category buttons (right 20, bottom 166), a tap on a category opens its **card** — a `FlowSheet` with no back arrow; the scrim returns card → fan, × closes all (D13-F1/F2, D12-A2). Everything over content is glass (D13-L4); the dock stays above the card (D13-L1); one floating element at a time (D12-C3).
  - **Search is the category «Пошук»**, writing the same `?q=`, with the link «Шукати в усіх стрічках →»; the app-header search field is retired (D13-F3, `FlowHeaderSearch`). The card has no own «Очистити» — «Скинути» is the one reset (spec Decision 10).
  - **«Відкриті» is the default view and not a narrowing** — no badge, not in the summary (D13-F4); it includes a finished class with an action alert (D13-F6, S2).
  - **A narrowing names itself** (page-canon §6 → *A narrowing names itself*): a summary line — a row of the list at its «зараз» end (#6388), not in the pinned stack — values only, « · » between categories, «, » between values, `+N` on overflow, «Скинути» always visible, clearing every category **including `?q=`**; the FAB badge is the **number of active categories** (D13-F5, newer than D12-B5).
  - **Categories are composed from the cell's properties** (D12-B4); one with ≤ 1 value is not drawn; a view (Місяць / Тиждень / Список) is not a category (D12-B1); the profile has none.
  - **From 768 there is no FAB** — the categories are a row above the list and the card is a popover under its button (D13-A5).
  - **Not copied:** `FilterRail.dc.html` (back arrow, «Скасовані», hard-coded colours, non-glass FAB).
  - **Status:** specced in S0 (#8114); built on the studio schedule, phone, with «Пошук» and «Дисципліна» only, by S1 (#8115); the rest of #7313's slices wire the other categories and surfaces.
- **§6a-group — SUPERSEDED (owner ruling 2026-10-08, #7184: «Убираем группирование»).** The Стрічка ring is **one flat ring of feed cells** again: no section cells, no descend, no return/parent cell at the wrap seam, no `Cue` chevrons. The two-level ring (#4800) existed because a host's ring resolved to 18 cells and put «Клієнти» eight ratchets from «Актуальне»; the launcher menu («Меню») and the settings reorganisation (#6941) moved catalogues and settings out of the feed, the cell count fell, and the grouping now confuses more than it helps. What survives of the old rule is only the **distance argument**: a ring is a control whose promise is that the next lens is one step away, so a role whose ring is long is a reason to move cells out of the feed (page-canon §6 rule C), not to add a level. **Measured at the supersession:** Student 4 cells, Teacher 8, Host 11 (10 without Pro) — Host is still past ~7; the owner was told and chose to flatten anyway. The flat order is the existing **§2902 anchor law** unchanged: «Актуальне» is the physical centre and the default active cell, the rest are ranked by operational frequency (`FeedGroupPolicy` per-facet rank list) and fanned out alternating sides — deterministic, never registration order. A ring cell carries its own `Count`; there is no section sum. Everything else in §6a (gesture, edge dissolve, peek, sub-views) is independent of levels and stands.
- **§6a-gesture — a swipe is the RATCHET, not a scroll; one gesture moves exactly one cell (#4770).** The ring has been tap-only since it was written: `GoPrev`/`GoNext` fire from the peek buttons and nothing else, so the only way to reach the next lens is to hit a half-faded cell at the band's edge. The owner asked for scroll/swipe. What is added is an **input**, never a second mechanism — the ring gains no new state, no new geometry and no second way to be somewhere.
  - **One gesture = one ratchet, and momentum buys nothing.** A long flick and a short drag both move one cell; a fling does not carry the ring three cells on. This is not a simplification: the ring is a **snap ratchet** (§6a, «по одному»); a gesture that positions it freely is describing a scroller the ring is not.
  - **Direction follows the track, not the content.** Dragging left moves the ring the way the track slides when the next cell arrives — drag left → next, drag right → prev. The animation the gesture triggers is the **existing** slide; nothing new is drawn.
  - **The track does NOT follow the finger.** There is no rubber-band, no 1:1 drag, no partial cell. Recognition happens on release (or on a wheel's accumulated horizontal delta), and then the ring ratchets exactly as a peek tap does. A track that tracked the finger would promise the free positioning the previous rule denies, and would have to be un-promised at release.
  - **The gesture must never steal the feed's vertical scroll.** The ring is a pinned **occluder** over a scrolling drum (§6a-edge) and sits across the top of the scrollport, so a band that swallowed vertical intent would trap the scroll at the top of the page. Two consequences, both mandatory: a pointer gesture claims the ratchet only when it is **dominantly horizontal**, and a **vertical wheel over the band scrolls the feed, exactly as it does over any other pixel of it**. Only horizontal wheel intent (`deltaX`, or a shifted wheel) ratchets. On a mouse with no horizontal wheel the ring is therefore still tap-and-key operable and nothing is lost — which is the correct trade, because the alternative is a band that eats the page's scroll.
  - **The tap affordance is never removed.** Peek cells stay real buttons. The gesture is additive, and a surface where the only way to move is a gesture nobody announced is a "gesture only its designer knows about".
  - **←/→ ratchet the ring, and this is where that promise is finally kept.** The `FlowRing` spec's Accessibility section has said "Keyboard ←/→ to ratchet" since it was written while no key handler existed anywhere in the component (recorded as a gap by #4800 rather than deleted, on the grounds that a key handler on the shared primitive belongs with this gesture work). It is the same ratchet as the swipe and the tap — the third input to one mechanism, not a third behaviour.
  - **All three inputs live on `FlowRing` itself**, so the settings drum (§4a) and the Стрічка ring gain them in one change and cannot diverge — the same reason §6a-edge puts the edge treatment on the primitive rather than in each consumer.
- **§6a-edge — the feed-top plates dissolve by TONE, never by transparency (#2975).** The ring band, the indicator-dots row and the period plate are one pinned stack of `--paper-1` plates that the feed scrolls *under*. Two requirements meet at their edges and only one technique satisfies both. They must **occlude** — a plate that is transparent anywhere lets an avatar or a `:hover` highlight bleed through the band, which is what a `mask` on the plate caused and what **#2959** removed the fades to stop. And they must not **terminate**: a plate ending in a hard straight edge is a stroke drawn in tone, which §0.2 forbids. So the edge treatment is an **opaque horizontal gradient in the plate's own background** — `--paper` (the page tone) at both edges, `--paper-1` across the middle. Every pixel stays opaque, so nothing bleeds; the tone arrives at the page's own value by the time the plate ends, so there is no edge to see. **A `mask`/`-webkit-mask` on any of these three plates is off-canon** — it fades the plate's *background*, not just its content. The ring's label overlay (`.fr::after`) follows the same rule: it dissolves the peeking labels **into the tone the band edge is arriving at**, not into a flat band colour that would repaint the hard edge on top of the gradient. Same law for the hairline: fade its ends rather than running it full-width into the gutter. The treatment belongs on `FlowRing` itself — `SettingsShell` pins the same ring and must not diverge.
- **Flat scroll-driven list, no 3D (smith 2026-07-11, #2382 — see §6's reversal history above).** The active feed is a **scroll-driven vertical list** below the ring (**edge-to-edge — full width, only minimal side gutters; never a narrow centred column**; on a phone the day-group hairline and the row separators are inset like the text — x = 16, 358 wide — as boards `Actual` / `ActualDone` draw them: the board is the visual source, owner answer on #10111, 2026-11-12): rows **fade by opacity and the bottom-line's width alone** as they recede from the scrollport-centre «зараз» row (full opacity, take-lit). No `rotateX`, `scale`, or `perspective` — those distorted real content across two prior tuning passes (#1943, #2372). CSS scroll-timeline (`animation-timeline: view(block)`, `cover 0%..100%`). `@supports not (animation-timeline: view())` → the same flat, evenly-lit list with the animation simply disabled (progressive enhancement has nothing left to fall back from).
- **§6a-floor — a depth ladder's opacity floor is DERIVED from the ink it fades, never chosen by eye (#3572).** Row opacity composites the row's **text**, so the deepest rung is whatever alpha still leaves that row's ink at **AA 4.5:1** against `--paper` — for `--sumi` that is `.674` light / `.513` dark, hence the shipped floor **`.68`** (`fd-depth`, `fcal-depth`, `.fc-depth-4`, and the `@supports`/`prefers-reduced-motion` static branches alike; the last matters most, since a motion-sensitive reader cannot scroll a row to centre to read it). **The law is about depth ladders, not about the feed** — `fcal-depth` (FlowCalendar's day-panel rows *and* week list, one keyframe set for both) shipped at `.28` for as long as this clause named only the surfaces #3572 happened to measure, which was every surface reachable from `/admin/schedule`; #3576 brought it to the same floor. When a new ladder appears, it inherits this clause on the day it is written, not on the day someone measures it. Before #3572 the floor was `.50` and a row title read **2.85:1** — 87 of 134 text elements on one page below AA — which is why *"the receded rows are only a preview"* was rejected as a defence: they are real, readable content. Two consequences bind future tuning. **The floor moves when the tokens move** (they did in #3571), so a retune recomputes rather than reuses a number. And **a ladder that needs more separation than `.68→1` allows must take it from a channel that composites no ink** — line-length convergence, or the §6 tone-step — never by dimming further. Note what #3572 did *not* do, so the next author does not mistake the rule for a description of the code: it raised the floor and changed nothing else. The belt's opacity span is now `.32` where it was `.50`, the two outermost rungs sit `.68` and `.70` — 2% apart — and `fd-line` is already flat across that same outer region (`0%` and `19%` are both `width: 55%`), while belt rows render `BeltManaged=true` and so carry no `--k` at all. **Rows at ±3 and beyond are therefore near-indistinguishable in every surviving channel.** That is the accepted cost of ruling B; if the depth cue there matters, the fix is widening `fd-line`'s outer marks, not reopening the floor. **Known residual (#3577):** `--sumi-2` needs `.87` and `--sumi-3` `.997` in light, so a receded row's *secondary* line is still under AA at `.68` — 59–60 elements on a populated feed. The live guard **names** those elements in every run rather than excluding the ladder silently, and #3577 holds the two ways out (promote the ink, or recede the secondary line by tone). Neither is "lower the floor".
- **§6a-ink — inside a depth ladder there is exactly ONE legal neutral text ink, and it is `--sumi` (#3577, owner ruling 2026-08-05).** The floor clause above fixes the row's *primary* ink and cannot reach its *secondary* line, and the reason is arithmetic, not tuning: at the derived floor `.68` a secondary ink needs an alpha it does not have (`--sumi-2` needs `.87` light, `--sumi-3` needs `.997`), and **`--sumi` is the top of the ink ladder** — there is no darker text token to promote to. So a ladder offers no tonal headroom at all: any neutral run that must be read inside one takes `--sumi`, and **hierarchy inside a receded row is carried by SIZE and WEIGHT, not by tone** (in `FlowFeedItem`: 16px/600 title against 11px/400 secondary). This is the accepted cost of the ruling — the right column's old three-step tonal read (`--sumi` time · `--sumi-2` occupancy · `--sumi-3` day, #3342) collapses to one ink, deliberately. **Why it is declared on the ROW and not on each ladder host:** the alternative — a `::deep` override per host — is precisely the shape that let `fcal-depth` sit at `.28` for weeks after #3572 (see above), so the rule lives in the component that owns the ink and every present and future ladder inherits it unasked. **The rule is scoped to NEUTRAL ink only.** A run whose colour carries meaning (`--take-ink` booked/trust/attended, `--ouchre` missed/full) may not be flattened to `--sumi` without destroying the signal, so those are *not* covered here and are still under AA inside a ladder; `--ouchre` was worse than that and failed AA as text at **opacity 1** in light (2.82:1) — a token defect a ladder rule could not fix; **#3590 fixed it** by splitting off `--ouchre-ink` (and `--rose-ink`), so a semantic label now clears AA unfaded and is under AA only when its row recedes. That remainder is the **named residual** of this clause, and the live guard names those elements rather than excluding them.
- **Ordering & focus:** time flows **top→bottom — upcoming/future above, history below**. The focus is the **single «зараз» item** (the one nearest *now*), sitting at the **scroll centre** when the list opens; items extend **both upward (future) and downward (past)** away from it — *not* a top-anchored list that only recedes downward. The **«зараз» row** reads by its **take-lit + converging bottom border** and the drum's full-size, full-contrast centre (§6). The drum **fills the column height** top→bottom (rows distribute across the cylinder — **never clumped in the middle with empty top/bottom**). An **empty** feed shows role-contextual **assist rows on the same drum** — they *are* the feed, so an empty feed reads like a populated one (no special blank layout, no centred assist block — §6); a **sparse but non-empty** feed shows its real rows and, past the threshold, the **«в календар»** terminus as its finite tail — end-of-feed is terminus-only, never a filler card (#1955). **Future ≠ completed** (rescoped by #3081 — see §6c). History ends with a **«в календар»** terminus, not infinite scroll. **The «зараз» focus, the foreshortening and the past-mark are OPERATIONAL scaffolding (teacher/host facet). On the client/student facet the feed is a flat living stream** — the drum is retired for an even-weight list, and finished rows age out unmarked (`#3334`; `pages/me/feed/spec.md` → *Living stream*, §6c). The stream still opens at the present and still shows each row's time; it just does not build a lit axis out of it.
- **Lines only.** Each item is expressed by a **BOTTOM BORDER** (`--line-1`) — no frame, no card — whose **width converges as the row recedes** (the drum's foreshortening) and lights to the take line + glow at «зараз». The **horizontal ring** separates its labels with **visible vertical stripe separators** (`--sumi-4`, a **fixed px height** — a `%` height collapses to `0` on the auto-height flex bar, the long-standing reason they were invisible).
- **Empty feed → a suggested action** (assist — the feed offers what is relevant in it when it has nothing; future: prediction), never a blank state.
- **The gallery (profile) is the same drum, horizontal** — centre tile in focus. The vertical стрічка and the horizontal gallery now share the drum treatment (the 2026-07-07 flat interlude is over).
- `prefers-reduced-motion` → the drum flattens to an evenly-lit static list (no depth/parallax); the gallery drum flattens to a plain strip.

## 6b. Master-detail & nested create-menu (drill-in law)
> **D13 (DEC-207, D13-A2).** From 768 the detail is a **panel on the right**; the list stays visible and the selected row is highlighted; contextual dock keys (Пауза, Змінити, Записатися…) are a glass action bar at the bottom of the panel.


- **Every feed-row drill-in — item-open or a nested menu — uses the same `FlowMasterDetail` component** (`Master`/`Detail` render fragments, `DetailOpen` bool, `Sheet` bool). **Narrow (mobile) → bottom sheet** (`Sheet="true"`): the sheet rises over the **dimmed** master list, which stays visible underneath (never fully replaced — the user keeps spatial context). **Wide (desktop) → side-by-side detail pane** beside the master list; **the ring stays full-width above the split** (§6a) — it is never squeezed to fit next to the pane. This is a **CSS breakpoint, never `if (IsMobile)`** — one component, two layouts. *(The full-width-ring-on-wide rule is the FEED's, where the ring selects the lens that fills the master list; the SETTINGS surface suppresses its ring on wide, since its master list already is the category nav — `page-canon.md` §5b rule 5.)*
- **Detail content is the item, actions on the contextual nav-dock.** The item-open detail (`EventDetail`, #2004) renders the event — focus = the teacher's name, class as sub-line, time · hall · capacity meter · **price(UAH)** · booking state. Its **booking actions morph the persistent nav-dock** rather than growing an inline button row: while a detail is open the dock replaces Стрічка·Календар·Профіль with **«Назад» + the state action** (Записатися / Долучитись / Скасувати), re-entered on every state change and exited on dispose (`ShellDockState`). This is the same detail on the feed (`pages/me/feed`) and the calendar (§5, #2245) — one component, one action surface.
- **Detail-sheet family — one detail per feed-item kind, one grammar for all of them** (#2416: `StudentDetail` #2417, `SpaceDetail` #2429, `PaymentDetail` #2434, joining `EventDetail` #2004; `DebtDetail` #3478 — an unsettled ORDER is a different kind from a payment, and reusing `PaymentDetail` for it would mean synthesizing a payment that does not exist; `RentChargeDetail` #4642 — a teacher's rent OBLIGATION to the studio that hosted them is a different subject again, its own aggregate (`Leasing.RentCharge`) and its own next-move (settle/waive); `HostLeaseDetail` #4646 — a host lease is not money at all but a **permission** over a hall and a window (`Leasing.HostLease`), whose next-move is withdraw/end; `LearningPathDetail`/`EnrollmentDetail` #5241, spec-first — a curriculum's own subject is neither money nor a permission but **progress through an ordered set of steps**, and the two split by WHO the next-move belongs to: `LearningPathDetail` is the studio's read-only review of everyone enrolled (no domain mutation of its own — lifecycle lives on the editor, «Види абонементів»'s own precedent), `EnrollmentDetail` is the enrolled client's own working surface, where `Enrollment.MarkStepComplete`/`Withdraw` are actually called); `CollaborationRequestDetail` #5655, spec-first — the MIRROR of `HostLeaseDetail` from the other side of the same question: a practitioner asking a studio for space (`Practitioner.StudioCollaboration`, still `Invited`) rather than a studio offering its hall, and its next-move is withdraw ALONE — only the studio may answer a request (DEC-129), so accept/decline would be offered-then-refused. A group whose rows carry a **different kind** of next-move gets its **own detail component**, never a per-row button and never a bespoke dialog opened straight off the row. Every member obeys the same law:
  - **Shell:** `ctx` eyebrow → **serif focus** → sub-line hero, then optional icon line-rows; scoped `.<xx>-shell` / `.<xx>-hero` classes mirroring `EventDetail`'s. Nothing is a bordered card.
    - **Documented exception — `EventDetail` (#6611, revised #6668).** `EventDetail` no longer follows this shell: its header is **two mirrored identity rows** (a primary teacher row reading left to right, and a quieter studio row that is its mirror image — face slot on the right, text right-aligned; teacher first and the `<h1>`; no follow control — that lives on the profile pages) ending in a hairline divider; then an **event-information block** (an 88px thumbnail beside a four-row column — class title, day · time, duration, and the fill as the feed card's six dots plus the exact ratio, no hall line — then the description); then a second divider and a **price-and-payment group** — the price with any discount badge, a status line, a labelled **pay-choice radio group of full-width rows** (or a one-line fact) and a cancellation-terms line — instead of `ctx` eyebrow → serif focus → sub-line, then icon rows. Its dock carries «Назад» and exactly **one** short Primary key, «Записатися». `StudentDetail`/`SpaceDetail`/`PaymentDetail` keep the shell above unchanged; whether the family follows `EventDetail` is an open owner question, not decided by this change. Rationale and the owner's words: `components/EventDetail/spec.md`. **Its own prefix, in its own `.razor.css`, is a CORRECTNESS rule and not a naming convention (#5176)** — Blazor rewrites a stylesheet's selectors to match only the component that owns it, so a member that writes a sibling's class name into its markup inherits the NAME and none of the RULES and renders as raw browser defaults. Nothing warns: the build is clean, the bundle really does contain the rule, and a grep for the class finds it. `DebtDetail` shipped that way — sixteen borrowed classes, its payment-method radiogroup three default grey buttons — and so did `RentChargeDetail`'s hero and rows; both were found by an owner looking at a screen, months after `CreditDetail.razor.css`'s header comment had named the mechanism and both victims. **A rule recorded only where nobody reads it is not recorded**, which is why it now lives here and is held by `ScopedCssBorrowGuardTests` rather than by memory. A class genuinely shared across components belongs in a global stylesheet, never borrowed across scopes.
  - **Focus = what the decision is about**, not the record's name: the *person* on `EventDetail`/`StudentDetail`, the *class* on `SpaceDetail` (an unclaimed slot has no teacher yet), the *amount* on `PaymentDetail`, the amount still **owed** — not the price — on `DebtDetail`, the amount **owed to the landlord** on `RentChargeDetail`, the **grantee and the window** — not the rate — on `HostLeaseDetail` (the decision there is whether the permission stands, and the rate is a term of it); the **studio and how long it has been waiting** on `CollaborationRequestDetail`, which has no terms at all to focus on — nothing has been agreed yet; **the curriculum's state and who is moving through it** on `LearningPathDetail`, and **the client's own progress through it** — not the curriculum's own fields — on `EnrollmentDetail`.
  - **Actions live on the dock, never in the body** — `Dock.Enter()` on selection-change, `Dock.Exit()` on dispose. **The exit key is «Назад» with the `back-arrow` glyph, never «Закрити»/`close`, and it is present in every state** (a morphed dock is never a dead end): every member of the family is reached by drilling into a feed row (`FlowMasterDetail`), so leaving it is *back*-navigation, not dismissing something opened over the surface — that distinction is what `close` is reserved for (a dialog/overlay you dismiss, not something you drilled into; §6b's own "MUST NOT open another sheet" rule means no member ever needs it). One shared factory (`DockKey.Exit`, #2491) builds this key for all four members and for `EventDetail`'s in-step «Назад» — never a per-component literal. A **destructive** dock key (`EventDetail`'s «Скасувати», which revokes a commitment) never reuses `back-arrow` *or* `close` — it takes its own glyph (`cancel`, a circled void mark) so a benign exit and an act with consequences are never one glyph wearing two meanings. The **primary key is gated on the state it acts on** (absent when it no longer applies — an already-greeted student; disabled while a request is in flight or until its required input is chosen).
  - **The body may own an _input_, never a _trigger_.** `PaymentDetail`'s method choice sits in the body because it is the accept's input — the dock key simply stays disabled until it is picked, rather than a second sheet opening to ask.
  - **It may also own a READ-ONLY detail — a body region the dock has no action for (#3111).** The rule above bans a *trigger* because a trigger is a second way to start something, and the dock is the only way. A body region that starts nothing is not that: it is more of the item, revealed either **on request** (a dock key that opens a read-only step — Conduct's **Sealed** state is exactly this, the same roster with the seal key gone) or **auto-loaded for its audience** when the reveal need not cost a tap (#3298 — «Хто записався»'s dock key was retired: the list is already gated to the host/instructor, and a read-only region that audience is entitled to see may simply load on open; the load stays gated to that audience so an unentitled viewer triggers no query). Either way the drill-in law stays intact around it: the dock still carries «Назад», the region still lives in the body and never in a sheet, and **its rows may carry their own affordances only when those act outside the app** (a `tel:` / `mailto:` hand-off, `#3111`) **or only navigate to another thing's own surface** (a link that changes nothing — `PaymentDetail`'s CRM-card glyph, #6142, and its «За що» row to the class / order / membership a payment settled, #6322) — a row control that mutates FlowOS state is the per-row button §6b forbids, and belongs on the dock. A navigating row leaves this sheet for another surface; it never opens a sheet over it (the rule below). The distinction is not decorative: «Записатися» on a row would be a second action surface competing with the dock, while «зателефонувати» leaves the application entirely and competes with nothing.
  - **Failure renders in the sheet, not the row** — the localized domain error appears under the body (`flow-inline-message-error`), the row stays in the drum, and the key re-enables so a transient failure can be retried. **Success mutates the feed in place** (the item leaves the drum) and closes the sheet.
  - **Re-entrancy guard:** the host reuses one instance across selections, so a member refreshes its dock and resets its state **only when the selected item actually changes** — never on the feed's re-renders (search keystroke, scroll).
  - A member that needs no fetch (everything is already on the loaded row: `StudentDetail`, `SpaceDetail`) carries **no loading/error state**; `EventDetail`, whose target genuinely changes server-side between list-load and open, re-fetches by id. **`PaymentDetail` is a second, narrower exception (#6142):** its core content (amount, method rows, settled record) is still entirely off the loaded row and carries no loading state of its own, but its contact-reach row (tel:/mailto:/CRM-link) resolves through its own by-id fetch (`IHostPaymentClient.GetAsync`) because the client identity that fetch needs is deliberately absent from the feed row's own `PaymentFeedItem` (#5698 — the row's subject is the settlement record, not the payer). No skeleton for it: the reach row simply appears once resolved, same auto-load-no-key shape as `EventDetail`'s own roster (#3298). See `docs/ui/components/PaymentDetail/spec.md` → *Behaviour notes*.
  - **A detail sheet MUST NOT open another sheet (#2494).** The action lives on the **dock**; its **input lives in the sheet's own body**, as a step. `PaymentDetail`'s method chooser is the shape: pick a method in the body, confirm on the dock — nothing nests. A nested `.scrim` + `.sheet` inside a detail is a **violation**, and not merely stylistic: `FlowMasterDetail`'s detail pane is `position: fixed; z-index: 1`, i.e. a **new stacking context**, so a nested sheet's `z-index` is re-based and lands **under the nav-dock** — a surface the user can see and cannot reach (reported twice on `EventDetail`'s booking and cancel sheets). **Do not fix such a case by raising `z-index` or portaling the sheet out**: both preserve the sheet-inside-a-sheet the law forbids. Move the input into the body and the third layer disappears by construction. **The same law gives §4 «Grouped actions» shape (a) its detail-sheet form (owner ruling 2026-09-27, #6433):** a body FlowPlate of **hand-offs** (actions on *other* aggregates, `DetailSheet/spec.md` → *Body handoffs are not dock keys*) whose key holds a group does not raise a menu sheet — it **discloses a sub-row inline**, directly under the plate, same key geometry one step sunken, `aria-expanded` on the key, one group open at a time, a group of one acting directly. First instance: `CrmClientDetail` (Написати · Записати ▸ · Оплата ▸, `components/CrmClientDetail/mockup.html`).
- **Create affordance.** A creator feed (teacher/host) carries a **«Додати подію» assist row** in the stream (not a toolbar button). It opens the **create form directly**; the event type (Заняття · Серія занять · Майстер-клас) is chosen **inside** the form, at its top, and the selected type drives which controls render. The calendar reuses the identical affordance (§5): pick a date → that date's events as feed rows + a «Додати подію» assist row, with the date pre-set (`?date=`).

  **This replaced a nested create-menu (owner ruling 2026-07-28, #3304).** The row used to open a second-level `FlowMasterDetail` drill-in listing the three types as assist rows, and picking one proceeded to that type's create flow. Two things were wrong with it. The vocabulary existed **twice** — once in the menu, once implicitly in the form it opened — which is the duplication this canon otherwise forbids. And choosing outside the form made a wrong choice a **dead end**: the type could not be changed once inside, so you backed out and started over. Moving the choice inside makes it revisable and lets the form reshape itself around it.

  **The §6b drill-in law itself is unchanged** — this retires one *application* of it, not the law. Nesting is still `FlowMasterDetail`'s job wherever a row genuinely opens rows; a create affordance simply is not such a case, because there is exactly one destination. An entry point may still **preselect** (a `?type=` link lands on a form whose dropdown is already set); it no longer decides.

- **A detail sheet's body speaks one grammar (#6721, from `EventDetail` #6700–#6712).** A plain fact is a row with a visible 11px uppercase label at the left and its value at the right; the price is one «Вартість» line with the amount at the right; and everything that qualifies the item — offer, time-state, record state, payment — is ONE right-aligned row of outlined, never-filled badges under the amount, with the terminal state keeping full ink and the rest greyed. **Status is a badge, not hero text.** Rows that act (call, mail, open) keep their icon and carry no label. The rules are stated once in [`DetailSheet/spec.md`](components/DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721); `EventDetail`, `SlotDetail` and `BookingDetail` follow it, the other members as their issues land.
- **Pre-class add-participant is a dock key, not a new mechanism (#6125).** A host of a not-yet-begun, not-cancelled class already has a way to book someone into it before the class starts — `CreateSlotPage`'s «Учасники» section (`FlowParticipants` + `FlowClientPicker` over CRM search, each pick booked via `BookingAdminClient.CreateBookingAsync`). `EventDetail` surfaces the SAME mechanism as a dock key beside «Редагувати», gated identically (ownership + before `StartUtc`) — it is a `Booking.Create` call, not a new Attendance/domain command, and the resulting booking flows into the roster automatically once `OpenOccurrenceForSlotAsync` pre-populates it, exactly as any other confirmed booking does. This is the §6b "create affordance" pattern applied to a second surface, not a second create pattern: the destination (`BookingAdminClient.CreateBookingAsync`) and the picker are identical to `CreateSlotPage`'s; only the entry point (a dock key on an existing class, not a field in the create form) differs. **The candidate list already includes unlinked CRM clients** (`FlowClientPicker` carries no `LinkedActorId` filter) — a create-new-person affordance inside this same picker, and the conduct-roster walk-in picker's own candidate widening, are tracked separately under #6123/#6124 and land as a follow-up to this bullet once those Features ship. **#6362 (proposed)** adds a second door to the same step — «Додати за номером телефону», the person confirming with their own code — and the same door to the conduct roster's walk-in disclosure after the start; both are one body step with the dock confirming, never a sheet (`EventDetail/spec.md` → *Adding a person by phone*).


## 6c. A row that is behind you (`#3081`) — timeline facets only (`#3334`)

- **This section governs the facets that keep the «зараз» drum — the teacher/host operational feed.** On the **client/student facet the feed is a flat living stream** (`#3334`, Danylo 2026-07-28; `pages/me/feed/spec.md` → *Living stream*): the drum is retired, so its opacity ladder — the very thing this section routes *around* — no longer exists, and a finished class needs no separate mark. There a past row reads by its own time (`HH:mm` + relative day) and **ages out** of the 7-day back-window unmarked: no grayscale, no «Відбулося», no dimming. The mark below answers a question the drum creates; where there is no drum there is no question. (`FlowFeedItem` `Stream="true"` suppresses the mark; the operational feeds leave it off and keep everything below.) **«Клієнти» keeps the drum but still opts out** (`#3373`): its window is backward-only, so every row's `EndUtc` is always in the past — the mark would read the same on every row and distinguish nothing. It has no mark **by subject** (`ClientFeedItem` is a relationship, not an occurrence, and no class row draws it), which is the general rule the bullet above states; the cell's `Stream="true"` still declares its stream posture and suppresses nothing the subject had not already declined. Depth, dates and day markers stay either way.
- **The mark is OPT-IN, because only some rows have a past to be in** (`#5597`; Since #10828 layer 7c the past mark is carried by `ClassRowPolicy` (the `FlowClassRow` that draws every timed class), not by a flag on the projection; `IEventFeedItem.SubjectIsEventInTime` and its law test are retired (#12630).). Nearly every feed row carries a timestamp — `RecordedAt`, `CreatedAt`, `UpdatedAt`, `PlacedAt`, `UnlockedAt`, `EstablishedAt`, `RelationshipStartedAt` — and nearly none of them is an **event in time**: a payment, a rent charge, an order, an achievement, a client relationship *exist*; they do not *take place and then end*. Such a timestamp is in the past the moment the row exists, so the mark lands on **every** row of that cell and distinguishes nothing — the same non-answer `#3373` found on «Клієнти». The mark therefore asks the **projection** what its subject is, and a projection that does not answer gets no mark. The opposite default is what kept this recurring: it was corrected one cell at a time — the client facet (`#3334`), «Клієнти» (`#3373`), Content Hub (`#3760`), «Оплати» (`#5615`) — and each fix left every *unbuilt* cell wrong by construction. That is not hypothetical: the rent-charge row sits in the very «Оплати» cell `#5615` had just fixed, and still carried «Відбулося» afterwards, because it was a fourth projection in a cell whose other three had been named one by one. **A rule expressed as a list of exceptions is re-broken by the next thing nobody listed**, so the rule is now the default, and, until #12630, `FlowCardPastMarkSubjectLawTests` held every projection to it in **both** directions — tied to `FeedItemKind`, not to a list of names, so a new class row that forgets to opt in fails just as a new record row that opts in by habit does. **A class row may still decline, and then it says why**: `BookingFeedItem`/`WaitlistFeedItem` do (`#5700`), because their views carry the class **start** only and so cannot answer the question the next bullet asks — a mark derived from the start would fire on a class still running, which is the one thing that bullet forbids.
- **The boundary is `EndUtc`, not `StartUtc`.** A class **in progress** is not past — it is the most present thing in the feed. The gates that withhold booking keys ask *has it begun* (`StartUtc`, §EventDetail) because you cannot commit to a class already running; the **appearance** asks *has it ended*, because that is the question the eye is answering. The two rules use different instants deliberately, and a surface that carries both says so.
- **Saturation and label carry time; opacity does not.** The drum already spends `opacity` on **scroll distance** (§6a, `fd-depth` 1→.68 — floored at AA per §6a-floor, #3572), so marking the past with transparency is unreadable by construction: a finished class at the scrollport centre would render **brighter** than tomorrow's class at the rim. Position and opacity are the drum's channel; **grayscale on the avatar plus a text label in the right column** are time's. This is also why the mark is never colour alone (§9).
- **The mark replaces the occupancy, it does not join it.** Capacity dots / «Заповнено» / the booked ratio answer *can I still get in*, a question a finished class does not have. The right column's occupancy slot carries the completed mark instead — one slot, one meaning, no row growth.
- **What the mark says depends on what the row is to the viewer** — "who came" is not everyone's business:
  - **a class the viewer did not book** — «Відбулося», with **no count**. A student has no standing to see who attended someone else's class;
  - **a class the viewer booked** — their **own** participation: «✓ Відвідано» / «Пропущено»;
  - **a class the viewer RUNS** (host/instructor feed) — the **attendance count** (who came), the one case where the roster is the viewer's own business.
- **Delivered vs. undelivered.** Only the first mark is implementable from today's feed contract: `IEventFeedItem` carries `CapacityTotal`/`CapacityBooked`/`BookingId` and **no attendance at all**, so both the viewer's own participation and the host's count need the sealed occurrence projected into the feed item. `#3081` ships the boundary, the grayscale, and «Відбулося»; the finer marks are tracked separately and must not be faked from `BookingId` alone — *booked* is not *attended*, and a row that claims you were there when you were not is worse than a row that says only that the class is over.

**Why this section exists.** §6a stated the rule as *"past items are desaturated and carry a **✓ зроблено** + the **attendance** count (who came), not the booked ratio"* — one unscoped sentence, and every clause of it was a problem. Read literally it put the roster of every past class in **every student's** feed. It named a data field the feed contract does not have, so it could not be built as written. Its «desaturated» collided with the drum's own opacity ladder, the one channel §6a had already spent. And in the ~year it stood, **nothing implemented any part of it** (`FlowCard` reads `StartUtc` only to format `HH:mm`) — the canon was not being disobeyed, it was being read as already true. A rule that cannot be built, should not be built as stated, and is believed to be shipped is the same failure three ways over.

## 6d. Public surfaces — feed grammar without a shell (`#3786`, owner ruling 2026-08-10)

`FlowRing` itself carries **zero shell coupling** — `Items`/`ActiveId`/`OnActivate` only, no `ShellDockState`, no auth dependency — which is why it already serves two unrelated authenticated hosts (`FlowFeedGroupBar`, `SettingsCategoryDrum`). The shell-coupled part of the feed stack is entirely `FlowMasterDetail` + `ShellDockState` (§6b) and §6a's role-scoped commitment semantics ("Актуальне"), not the row/ring geometry itself. This section extends the row/ring grammar to public (anonymous) surfaces on that basis.

**Scope.** List-shaped public pages — `StudioClassesPage`, `PractitionerPublicProfilePage`'s agenda, `StudioPublicHomePage`'s upcoming section — adopt this section. `PractitionerDirectoryPage` (person cards, not time-bound events) is explicitly **excluded from the first pass**: the row law's accent-as-tuning-fork metaphor was designed for time-bound classes, and whether it reads naturally on a person card is an open design claim, not an application of an existing one — it needs its own mockup before a ruling. `ConversionFormPage` and `BookingPage` are form/detail-shaped, not feeds, and stay under the existing §4a precedent instead. Document-only public surfaces (`LegalDocumentPage`, `PublicContentPage`, `PlatformContentPublicPage`) carry no feed and are out of scope entirely.

**1. Naming (resolves §10's naming split).** The naming rule is unchanged: a public page's own row/list composition takes an **explicit public name** (e.g. `PublicClassRow`, not `FlowFeedItem`). What changes is composition, not the rule: a public component **may directly consume a `Flow`-prefixed shared primitive that carries no shell coupling** — `FlowRing`, `FlowIcon`, `FlowAvatar`, `FlowSegmented` — the same way `SettingsCategoryDrum` already does, because those primitives are stateless geometry, not shell infrastructure.

**2. Reuse depth (extends the §4a ConversionForm precedent).** Public feeds reuse `FlowFeedItem`'s **row law** (§0.3 — tuning-fork accent sets row height, tone/line depth instead of cards, bottom border as the depth-carrying element), **not** the full `FlowFeedItem`/`FlowMasterDetail`/`ShellDockState` stack — the same reason §4a's ConversionForm stopped at "visual language": the shell infrastructure the deeper reuse depends on does not exist on an anonymous page.

What a public feed loses and its substitute:
- drill-in (`FlowMasterDetail`) → plain navigation to the existing detail route;
- dock morph on selection (`ShellDockState`) → none; the row's own trailing affordance (chevron / booking link) is the entire action surface;
- assist rows as next-move suggestions → not applicable — an anonymous visitor has no role-scoped action to suggest; the empty state stays a message + one link;
- the §6b detail-sheet family → not reused; `BookingPage` is itself the detail surface (own canon pass tracked as a follow-up, not part of `#3786`).

**3. What a public feed projects — no «зараз» focus.** §6a's "Актуальне" is a role-scoped commitment aggregate; an anonymous visitor has no role and no commitment, so that concept has no referent. **Public feeds render as the flat, evenly-lit list** — the same posture §6c already ratified for the client/student facet (`#3334`, "Living stream"): no drum, no scroll-centred focus row, no opacity ladder by depth. Row order is chronological ascending from now — ordering carries the "current" concept, tone does not. Where a public page groups items into switchable view lenses, that is a **ring of view lenses**, not a ring of role-scoped feed subscriptions, and must not borrow §6a's "Актуальне"/subscription vocabulary. **Migrating an existing view switcher's control itself (e.g. `StudioClassesPage`'s `FlowSegmented` Week/Month/Agenda) to `FlowRing` is out of scope for `#3786`** — it is a distinct interactive-control change on the one page visitors open around the 15.08 announcement, tracked as its own follow-up with its own before/after measurement, not bundled with the row-grammar migration.

**4. AA contrast carry-over.** Because Ruling 3 mandates a flat, non-receding list, §6a-floor's opacity-derived-from-ink-AA math does not currently apply — there is no depth ladder to floor. This is not a permanent exemption: **any future public surface class that introduces a recede/depth treatment inherits §6a-floor and §6a-ink on the day it is written**, per §6a-floor's own stated scope (already generalized once, to `fcal-depth`, on this basis).

**5. CSS naming convention.** All public list surfaces in scope share one class prefix (`pub-fd-*`) rather than each page keeping its own ad-hoc prefix (`cls-`, etc.) — a canon-check guard can enumerate the whole surface by one prefix; nine separate prefixes are nine places a new file silently falls outside the check.

## 6e. Public lists have a fixed window (`#6824`, owner ask 2026-10-01)

A public list of **practitioners or studios** — `PractitionerDirectoryPage` (both feeds, Викладачі and Навч. простори) and the Викладачі region of `StudioPublicHomePage` — does not make the page longer as entries are added. Its rows live in a **window of fixed height with its own scroll**: the same mechanism `s/{Slug}` already uses for its right column (#5500, `max-height` + `overflow-y: auto`), applied to the list itself. Not a hard item limit (nobody is hidden from the visitor) and not new pagination.

- **Height.** One value at every width: `max-height: min(24rem, 60vh)` — about six 64px person/studio rows, never more than 60% of a short viewport, so the filters above and the rest of the page stay on screen. It is a *cap*, not a fixed height: a list of three rows is three rows tall, with no empty frame. Same value at 390px and 1440px on purpose — the row, not the viewport, is the unit.
- **Scroll chrome.** The global thin brand scrollbar applies (§*Scrollbar*); this is deliberately **not** a `.scroll-chrome-none` surface, because the bar is what tells a visitor there is more inside. `overflow-x: hidden`; `overscroll-behavior: auto`, so a gesture that reaches the end of the window continues into the page instead of trapping the finger.
- **Keyboard and assistive tech.** The window is a focusable region: `tabindex="0"`, `role="region"`, an `aria-label` naming the list («Викладачі» / «Навчальні простори»). Arrow-key / Page-key scrolling works natively once it holds focus; rows stay ordinary links in DOM order, so Tab walks into the window and scrolls a focused row into view. The window needs a visible `:focus-visible` ring.
- **«Показати ще» lives inside the window**, as its last child, and grows the loaded set by the next page *within the same window* — the page does not grow. The key and its 44px target are unchanged; the window keeps its scroll position when rows are appended.
- **Not applied** to feed cells in the shell (`/me/feed`, including the Discover cell that `/discover` redirects to): `main.flow-content` already scrolls there, so a nested scroller would be a second scrollbar, not a bounded page. Not applied to a list that is itself capped by a count (`PractitionerDetail`'s class list).
- **Nesting.** On `s/{Slug}` at ≥48rem the Викладачі window sits inside the already-capped right column (#5500). That nests two scrollers; accepted because the inner cap bounds the one region that grows without limit (teachers + hall renters, #6793), and the outer one only engages when the other regions together overflow it.

## 7. Avatar (default) — TRC-AVATAR-001

- **Default = a soft-edged core + initial** (serif), no ring, no backing disc. The core is a radial gradient (`--paper-1`, opaque centre fading to transparent by ~78–100%) that the nebula blends into — an edge by tone, never a hard `1px` stroke or a frosted-glass disc. **The ring + frosted backing described in earlier revisions of this section were dropped** (`cbe6c00e`, #1902, 2026-07-02) in the same session that ratified the nebula-weaves-from-behind-the-core treatment; this section itself was not updated at the time — reconciled here (#2468). Initial holds full contrast.
- **Glow = discipline nebula** (the same treatment everywhere): colour emanates from behind the core and weaves outward as smooth blurred filaments (no visible dots, just colour) — saturated near the core, fading with distance — plus a faint front haze drifting over the core for depth. **Intensity ← practice** (novice faint → master strong); **hue ← disciplines** (wood/fire/earth/metal/water); **saturation ← Довіра** (trust-economy.md §Act Weight Model — never a number). Deterministic per person (seed = name + disciplines), so the nebula is stable across renders. **On cards it is the same nebula at a smaller `Size`** — not a distinct miniature treatment, i.e. no separate geometry/asset. **Below ~36px (icon size — feed/list rows) the nebula degrades to the dominant discipline colour only, with a reduced filament/haze count and no front haze** (#4006): still the one mechanism, parametrized down for legibility and render cost at a size too small to resolve multi-colour filaments anyway. `Ambient` is exempt (always full-bleed, never icon-sized).
- **Core:nebula ratio.** Default `CorePortion = 0.85` for every avatar at or above the ~36px icon-size threshold — photo or initial, row or hero alike: the core (photo/initial) fills nearly the whole circle and the nebula recedes to a thin edge halo, because at everyday sizes (feed cards, directory/roster rows, practitioner headers) the person's face or initial *is* the trust signal, not the discipline colour. Below the icon-size threshold the core stays at the smaller legacy `0.30` — enlarging it there would consume the radius the #4006 dominant-colour swatch needs to stay legible at a size too small to resolve filaments anyway. `Ambient` is exempt as before (no core to size). This retires the former `0.30` default and the `0.85` profile-hero-only deviation as two different numbers for the same intent — one ratio, split only by the icon-size threshold that already governs nebula complexity (#5481).
- **Profile hero variant (`Ambient`):** the aura fills its container full-bleed, no core/initial — the same discipline-blend cloud the avatar renders elsewhere, not a separate fixed per-element CSS recipe. Shows a base cloud from the discipline selection alone even at zero practice (novice-faint → master-strong still applies). Ambient identity, not a metric; trust is never rendered as a number.
- **No ring, ever.** Both the "future nebula/ouroboros open ring (tapered arc, gap per glyph, arc length by mastery)" direction *and* the earlier plain-`1px`-closed-circle ring are dropped. Discipline signalling lives entirely in the aura, not in ring geometry.

## 8. Icons (`FlowIcon`, TRC-ICON-ADAPTER-001)

- Geometric **line** icons, `stroke: currentColor`, viewBox `0 0 24 24`. Requested by **semantic name** (`feed`, `calendar`, `profile`, `class`, `payment`, `students`, `bell`, `search`, `settings`, …) from `FlowIcon`'s own glyph `@switch` (inline SVG, offline-safe; the Solar adapter and `IIconRegistry` were removed, #7549) — never a library glyph name at the call site.
- **Optical tiers**, sized to context: inline ~14 · nav ~18–20 · card/summary ~22 · empty-state ~34. Stroke-width context-driven; one accent fill permitted, otherwise no fills.
- **Type icons sit in a squircle** (thin contour, type colour). **Person = nebula/circle, not from the icon set.** Icons may carry an optional take-glow when they ARE the accent; never colour-as-meaning alone.
- **Accent containers are one family:** type → **squircle**, person → **nebula/circle**, **shell-chrome actions and standalone / empty-state lead icons → crest** — a thin `currentColor` ring via the global **`.s-crest`** utility (single source in `app.css`; padding-only → no layout shift; no fill; inherits state colour, resting `--sumi-2` → focus/active `--take`). **NavDock keeps its own bare icons** (top-bar and nav-dock may diverge); never on data-dense list rows. See icon-system-spec §Container shapes (TRC-ICON-ADAPTER-001).

---

## 9. Themes, motion, accessibility
> **D13-T1/T2 (DEC-202) — theme background is a vertical gradient:** light `#d2c2a4 → #e4d9c4 (36%) → #f0e8da`; dark (olive) `#2f3727 → #22231d → #1a1915`. The application header is translucent with a 12px blur. Values and proposed token names: the table below.

### D13 / D15 glass and gradient values (DEC-202, DEC-217)

The values live in [`design-tokens.md`](design-tokens.md) → *D13 glass layer and gradients* (moved there by #7310, where `DesignTokenDocFidelityGuardTests` checks them against `radzen-theme.css`); the rules are D13-L4…L7 and D13-T1/T2 above. Glass alpha: the existing `--dock` / `--plate` tone (`.55`); D13 fixes none.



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
| Every `:hover` rule sits inside `@media (hover: hover)` (§1a) | `HoverGuardTests` |

To add when the canon stabilises (flag, don't silently skip): **no solid `--take` fill on buttons** (assert no `background:var(--take)` on `.key-*`/`.adk`; the only permitted plates are §3a's `--key-fill` and `--key-glass` on a public surface), **status has no pill background**, **input font-size ≥ 16px on `.lf input` / `.lf-input`** (the #1533 follow-up). A rule without a guard is a convention; note it as such.

## 12. Consent notice (system surface) — `CookieConsent`

> **D40 (DEC-331, owner 2026-10-13):** the notice is shown **by route** — only on the public marketing routes where GTM can run (`/`, `/pricing`, `/practitioners`, `/bring-flowos`, the legal pages) — and not in the app, on `/s`, `/p`, in the booking, in the widget or under `/embed/*`.

A **non-blocking, bottom-anchored consent notice** shown on first visit until the visitor makes a
choice. It is a **fourth surface kind** — not a Feed, Form or Settings, and deliberately **not** one
of §4's modal dialogs. Full spec: [`components/CookieConsent/spec.md`](components/CookieConsent/spec.md).
Blueprint: [`blueprints/privacy-consent-legal-ux.md`](blueprints/privacy-consent-legal-ux.md)
(Cookie Consent UX). It is the prerequisite the consent-gated analytics tag layer (#2636) reads.

- **Why its own section:** §4 dialogs are for **destructive/irreversible confirmations** and may trap
  focus; §6b sheets are **drilled into** (exit «Назад») and must not open over the surface. A consent
  notice is neither — it is a **system notice** that must **never block or trap focus** (the page stays
  operable behind it), so forcing it into either pattern would misapply that pattern's law. Name the
  surface kind rather than bend an existing one.
- **Document-level, first-party JS state.** Mounted in `App.razor` so it reaches anonymous
  **static-SSR** public pages with no circuit; state owned by `wwwroot/js/consent.js` (cookie +
  localStorage, `window.flowosConsent`), the same first-party pattern as `attribution.js` / `theme.js`.
  The `.razor` half renders **static localized markup only** — no `@rendermode`, no inline handlers
  (CSP), scoped `.razor.css`.
- **Bottom-anchored means ABOVE the dock, never over it (#3623).** Non-blocking is a *hit-test* claim,
  not a z-order one: laid over the dock the notice covered every create form's **Save** key exactly, so
  a host aiming for Save pressed a consent key and silently recorded a choice they never made. Where a
  dock is mounted the notice offsets itself by `--dock-h`; public surfaces mount no dock and keep the
  12px floor. Any other fixed bottom-anchored chrome added later inherits this rule — the dock is
  permanent and carries the primary action, so the transient surface is the one that moves.
- **…and a surface that cannot scroll yields to the notice (#3930).** The rule above is only half the
  collision: a scrolling page moves out from under fixed chrome, but a surface that centres its content
  in `100dvh` cannot, and `html, body` are `overflow: hidden` globally — so what the notice covers there
  is unreachable, not merely below the fold. At 390×844 it covered the EN|UA switcher on **all four**
  auth form routes, hit-testing to `.cc-copy`: the control a visitor who cannot read the page needs first
  sat behind a notice in a language they may not read. The notice therefore **publishes** its band into
  `--consent-h` (live-measured, since locale and the expanded manager change its height) — the notice's
  POSITION stays CSS's, in the `--consent-floor` token both it and the reserving surface read, because that
  offset changes on an enhanced navigation that fires no JS event at all — and such a surface reserves it — reserving against a measured **hit-test** failure, never a rectangle overlap, and
  owning a scroll zone so an over-tall result scrolls instead of clipping.
- **No dark patterns (blueprint law).** Accept and reject keys carry **equal visual prominence**;
  category toggles are **never pre-checked**; the **essential** toggle is on-and-disabled
  (strictly-necessary is never gated).
- **Default-denied.** `analytics` and `marketing` start denied; the notice dispatches
  `flowos:consent-changed` on decision so the tag layer upgrades Consent Mode only after an explicit
  grant. A page that loads before a decision fires no gated tag.
- **One re-entry contract, two callers:** `window.flowosConsent.open()` from the `Home.razor` public
  footer and the Приватність settings row — no third bespoke surface.

## 13. Install prompt (system surface) — `InstallPrompt`

An **unobtrusive, dismissible, bottom-anchored** offer to install FlowOS as a PWA. Same surface kind
as §12 (`CookieConsent`) — not a Feed, Form or Settings, not a §4 modal. Full spec:
[`components/InstallPrompt/spec.md`](components/InstallPrompt/spec.md). Blueprint:
[`blueprints/mobile-pwa-experience.md`](blueprints/mobile-pwa-experience.md) — PWA Install Experience.

- **Shown only after a named engagement signal, never on first paint.** The signal is a conjunction,
  not a timer: either the browser has already deferred a `beforeinstallprompt` event (Chromium-family)
  **or** the visitor is on iOS Safari and not already standalone (`navigator.standalone !== true` —
  iOS never fires `beforeinstallprompt` at all, so this is a separate static trigger, not a fallback);
  the visitor has made **≥2 in-app navigations** this circuit (`NavigationManager.LocationChanged`,
  in-memory — a reload resets it, because a reload is structurally a new first paint); and
  `CookieConsent` has reached a decided state. Time-on-page is not engagement; two deliberate
  navigations are.
- **iOS Safari gets instructional copy, not a disabled button.** iOS has no programmatic install API,
  so that variant names the gesture (Поділитися → «На екран Додому», inline Small-tier `share`
  FlowIcon) and shows one ghost **«Зрозуміло»** key instead of the Chromium path's accept/decline
  pair — it writes the same `flowos-install-dismissed` 14-day floor. "Already installed" is read via
  `navigator.standalone === true` in place of the `appinstalled` event, which iOS never fires. Full
  spec: `components/InstallPrompt/spec.md` → *iOS Safari variant*.
- **Bottom-anchored means ABOVE the dock, never over it** — the same law as §12: the dock is permanent
  and carries the primary action, so the transient banner moves, offsetting by `--bottom-bar-h`.
  Ordered defensively **below** `CookieConsent` in z-order (`39` vs. `40`), though the consent-decided
  gate above means the two are not expected to be visible together.
- **Dismissal is a 14-day floor, not "never again."** «Не зараз» persists a timestamp
  (`localStorage: flowos-install-dismissed`); the banner does not re-show until 14 days elapse. An
  `appinstalled` event persists `flowos-install-installed: true` permanently — an installed visitor is
  never prompted again, no floor, no reset.
- **First-party JS state**, the same pattern as `consent.js`/`attribution.js`: the `.razor` half
  renders static localized markup only (no `@rendermode`, no inline handlers — CSP);
  `wwwroot/js/install-prompt.js` owns the deferred-event capture and dismissal persistence. Mounted in
  `MainLayout.razor` — the authenticated shell, next to `FlowDock` — **not** document-level in
  `App.razor` like `CookieConsent`: installability is meaningless on anonymous public pages, which
  never render the nav-dock this signal counts against, and `MainLayout` is where a
  `NavigationManager` naturally scopes to the authenticated circuit the engagement count is about.
- **Wide viewport (`min-width: 768px`) is a placement change, not a redesign (#4972).** The
  page-spanning bottom band becomes a quiet corner card anchored near the header — same copy, same
  keys, same two variant bodies, same three gates (engagement, consent, 14-day dismissal), one CSS
  breakpoint. No icon-only affordance: the `FlowIcon` registry has no install/download glyph, and
  adding one is a separate canon decision. Full spec: `components/InstallPrompt/spec.md` → *Wide-viewport
  placement*.

## 14. Transactional letter (foreign surface) — `EmailLetter`

> **D42 (DEC-337, owner 2026-10-13):** the shell gains a table of details and the requisites in the footer; the sender name is «{Простір} через FlowOS»; only the mandatory letters are sent by default.

The single HTML shell every outbound FlowOS email renders inside — the **fifth surface kind (foreign)**,
one shell with **six moods**, wrapping the 20 `Email.*` templates the product sends. Full spec:
[`components/EmailLetter/spec.md`](components/EmailLetter/spec.md), which holds the anatomy, the
mood → template-key map for all 20, the token table and the production-markup rules. Blueprint:
[`blueprints/notifications-ux.md`](blueprints/notifications-ux.md); the pipeline and template
catalogue are owned by [`../architecture/notification-architecture.md`](../architecture/notification-architecture.md).

- **Why its own section — it is a FOREIGN surface, one step past §12/§13.** Those named a *system
  surface*: neither Feed, Form nor Settings, but still rendering inside the app, under our CSS, in our
  browser. A letter renders in **someone else's client**, under an engine we do not choose, with our
  stylesheet partly or wholly rewritten. That is a different kind of foreignness, and it decides which
  laws are even expressible. Name the surface kind rather than bend an existing one.
- **§0's laws are RESTATED here, not inherited, and the split is not the intuitive one.** Law 2
  (*boundaries by tone*) survives **intact** — a solid `bgcolor` on a cell is the single most portable
  thing in HTML email, rendering even in Outlook's Word engine, so the fact block is a `--paper-1` step
  and the letter a `--paper` plane exactly as in the app. Law 1 (*lines, not boxes*) survives by half:
  the hairline renders, the **aliveness** does not — no `:hover`, no `scaleX` growth, no
  `backdrop-filter`, no `var()` in Outlook. **A static line here is not a degraded alive line; it is
  the correct one**, because nothing about a letter changes while you look at it.
- **One filled element, and it is the only fill in the design system (§3's single exception).** §3
  forbids fills because the app has three other affordance channels — `:hover`, the sunken
  `--key-press`, the alive line. **Email has none of them**, so a take-coloured run of text is, to the
  reader, a slightly green sentence: not a target, with an invisible hit area. The CTA is therefore a
  filled cell, `--take-dark` behind `--ink-on-take` — **not `--take`**, which is 3.7:1 behind that ink
  and fails AA (#3393, `design-tokens.md`). Bounded: one per letter, never on a fact row or footer,
  never a second key beside it.
- **A mood is a PAIR — (accent ink, block set) — not a colour.** Six moods over four inks: КЛЮЧ and
  ЗВЕРШЕНО share `--take-ink`, ВІКНО and ЧЕРГА share `--ouchre-ink`, and each pair differs by
  structure. Inventing hues to force a 1:1 mapping would put five or six accents into a surface the
  washi system keeps to one at a time. **The accent ink touches exactly two things** — the rule under
  the wordmark and the one-word eyebrow — and never the headline, prose, fact values or footer, which
  is §0's contrast floor applied: *decoration may dissolve, content holds full contrast*. Mood is
  carried by the **word** as much as the ink (§4's status rule), which is what keeps it legible in the
  clients that force-invert colour.
- **The CTA is conditional on a destination many keys do not have.** `NotificationTarget.Resolve`
  returns `null` for **10 of the 18** shared keys — every `privacy.*`, `platform.*` and `attendance.*`
  mail — so **10 of 20 letters have a destination** and **8 actually render a button**
  (moods 2 and 6 forbid one by rule whatever the resolver says), while the copy keeps pointing at a
  destination: all 6 of the 18 bodies ending in *«Деталі — у FlowOS»* now have a route, but
  every `privacy.*` body says «Відкрийте чергу запитів приватності у FlowOS» with none. #4135
  routed the two `payment.host_*` keys to `?group=payments` — they have a single recipient class, so
  their tenant is the notification's. **#4139 gave the `booking.host_*` trio a destination by taking the
  question away from the key**: their two possible recipients sit on surfaces scoped differently (the
  instructor's «Розклад» by ACTOR across tenants, the host's «Бронювання» by the viewer's TENANT claim),
  so no one group id serves both — the dispatching handler, which knows which branch resolved the
  recipient, writes the route onto the notification and the letter reads it there. **Ask
  `Resolve(key, storedTarget)`, never `Resolve(key)`**: the key-only answer for these three is `null`,
  which is correct only for rows written before #4139. Where there is no
  route the block is **omitted**: not disabled, not pointed at
  the front door. A button to the home page costs the reader a click to learn the letter could not tell
  them where to go.
  **A `/me/…` route is not a student surface by itself — the `?group=` decides the audience**, because
  the `/admin/*` fold made those cells the host's own; the bare `/me/feed` the catch-all hands out still
  is one.
- **The mockup is a browser render and is deliberately illegal as shipped markup.** Production is
  `role="presentation"` tables, inline `style` on every element, literal hex written twice (Outlook
  resolves `var()` to nothing and renders the element *unstyled*, not degraded), an `<img>` PNG
  wordmark (inline SVG does not render in Gmail, Outlook or Yahoo), one
  `@media (prefers-color-scheme: dark)` block, and no webfonts. The spec's *Production-markup rules*
  table is the authority where the two disagree.
- **`InlineStyleCspGuardTests` (§11) does not reach this template, and must not be extended over it.**
  That guard governs `.razor` surfaces served to a browser under our `style-src 'self'` header; a
  letter is a server-composed string rendered by a mail client under no CSP of ours, where inline
  style is mandatory. The symmetric mistake is equally available and equally wrong: **do not write the
  letter as a `.razor` component** to reuse app styling.

## 15. Passkey offer (system surface) — `PasskeyPrompt`

An **unobtrusive, dismissible, bottom-anchored** offer to set up a passkey, shown on the first screen
after sign-in to any account that still has none. Same surface kind as §12/§13 — not a Feed, Form or
Settings, not a §4 modal. Full spec: [`components/PasskeyPrompt/spec.md`](components/PasskeyPrompt/spec.md).
Owner ruling 2026-09-14, #5619.

- **Mounted on `/me/feed` only, not shell-wide like `InstallPrompt`.** Every sign-in door redirects
  here, so "first screen after sign-in" and "this route" are the same claim; `InstallPrompt`'s
  whole-shell mount answers a different question (general engagement) and is not a pattern to copy for
  a narrower one.
- **The gate is two conditions, resolved server-side before first paint — no third "weaker key" check.**
  Zero registered passkeys (`UserManager.GetPasskeysAsync`, the same call `SecuritySettingsBody` already
  makes, including its `NotSupportedException` guard) AND no active dismissal floor. The owner's "show
  again at the next sign-in with a weaker key" describes the ordinary circumstance of an account with no
  passkey — it cannot sign in any other way — not a third condition needing its own
  `AuthenticationMethod` claim across every sign-in door.
- **Dismissal is stored ON THE ACCOUNT, not `localStorage` — the one deliberate divergence from
  `InstallPrompt`/`CookieConsent`.** `FlowOSUser.PasskeyOfferDismissedUntil` (`DismissPasskeyOffer`,
  Platform domain), a 7-day floor from the moment of dismissal. Those two system surfaces must work on
  anonymous, possibly static-SSR public pages and so own first-party JS state files; this component only
  ever renders inside an authenticated circuit, so its dismiss/accept round trip is an ordinary server
  call — no JS, no CSP exception, no `localStorage`, because the whole point of the feature is reaching
  someone who signs in from more than one device, which a client-side-only dismissal would defeat.
- **Accepting routes to Security settings; it does not duplicate the WebAuthn ceremony.**
  `/me/settings?active=security` — the same route+query `MainLayout`'s account-key gate already lands
  people on. `SecuritySettingsBody` owns passkey registration in full; a second ceremony here would be
  the same "second visual language for the same action" the (since retired, DEC-159) `secure-your-account` spec had declined.
- **Bottom-anchored means ABOVE the dock, never over it** — the same law as §12/§13. `z-index: 38`, one
  below `InstallPrompt`'s `39`: not expected to coincide with `InstallPrompt` in practice (it needs ≥2
  in-app navigations before it is even eligible; this banner's entire premise is the earliest possible
  screen), ordered defensively regardless.
- **`CookieConsent` DOES coincide, on the most common path — caught live, not at design time.** Both
  banners occupy the identical rectangle; `CookieConsent`'s z-index (40) sits above this one's (38), so
  a brand-new account's very first screen — consent undecided by definition — rendered the offer
  correctly and buried it, unreadable, behind the consent notice. The first version of this section
  reasoned only about `InstallPrompt`'s timing and never considered `CookieConsent` at all. Fixed with
  the same mechanism `InstallPrompt` already needed: wait for `window.flowosConsent.get().decided`
  (`wwwroot/js/passkey-prompt.js`, a narrow file that reads `CookieConsent`'s state — it holds none of
  this component's own) before revealing, re-checking on the `flowos:consent-changed` event. The
  server-side gate above still resolves first and is unaffected — only the reveal waits.
- **Wide viewport (`min-width: 768px`) reuses `InstallPrompt`'s #4972 placement change** — quiet corner
  card near the header instead of a page-spanning band, same content, same keys, one CSS breakpoint.
- **Findability emphasis, not placement (#5992, owner ruling 2026-09-24).** Reported as reading like one
  more feed row. Placement/prominence change was considered and declined — #5619's bottom-anchored/
  unobtrusive/dismissible law stands. Emphasis only: background lifted one step to `--paper-2` (the
  same "lifted by tone" treatment §6's calendar "today" cell uses), a faint `--take-glow` on the
  banner's own line (§0 law 1 — already raised, so the glow marks existing depth rather than inventing
  a state), and copy promoted from `--sumi-2` to `--sumi` (it is an offer, not row metadata).

---

## 16. Row swipe (list row, phone) — D39

> **Owner 2026-10-13, spec-first (DEC-329, DEC-330).** The component is **not built**; this section is the contract it is built to.

- **Only an accelerator:** the same action is in the sheet or the panel; **only to the left**; at most two keys, the positive first; a destructive key is terracotta and opens a confirmation; **one open row at a time**; a row with a visible button has no swipe (D15-W1…W7).
- **Touch only, below 768 px.** The desktop, the tablet and the platform show the actions on hover and in the panel. **Public pages have no row swipe.**
- **A key «Дії» is mandatory** on every row with a swipe — visible to screen readers and on keyboard focus — with the same items; without it the actions are unreachable without a gesture.
- **Arbitration:** a swipe of a row starts only over the row; the ratchet of the feed (`flow-ring.js`, 36 px) works outside a row; a page gesture starts after its threshold.
- **The places** and their readiness are DEC-329 (the refund in the payments feed first; pause and a reversible stock need a domain change; conversations, replacement and «Прибрати» wait).
- **Contrast:** the keys keep the contrast of DEC-289; the terracotta key carries a word, not colour alone.

---

## 17. States, focus and motion tokens — D41

> **Owner 2026-10-13, spec-first (DEC-333, DEC-334, DEC-335).** The ring tokens (`--focus-ring`, `--focus-ring-offset`, `--focus-ring-inset`) are built (#7612); the state and motion tokens are **not built**; this section is the contract.

- **Six states** for a button, a row, a chip, a field, a link: normal · hover · press · keyboard focus · disabled · busy. A disabled element shows the reason in words; a busy one keeps its text and `aria-busy`.
- **One focus ring `--focus-ring`:** 2 px in the colour of the text, offset 2 px (−2 px inside rows), `:focus-visible` only. **A text field has no ring (D41-F1a):** its 2 px `take` line is the focus indicator (4.4:1 light, 8.3:1 dark) because a text field gets `:focus-visible` from touch too; under `forced-colors` it uses the system outline; the tokens of the states and the ring change together with `design-tokens.md`.
- **The focus is never covered by the dock (D41-F2):** the page scroller `.flow-content` and every sheet carry `scroll-padding-bottom: var(--dock-h)`, so a control the keyboard scrolls into view lands above the dock.
- **Focus management:** a sheet takes the focus to its title and returns it to what opened it; the desktop panel keeps the list reachable; a new page takes the focus to `h1`; the first Tab is «Перейти до вмісту»; a destructive confirmation focuses the safe key; a form error focuses the first field.
- **Motion tokens:** `--ease-out` `cubic-bezier(.2,.8,.2,1)`, `--ease-in` `cubic-bezier(.4,0,1,1)`, `--ease-std` `cubic-bezier(.2,0,0,1)`; transitions at most 300 ms; no springs; `prefers-reduced-motion` turns a move into an appearance of 120 ms.
- **A sheet follows the finger** as a local transform, calls the server once on release, closes past 30 % of the height; the pull-up opens it to the full screen.
- **Cursors:** system only; `not-allowed` is not used.

## 18. The confirmation step and the «Скасувати» toast — D41-F6a / F6b / L1

> **Owner 2026-10-15, spec-first (#7752).** Full contract: [`components/FlowConfirmStep/spec.md`](components/FlowConfirmStep/spec.md).

- **A step if** the action is irreversible, touches money, or touches other people. **Otherwise at once + a toast «Скасувати»** that restores the state fully; if it cannot, a step.
- **The step replaces the content of the same sheet or panel** (no sheet over a sheet). The dock is **«Назад» (outlined) · the destructive key (verb + object)**; the destructive key is unavailable until the required step is done, and says why in words.
- **Focus:** on entry — the first element of the required step, else «Назад», **never the destructive key**; «Назад»/Esc return to the key that opened the step; after success the focus goes to the opener row → next → previous → the list heading, and a polite announcement «<що> скасовано» is made.
- **The toast:** `role="status"`, at most 10 s, one at a time, paused while hovered or focused.
- **Guard:** `DockKeyKind.Danger` outside `FlowConfirmStep` only at the places of `Baselines/dock-danger-keys.txt`; the list may only shrink.
