# FlowFeedItem — spec

| field | value |
|---|---|
| **Type** | `FlowFeedItem` *(canon name; shipped today as `FlowCard`)* |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowCard.razor` + `FlowCard.razor.css` |
| **Supersedes** | `FlowCard` — folds here ([`../FlowCard/spec.md`](../FlowCard/spec.md) is a redirect stub). Projection target for `CrmClientCard` + `CrmClientDetail`. |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6 — Feed-item (z2) · §6a flow-feed groups · TRC-FEED-VOCAB-001 / TRC-FEED-PROJECTION-001 |
| **Vocabulary** | FeedItem |
| **Board** | `canvas/Statuses.html`, `canvas/Main.html`, `canvas/FeedFull.html`, `canvas/Swipe.html`, `canvas/DeskSpace.html`, `canvas/StatesLight.html`, `canvas/StatesDark.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done · the class row (D13) specced in #8120; **built by #8121 as `FlowClassRow`, behind `Release.Feed.ClassRow` (default off, on at staging)** — `FlowCard` hands a `Schedule`-kind item to it while the flag is on and draws the person-focus row otherwise; what S1 does not yet answer is in *The class row → Built, and not yet* |

The **feed-item** — the single row composition every source projects into (classes, payments, CRM contacts, new students). One unified grid, not N cards per type; that is why an event, a payment, and a contact fit one frame. **Detail = the same item expanded**, not a separate component.

**Focus = the person, not the activity — here and everywhere (#1987 / #2097, smith 2026-07-06).** The **Суть** (essence, the prominent `fc-title` line) is the **person** the row is about — the teacher's name for an event, the client's name for a CRM row. The **activity** (class title) drops to **Контекст** (the `fc-studio` eyebrow: `studio · class`). Only when a row has no named person (a studio-owned event with no instructor) does the activity title take the essence line, with the studio alone as context. This is uniform across every feed and lens — a feed leads with *who*, then *what*.

**Two layers (smith).** `FlowFeedItem` = the *object composition* (accent + Контекст/Суть/Подробиці + right stripes + next-move). The **perspective drum placement** (cylinder axis, focus, lit bottom border) belongs to the **feed host** — today the **FeedPage drum** (`Components/Pages/Student/FeedPage.razor`), which wraps each item in a `.fd-item` and rolls the column. The generic `FlowFeed<TItem>` host was **removed as dead code — #1944**; there is no separate `FlowFeed` component. The item ships its own per-row perspective knob (`Depth`, below) so it also reads correctly outside a moving drum.

## API

Reflects the shipped `FlowCard.razor` (#1944).

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Item` | `IEventFeedItem` | — *(EditorRequired)* | The projected row: instructor/studio, title, time/location, capacity, `AccentElement`, `MetaIcon` (the detail line's glyph, default `location-pin` — #4023), `BookingId`, `IsGuestInstructor` (eyebrow "· гість" marker, default `false` — #4936/DEC-105). |
| `OnOpen` | `EventCallback` | — | Next-move — invoked by the whole row (`fc-card--clickable`); there is no chevron since #8757. |
| `Depth` | `int` | `0` | Distance from the «зараз» focus (§6 perspective). `0` = focus (full size + lit take line + avatar aura); higher recedes and fades. Clamped to `[0..4]` for the CSS class. |
| `Stream` | `bool` | `false` | Suppresses the ended-class past-mark (`fc-card--past` grayscale + «Відбулося» / §6c) so a finished row reads as ordinary and ages out unmarked. Per-row time (`fc-rtime`/`fc-rwhen`) is unaffected — a stream still shows *when*. Set on the **student living-stream facet** (#3334, drum retired) and on **«Клієнти»** (#3373, drum kept — see §6c note below for why); every other operational (teacher/host) feed leaves it `false` and keeps the mark. |

EventCallbacks: `OnOpen`. Slots (`RenderFragment`): none — the row is fully data-driven from `Item`.

## The tuning-fork law (the one sizing knob)

`FlowFeedItem` obeys **one `--accent` knob** — the avatar is the tallest object and **sets the row height**; every other size is `calc()`-derived from it. **No per-breakpoint px absolutes.**

```css
.fc-card { --accent: 48px; min-height: calc(var(--accent) + 2 * var(--space-3)); }
@media (min-width: 640px) { .fc-card { --accent: 56px; } }  /* tune the single knob; all derived sizes follow */
```

- `.fc-av` (avatar) = `var(--accent)` square, thin `1.5px` ring + discipline aura.
- Essence/title, context, meta, and right time all scale from the depth factor (below) — the essence resting size stays ~15px, never scaled *up* from the accent.

## Feed perspective (the `--k` depth scale)

Perspective applies to **every object in the row together** — line, text, avatar — by distance from focus, **with NO distortion** (no rotate/skew; §6a: rotation must never distort the text you read). Pure **scale + opacity + line-length**, driven by one inherited depth scale `--k`:

| Depth | Class | `--k` | opacity | Bottom line |
|---|---|---|---|---|
| 0 (focus) | `.fc-focus` | `1` (title ×1.06) | `1` | **full-width, lit to `--take` + glow** |
| 1 | `.fc-depth-1` | `.90` | `.90` | full-width `--line` |
| 2 | `.fc-depth-2` | `.82` | `.82` | `80%`, right-anchored |
| 3 | `.fc-depth-3` | `.76` | `.75` | `64%`, right-anchored |
| 4 | `.fc-depth-4` | `.70` | **`.68` — the floor** | `52%`, right-anchored |

- **`.68` is the AA floor, and it is DERIVED (#3572).** Opacity on the row composites the row's **text**, so the lowest rung is not a taste decision: it is the smallest alpha at which the row's ink still clears **4.5:1** against `--paper`. For `--sumi` that is `.674` in light and `.513` in dark, so `.68` is the first value safe in both themes. The previous ladder (`.82/.60/.45/.35`) put a title at ~2.1:1 at its deepest rung. **Recompute before changing any rung** — the inks moved in #3571 and the floor moves with them. The **`--k` scale ladder keeps its full range** because scale composites no ink; where opacity had to give up range, scale and line-length carry the depth cue instead.
- **Ranges below the floor are not available to this component at all.** `--sumi-2` needs `.87` and `--sumi-3` needs `.997` in light to clear AA, so no rung may "solve" a contrast problem by dimming further.
- **Every NEUTRAL text run in the row is `--sumi` — one ink, no tonal ladder (#3577, canon §6a-ink).** Since the row lives inside a depth ladder and `--sumi` is the top of the ink ladder, there is nothing to promote a secondary run *to*; it takes `--sumi` or it is unreadable when receded. So `.fc-studio`, `.fc-practice`, `.fc-loc`, `.fc-rwhen`, `.fc-past-label`, `.fc-cap-count` and `.fc-past-label--count` all render `--sumi`, and **hierarchy is size and weight** — 16px/600 title against 11px/400 secondary — not tone. The chevron `.fc-open` comes along for the same reason: it is neutral, and at `.68` in light `--sumi-3` reads 2.57:1 against even the 3:1 non-text bar. **Semantic ink is exempt and unfixed**: `--take-ink` (booked / trust / «✓ Відвідано») and `--ouchre` (`--missed`, `.fc-cap-full`) carry meaning that flattening to `--sumi` would erase, so they keep their tone and remain under AA inside a receded row — `--ouchre` fails at opacity 1 in light regardless (2.82:1), which is a token defect tracked as #3590, not something this component can fix.

- **Focus title colour (#6340).** `.fc-focus .fc-title` is `--take-ink` + `text-shadow: 0 0 8px var(--take-glow)`, not `--sumi` — the one deliberate exception to §6a-ink's "one neutral ink" rule (component-canon §6), because the focus row's essence line is the feed's own active-object signal, not a neutral run. Every receded depth (`.fc-depth-1`..`.fc-depth-4`) is untouched and stays `--sumi`.

- **When the row is squeezed, the HALL yields before the PRACTICE NAME (#3589).** `.fc-loc` was `flex-shrink: 0`, so it never gave up a pixel and `.fc-practice-name` absorbed all of it: at 390px «Ранкова Хатха» rendered as «Ра…» beside a full-width «Головний зал». That inverts the row's own information order — the essence line is **who**, the practice is **what**, and which room it is in is the last detail needed to tell two rows apart. Both ellipsise now, with the practice name shrinking later (`flex-shrink: 2` on `.fc-loc` against the default `1`). The location's **text** carries the ellipsis in its own `.fc-loc-name` span, not `.fc-loc` itself: a bare text node inside a flex container is an anonymous flex item, and `text-overflow: ellipsis` does not apply to one — it clipped mid-glyph («Голов») instead. The pin icon never shrinks; a lone pin beside truncated text reads as noise.
- **The detail line's GLYPH belongs to the projection, not to the slot (#4023).** `.fc-loc` was written for the hall, so its pin was hardcoded — true of every event row and false of every row whose detail is not a place. «Види абонементів» made it visible: an active plan's «8 · 60д · 2400 ₴» — visits, validity, price — sat under a **location pin**, an icon that names none of the three and asserts a place the row does not have. The slot is the row's **Подробиці**, and each projection names the glyph its own detail is about: `IEventFeedItem.MetaIcon` (default `location-pin`, so every event row is unchanged), `membership` for a plan. This is the §6 rule that status is never carried by colour alone, applied to the icon channel: an icon that means nothing here is not a neutral decoration, it is a **wrong statement** the eye reads before the text. **Every projection whose detail is not a place now names its glyph (#6323)** — the pin had survived on nearly every non-event row:

  | Detail line carries | Glyph | Projections |
  |---|---|---|
  | a hall / city / venue address | `location-pin` *(default)* | event rows (`FeedEventItemDto`, discovery, student, profile), practitioner (city) — rows with no detail (slot, booking, waitlist, client, membership, achievement…) render no glyph at all |
  | an amount (paid, owed, credited, charged, ordered, priced) | `payment` | Payment, Debt, Credit, RentCharge, Order, Product |
  | progress through a path | `milestone-step` | LearningPath (step count), Enrollment (required fraction) |
  | a public URL | `link` | ContentPage |
  | delivery status · channel | `send` | Notification |
  | hall-or-venue · window · rate of a lease | `room` | HostLease, LeasedHall |
  | a plan's visits · validity · price | `membership` | MembershipPlan (#4023) |
  | the date a request was sent | `clock` | CollaborationRequest |

  `FeedItemMetaIconLawTests` holds this structurally: an implementer either declares `MetaIcon` or is a declared place/no-detail projection with its reason, so a new projection cannot inherit the pin by omission.
- **The accent's letter falls back to the ESSENCE when the context eyebrow is blank (#4023).** The letter was taken from the instructor when there is one and otherwise from `StudioName` — which several projections legitimately leave **empty** (a plan that is on sale carries no status label, and the eyebrow is where the status would go). `FlowAvatar`'s `FirstLetter` default is a literal `?`, so the row rendered a question mark beside a perfectly well-named plan: the avatar claimed the row had no name, while the essence line right next to it printed one. So the order is instructor → essence → `?`, and `?` survives only for a row that genuinely names nothing.
- **The letter must always name the ENTITY, never a STATUS — a PRESENT eyebrow can fail the same law a BLANK one did (#4046 / DEC-081).** Seven projections put a status word in `StudioName` — `MembershipPlanFeedItem`, `PaymentFeedItem`, `DebtFeedItem`, `SlotFeedItem`, `ScheduleSlotFeedItem`, `ContentPageFeedItem`, `ClientFeedItem` (the seventh, found in review the same change — `ContextLine` is a bare relationship status, unlike `BookingFeedItem`/`MembershipFeedItem`/`WaitlistFeedItem`'s `"{who} · {status}"` composites, which stay eligible) — because none carries an instructor, so the eyebrow rung meant for a *name* (the studio on an event row) drew from a *state* instead: every WITHDRAWN membership plan rendered the same letter «З», from «Знято з продажу», while an ACTIVE plan correctly took its letter from its own name via the blank-eyebrow fallback above. The letter law is not "instructor → eyebrow → essence" — it is "instructor → entity name → essence", and an eyebrow that is not a name is not eligible, exactly as a blank one already is not. `IEventFeedItem.StudioNameIsEntityName` (default `true`) marks which projections' eyebrow is a name; the six above override it `false`, and `FlowCard` skips `StudioName` as a letter candidate when it is `false`, falling straight through to the essence. The rule is not "the eyebrow may never be the letter" — a studio-owned event's studio initial is a meaningful avatar and stays eligible; it is "a status word may never be the letter", wherever it happens to live.
- Title/studio/loc/time font-sizes are `calc(var(--text-*) * var(--k))`; the avatar slot is `transform: scale(var(--k))`; a receding `min-height` is `calc((--accent + 2*--space-3) * --k)`.
- **The line shortens and right-anchors** as depth grows (left edges converge to an off-screen-right point) — the item's own hairline. The drum's `rotateX` foreshortening is the **host's** job; the item ships this flat-scale form so it reads correctly with reduced motion.
- **Focus row boosts its avatar aura.** Each element variant declares its colour once as a per-element `--el`; `.fc-focus .fc-av` swells the aura distinctly — `box-shadow: 0 0 26px 0 color-mix(in srgb, var(--el) 72%, transparent)` — brighter and wider than a receded row, so the «зараз» element glow is unmistakable.
- `prefers-reduced-motion` → the `opacity` transition is dropped; scale/fade stay static.

## Variants — element accents

`fc-card--<element>`, each setting `--el` (drives ring colour + aura). Element colours only — **never invent a palette** (washi discipline set):

| Variant | `--el` (shipped mapping) |
|---|---|
| `wood` | `--wood` |
| `fire` | `--fire` |
| `water` | `--water` |
| `earth` | `--ouchre` |
| `metal` | `--sumi-3` |
| `default` / neutral | `--sumi-4` (no discipline) |

`AccentElement` on the item picks the variant; absent → `fc-card--default`. **A row that is not about a discipline has no variant at all (#6598).** `IEventFeedItem.HasDiscipline` (default `true`) is `false` for the service projections — client, order, product, achievement, content page, collaboration request, trust reflection — and for those `FlowCard` derives no stand-in element: the row keeps `fc-card--default`, the ambient field and the avatar carry an empty discipline set (which draws no aura), so nothing glows. The class projections (Slot/Booking) hard-code `AccentElement => null` yet ARE disciplines, which is why the flag exists rather than reading `AccentElement is null` — they keep the text-derived element (Smith 2026-07-07). Owner request via Danylo 2026-09-29: «служебные записи, у которых нет дисциплины» must not glow. The element itself is **never labelled** — colour (aura) is the only signal (canon §2 disciplines rule).

### The row's ambient field (#5939, TRC-FEED-VOCAB-001)

**Supersedes** the per-element «gradient −20%, 0→56%» accent this section used to imply: `fc-card--<element>` is
emitted on every row but has never carried a paint rule (measured 6/6 rows carrying the class, 0/6 painted), so
nothing was lost by retiring the recipe. **No left colour bar** (§0.2) still holds — the field is not a stroke.

- **What it is.** The row's element cloud — the same `FlowAvatar Ambient` source as the profile's `.pf-nebula`
  (canon §7: hue ← discipline, richness ← events) — lying along the row's horizontal midline. **Origin at the avatar**
  (~11% of the row), spent by the right edge. Nothing is authored here: no gradient, no new token.
- **Shape law (`.pf-nebula`'s).** Two INTERSECTED falloffs — vertical away from the midline, horizontal from the avatar
  outwards. Never a border, a bar, a clip or a straight edge. Rejected on sight: a left-anchored patch with
  `overflow:hidden`; a blob centred on the avatar; a tapered vertical left edge; a static left border.
  - **Narrow, measured exception (#6116): `overflow: hidden` on `.fc-nebula` itself, for LAYOUT containment, not
    shape.** The nested `.fa-ambient` is deliberately wider than `.fc-nebula`'s own box (`width: 234%`,
    `translateX(-50%)`) so its falloff can finish past the row before the mask below cuts it — but nothing bounded
    that layout box, so the overflow (already zeroed by the mask well inside `.fc-nebula`'s own right edge)
    still counted toward the row's, and the page's, scrollable overflow: every feed cell carried a 109px
    horizontal scroll on `.flow-content` at rest, independent of any `scaleX`/depth state. `overflow: hidden` on
    `.fc-nebula` (never `.fc-card`, never `.fc-avatar` — `.fc-focus .fc-av`'s glow is a sibling that still needs
    its own bleed room) clips only that already-invisible paint. **Measured, not inferred:** a before/after
    screenshot diff of the live feed (demo seed, 390×844, every row including the focus/`--k`-scaled one) showed
    max per-pixel channel delta 2/255 — imperceptible — while `.flow-content.scrollWidth` dropped from 499 to
    390 (`clientWidth`), i.e. the clip removes the scroll defect and nothing a viewer can see. This exception is
    narrower than the rejected pattern above: that one bans using a hard edge to FAKE the field's shape (a visible
    "left-anchored patch"); this one clips only paint the field's own mask has already zeroed, at the field's own
    box boundary — not a new visible edge. If a future change moves the mask's fade point closer to (or past)
    100% of `.fc-nebula`'s box, re-run the screenshot diff before assuming this still holds.
- **Aspect.** `FlowAvatar` gets `AmbientStretch` (`preserveAspectRatio="none"`): the default `slice` was authored for
  the near-square hero and at a ~5:1 row leaves a small patch instead of a field.
- **The avatar's own aura is not clipped.** `.fc-avatar svg { overflow: visible }` — the svg's own viewport clip read
  as a square patch behind the person.
- **Themes.** Not theme-aware, by decision: on paper (light) the cloud reads as a soft coloured shadow, on dark ground as
  a glow — the same sign the profile hero already has. Measured with field-on/field-off captures of one session:
  light −2…−8, dark +2…+11 (mean channel delta, per column), decaying to ≈0 at the right edge.
- **One element per row.** The item carries a single `AccentElement`, so the blend is one discipline per row; a
  multi-discipline blend needs the projection to carry the person's disciplines (open question, not done here).

#### The field is a depth/focus signal too, not a flat wash (#6100)

Before #6100 `.fc-nebula` carried one fixed opacity (`.6`) regardless of the row's distance from the
«зараз» focus — every other object in the row (title size, avatar `--k` scale, bottom-line width/glow)
already reads as a depth cue (§6 `--k` ladder, above), but the field only faded as a passive side effect
of the ancestor `.fd-item`'s own opacity compositing in the belt, which reads as **near-flat**: a
receded row's field and the focus row's field are barely distinguishable, the same complaint §6a-floor
records for text contrast and #5938 records for the row-level depth cue generally.

**The field is now an explicit depth/focus signal, riding the same `--fd-row` view-timeline that already
drives `fd-depth`/`fd-line` in the belt** (FeedPage.razor.css) — quiet near the rim, and distinctly
richer at the «зараз» row, moving in step with the row's own opacity rather than merely inheriting a
shadow of it. The standalone/non-belt card (no caller sets `Depth` today, per the note above) gets the
same relationship keyed off `--k` via `.fc-focus`/`.fc-depth-N`, so the two paths stay consistent.

**The intensity boost reads as growth from the avatar, not just brightening in place** — since the field
already originates at the avatar (~11% of row width, above), the focus state also scales the field
outward from that same origin (`transform-origin` pinned to the avatar point) rather than only raising
its opacity. A row approaching focus therefore reads as the field **spreading from the person it is
about**, not a wash turning up its dimmer — the "ignition" language the ambient field was named for.

**The client/student living stream (`Stream="true"`, §6c) keeps one flat field weight, matching its own
opacity/day-marker treatment** — a facet built to read as one even weight (no «зараз» drum) must not
gain a fake focus pulse from a channel it did not ask to join.

Static fallbacks (`@supports not (animation-timeline: view())`, `prefers-reduced-motion`) hold the same
two endpoints — quiet / focus-rich — statically via `data-fd-now`, exactly as `fd-depth`/`fd-line`
already degrade; the field's *animation* is dropped, not the distinction itself.

## The class row — D13 (DEC-201), spec-first #8120, built by #8121

> **Scope, stated once.** This section governs the row of a **class** — a feed item of `FeedItemKind.Schedule` (a slot, a booking of a slot, a class in «Актуальне», in the studio's «Розклад», in the calendar's day list). It **supersedes**, for those rows only, the person-focus row law (the three-line left column: studio · instructor · practice, with the circular accent and the capacity dots). The person-focus law stays in force for every row whose subject is **a person or a record** — a client, a student, a payer, a payment, an order, a membership — and for `ProfileEventRow`. D13-R4's last clause («the same marks in rows with a person») is how the two meet: a person row may carry the marks, it does not take the one-line anatomy. The board is `canvas/Statuses.html` (W1-M8-02); the render is `class-row.mockup.html`.

**Anatomy — one line.** `time · title · teacher short · online/hybrid mark · state`, with at most two marks beside the state and, only when an action is needed, a second line.

| # | Part | Rule | ID |
|---|---|---|---|
| 1 | Time | `HH:mm`, 17px 600, `min-width: 52px`; struck through on a moved or cancelled class | D13-R1, R5 |
| 2 | Title | the class name, 15px 600, the essence (the person is no longer the essence on this row); ellipsised, never wrapped | D13-R1 |
| 3 | Teacher short | first name + initial («Марія Б.»), 13px `--sumi-3`; dropped when the class has no named instructor | D13-R1 |
| 4 | Format mark | an online / hybrid glyph, 14px, after the teacher; none for an in-person class (the hybrid glyph arrives with #7308's data) | D13-R1 |
| 5 | Marks | at most **two** outlined 20px circles, left of the state: `₴` green — paid · `₴` terracotta — payment pending · `А` — membership · `+N` — queue. A person row carries the same marks | D13-R4 |
| 6 | State | **exactly one**, right-aligned, 13px 600 (below) | D13-R3 |
| 7 | Alert line | a second line, 12px, colour `fire` (`--ouchre-ink` — the ochre; owner 2026-10-21, registry item 16: **not** `--rose-ink`; on `EventOwner` «не оплачено» is ochre and the board wins. `Statuses` draws the row's alert, «пауза» and the pending ₴ in a terracotta, rgb(156,70,48): a divergence between two boards, recorded here, resolved by the owner's word) — «пауза» and the pending ₴ are the same colour; it read `--ouchre-ink` until #8150, which is a different, browner tone), **only** for an alert that needs an action (below) | D13-R2 |

**The state — one word, by priority** (the first that applies): **now / paused** («зараз» green, «пауза» terracotta) → **yours** (the viewer's own relation: «записано», «у черзі · N», «було», «пропущено») → **capacity** («5/8», «Повно» — §6d wording; an individual session has none, #6767) → **past** (a host's «N присутні», «завершено»; «скасовано» for a cancelled class). «чернетка» is the host's state of a draft. Row height is at least 56px (a one-line row), 72px with an alert line; the hit area is the whole row.

**The alert line has two sources and the row computes neither** (D14-H8):

| Alert | Source | Examples |
|---|---|---|
| An action someone must take | the **open `ActionItem` of the row's subject** (the same item «Потребує дії» lists, #7311) — read by the subject reference, shown only while the item is open | «Відмітьте присутніх», «Оплатіть до 09:00 · 350 ₴», «2 не оплатили · 700 ₴», «Поверніть 3 оплати · 1 050 ₴» |
| A state of the slot | **Scheduling**, derived from the slot (`Paused` #7309, `OriginalStart` #7307) — not an `ActionItem` | «Пауза · продовжимо о 12:40», «Перенесено на 20:30» |

**Past, cancelled, moved** (D13-R5, R6). A past class is muted (opacity 0.6 on time, title, teacher and state) **unless it has an alert** — then it reads at full weight, because someone has to act. A cancelled class is struck through (time and title) and says «скасовано»; with an alert it is not muted. A moved class shows the **struck original time** and the alert «Перенесено на …». A host's past class shows «N присутні» (the attended count, `RunAttendedCount`); the viewer's own past class shows «було» / «пропущено» (`ViewerPastMark`).

**Accessibility** (WCAG 2.2 AA; the mockup carries each of these, both themes side by side).

- **The row's accessible name is its meaning, not its parts**: «time, title, teacher, state, alert» — e.g. «10:00, Mat Pilates, Катерина Л., записано, Оплатіть до 09:00 · 350 ₴». The state and the alert are in the name because they are why the row is on screen. The row is one control (`role="button"` / the host's link), the whole row is the hit area, and its focus ring is `:focus-visible` — 2px `--take`, drawn inset so it is not clipped by the column; hover is `--key-press`.
- **A mark names itself** (`aria-label`, never the glyph): «сплачено», «очікує оплати», «абонемент», «у черзі, N». The format mark names itself too («онлайн», «гібрид»). The marks are decoration for a sighted reader only in the sense that the row's name already carries the state; the alert line always repeats a pending payment in words, so the mark is never the only carrier.
- **The two `₴` differ by more than colour** (WCAG 1.4.1): green = **solid** outline, terracotta = **dashed** outline, in the mockup; the board draws them by colour alone, so this is a shape channel added to it (Decision 7 below).
- **The muted past is made with ink and weight, not opacity** (Decision 8). Measured on the live tokens: `--sumi` at opacity 0.6 on `--paper` is **3.69:1** in the light theme (below the 4.5:1 AA floor for 13–17px text; 5.72:1 in dark), while `--sumi-2` is **5.99:1** light / **7.25:1** dark. The state words `--take-ink` (5.33 / 7.39) and the alert's `--ouchre-ink` (5.20 / 7.27) pass in both themes. This is the same trade the feed's opacity ladder already settled (§6a-floor, #3572).
- **Strikethrough is never the only signal**: a cancelled row says «скасовано», a moved row carries «Перенесено на …».

**What this retires on a class row** (named, so nothing is removed by silence): the circular avatar accent and the element aura, the studio eyebrow, the three-line left column, the **capacity dots** (capacity is the state word), the «зараз» focus row's bold take-ink essence (the lit state «зараз» replaces it) and the `FlowFeedItem` right-stripe order of #6845. The ambient field (#5939) and the guest-instructor marker (#4936) are **not decided here** — see the open points. `Stream` rows (the student's living stream, #3334) take the same anatomy; they simply show no past mark.

**Built, and not yet (#8121, `Release.Feed.ClassRow`).** `FlowClassRow` draws everything the current class items can answer: the anatomy, the state by priority (draft, cancelled, paused, now, booked, capacity «5/12» / «Повно», the viewer's «було» / «пропущено», the host's «N присутні», «завершено»), the payment marks (`₴` solid, `₴` dashed, `А`) limited to two, the online / hybrid glyph (`online` and `hybrid` are registered in `FlowIcon`, three optical sizes), the muted past by ink, the struck cancelled / moved time, «Пауза · продовжимо о …», «Перенесено на …», «Відмітьте присутніх» (read from the open `ActionItem` of the class by the host page), the studio only in a mixed feed, «· гість», and the accessible names. The schedule cells of a host and a teacher now carry the booked count the way «Актуальне» does (#3191). **Built since (#8134, S1b-1):** the slot's own facts now reach every projection — `FeedSlotDto` carries `OriginalStart`, `ResumeAtUtc` and the slot's `Status` from **all five** producers (until then only the teacher's feed filled the first two, so the host's «Розклад» could never say «пауза» or «Перенесено»), `FeedEventItemDto` says «скасовано» / «чернетка», the student's own rows (`EnrichedBookingDto`, from the `ScheduleSlot` the client already loads) carry format, resume, original start and a cancelled class, and the host's «Відкриті» lists a **paused** class (it was filtered out with the rest of the non-`BookingOpen` ones; the teacher's feed has listed it since #7309). **Built since (#8141, S1b-2):** the queue mark `+N` on the host and teacher cells — how many people wait for a place, read in one batched query of the waitlist for the full classes of the cell, drawn only while the class is still to come, first of the marks (DEC-370 item 2); a failed read leaves the row without the mark. **Not yet — #8147:** «у черзі · N» for the person who waits — the student has no row for a queued entry today, so it needs its own read and row. **Built since (#8166):** a class row names its studio only when the loaded set mixes studios — the feed decides it over its own set (`FeedEyebrowPolicy.MixesStudios`, passed to the card as `HideStudio`), as the calendar's day does — over the cell's WHOLE loaded set (as the eyebrow rule is), not the tab or the narrowing on screen, so the studio does not appear and vanish as a person filters; a feed of one row, or of one studio, names none (found on staging: the lone row named its studio and the title was cut to 8 characters). **Built since (#8142, S1b-3):** the host's two money lines — «Без оплати: N · сума ₴» (with the dashed `₴`; one form for every N, no grammatical gender — the owner's A-1 of 2026-10-21, #8164; the board's «N не оплатили» was replaced) and «Поверніть N оплати · сума ₴» — read from the space's open `PaymentAwaiting` / `RefundOwed` items (the refund sum is the **full payment**: a partial refund is a stated limit, DEC-370 item 7, with no task yet), the count from the items and the sum from Payments (`ClassMoneyClient`, one read per open item, only while the item is open); a failed read leaves the row without the line. One line at most: attendance to be marked, then a refund owed, then a debt (paused and moved keep theirs). **Not yet — #8150:** the student's own «Оплатіть до {час} · {сума} ₴» — the deadline has no home on the student's side. **Known limits of S1, shared with the card it replaces:** a row judges «now / past» when it renders, so a page left open across a class's start does not change until the next render; the open items are read when a cell is entered (and on the live signal in «Актуальне» only), so the attendance alert of another cell can lag until the next load. The booked count on the host and teacher cells is read only while the flag is on. **Not yet — #8135:** `CalendarDayRow`. **Split out — #8122:** the swipes.

**Decisions** (`Decision: … — источник: …`):

1. **Decision: the class row replaces the person-focus law for `Schedule`-kind rows only; person and record rows keep it.** — source: D13-R1 and R4 («the same marks in rows with a person» presupposes person rows survive); the Statuses board draws class rows only, so it decides nothing about person rows.
2. **Decision: capacity is the state word («5/8», «Повно»); the capacity dots are not drawn on a class row.** — source: D13-R3, board Statuses («1/12», «Повно»).
3. **Decision: when three marks apply, the order is `+N`, `₴`, `А`, and the first two are drawn.** — source: none ratified; the three are never all true at once in the boards (a membership-covered class is not separately paid), so the rule only names a tie-break. Flagged for the registry.
4. **Decision: the row is 56px at least (the Statuses board draws 52; 56 clears the 44px touch target with room) and an alert line grows it by its own height — about 59px, measured on staging 2026-10-21; the «72px with an alert» this line used to say was the mockup's missing `box-sizing` (56 + 16 of padding), not the board (#8166). The whole row is the hit area, and a title that does not fit is ellipsised on the one line.** — source: board Statuses (the truncated «Вечірня він…»), §9 touch targets.
5. **Decision: the studio is named after the teacher only in a feed whose loaded set mixes studios (the `FeedEyebrowPolicy` rule, #5948); a single-studio cell shows none.** — source: DEC-370 item 3 (owner answer, registry item 22; it was this spec's open question, recommendation accepted). The boards draw none because they draw single-studio cells.
6. **Decision: the accessible name of the row is «time, title, teacher, state, alert»; a mark carries its own `aria-label`; the focus ring is the 2px inset `--take`.** — source: component-canon §9, review of #8123.
7. **Decision: the pending `₴` is drawn with a dashed outline, the paid `₴` solid, so the two differ by shape as well as colour.** — source: WCAG 1.4.1, review of #8123 (the board draws them by colour alone; the dash is an addition to the board).
8. **Decision: the past/cancelled muting is `--sumi-2` ink at weight 500, not `opacity: 0.6`.** The intent of D13-R5 («muted») is kept; the means changes because the opacity fails AA in the light theme (3.69:1 measured). — source: component-canon §9 / §6a-floor (#3572), review of #8123.

**Answered by the owner, 2026-10-20 — [DEC-370](../../../domain/decision-log.md)** (these were the open points; they are decisions now):
- **Studio in a mixed-studio feed** — after the teacher, only where the loaded set mixes studios (item 22); none in a single-studio cell.
- **The ambient field (#5939) and the element aura** — removed together with the avatar (item 23).
- **The guest-instructor marker** — «· гість» appended to the name, viewer-relative as before (item 24).
- **The hybrid glyph** — registered in `FlowIcon` with the build of this row (#8121), three optical sizes, a thin line per `icon-system-spec.md` (item 26).
- **Marks on person rows** — of the person rows, only the host's «Гроші» rows carry the payment mark (item 25, *reading*: the student's own class rows keep the D13-R4 marks of the Statuses board).
- **The tie-break of three marks, the capacity word, the dashed mark and the muted past** — ratified (item 31): `+N`, `₴`, `А`, then the source chip; «5/8»; the dash; `--sumi-2` ink instead of opacity.

## Capacity

The meta slot shows one of three, driven by `CapacityBooked` / `CapacityTotal`:

- **6 lantern dots AND the ratio** (`fc-dot`, filled `fc-dot--on` in `--take`; the ratio in `fc-cap-count` as `booked/total`, e.g. `1/16`) when both numbers are known and the class is not full.
- **«Заповнено»** (`fc-cap-full`, `--ouchre` text on `--ouchre-lo`) when booked ≥ total.
- **`N місць`** count (`fc-cap-count`) when only a total is known.

`fc-cap-count` is **`--sumi`, like every other neutral run in the row** (#3577, canon §6a-ink). It was `--sumi-2` — one step darker than the `--sumi-3` of the row's other secondary lines — as the block's **informative** channel, on the #3342 reasoning that `--sumi-3` at 11px measures 2.96:1 (light) / 3.78:1 (dark) and so is under AA on its own. That reasoning was right and did not go far enough: `--sumi-2` is under AA too *once the row fades*, at 3.04:1 light / 4.02:1 dark at the `.68` floor. **The right column's three-step tonal read is therefore retired** — it was `--sumi` time · `--sumi-2` occupancy · `--sumi-3` day; it is now one ink, and the column's hierarchy is the time's 13px/700 against the 11px/400 beneath it. The occupancy keeps its *informative* distinction the way it always really had it: the exact `booked/total` ratio beside the glanceable dots (#3342), which is a channel, not a tone.

### An individual session has no meter (#6767)

`IEventFeedItem.IsIndividual` (default `false`; set by the slot-shaped projections from `ScheduleEventType.Individual`) replaces **the whole capacity block** — dots, ratio, «Заповнено», «N місць» — with **one label, «Індивідуальне»** (`fc-cap-individual`, `Feed.EventTypeIndividual`, `--sumi`, same 11px/400 slot as `fc-cap-count`). One seat has no «how full»: six dots over a capacity of 1 can only be empty or «Заповнено», and «0/1» is the figure the issue calls useless. The past-mark, «У вас є запис» and the payment mark are **orthogonal and unchanged**. Colour is not the signal — the word is.

### The two channels are joined, not alternatives (#3342)

The dots and the number are **one block**, not a choice between them — the Accessibility rule below («capacity has dots **and** text») is a requirement on the *same* row, and this section used to defeat it by listing them as separate cases: dot markup was emitted only when `CapacityBooked` had a value, and the text only when it did **not**, so the two channels were mutually exclusive in every row that had them both. The dots are the glanceable channel (how full, at a glance, without reading); the ratio is the exact one (how full, precisely, and for anyone the dots' tone does not reach).

### The meter must never read empty while someone is already in (#3342)

Filled count = `clamp(ceil(6 · booked / total), 1, 5)` when `booked > 0`, and exactly `0` when `booked == 0`.

Three properties, each load-bearing:

- **`ceil`, not `round`.** `round(6 · 1/16) = 0`: a class with one person in it rendered **six identical grey dots** — pixel-identical to a class nobody has booked. A meter whose lowest twelfth of its range is indistinguishable from empty is not measuring; the first booking must light the first dot.
- **Floor of 1 for `booked > 0`** — the same statement from the other side, and the one that survives a future change of dot count: *someone is in* is never drawn as *nobody is in*.
- **Ceiling of 5 while not full.** Six lit dots is what **full** would look like, and full has its own mark («Заповнено»); `ceil` would otherwise light all six at 15/16. The last dot is reserved for a state this branch never renders, so it must stay dark.

### A class that has ended (#3081, canon §6c) — timeline facets only

Once `EndUtc` has passed, the row carries `fc-card--past`: the avatar goes **grayscale** (`filter` on `.fc-avatar`, FlowCard's own wrapper — no `::deep` needed, and it desaturates the whole subtree it paints) and the **occupancy slot is replaced** by `fc-past-label` «Відбулося» (`--sumi-3`). Replaced, not joined: capacity answers *can I still get in*, which a finished class does not have, and the `Feed.Booked` label is a commitment in the wrong tense once the class is over — so a booked past row shows the past mark alone.

**This mark belongs to the «зараз» drum, and lives only where the drum does (`Stream="false"`, #3334).** Its whole argument (below) is that the drum's opacity ladder cannot also carry time, so a *second* channel — grayscale + label — must. On the **client/student living stream** the drum is retired (page spec → *Living stream*), so that argument no longer holds: there is no opacity ladder to collide with, and a finished class simply reads by its own past `HH:mm`/relative day and ages out. `Stream="true"` therefore suppresses `fc-card--past` and the past-label entirely (the row renders its ordinary capacity/booked state). The per-row time is never suppressed by `Stream` — a stream still says *when*.

**«Клієнти» is a second exception, for a different reason (#3373).** Its axis is `RelationshipStartedAt`, and the cell's own window is **backward-only** — every relationship *began*, none is still to begin (page spec, «Клієнти» section) — so this projection's `EndUtc` (`== StartUtc`, a client has no duration) is **always** in the past, on **every** row, without exception. Unlike the living stream, the drum and dates are **not** retired here — «Клієнти» keeps `BeltManaged` depth and day markers. Only the past-mark is meaningless: a signal that reads the same on every row distinguishes nothing, which is the opposite of what §6c's mark exists to do. `Stream="true"` is set here too, for that one narrow effect — suppressing `fc-card--past`/the label — without adopting the rest of the living-stream package.

**Three things this deliberately is not.** It is **not opacity** — `fc-depth-N` and the belt's scroll-timeline already spend opacity on distance from «зараз», so a finished class at the scrollport centre would render brighter than tomorrow's at the rim; the one channel that cannot carry time is the one already carrying position. It is **not `StartUtc`** — that is the booking gates' boundary (you cannot commit to a class already running), while the eye is asking whether the thing is *over*, so a class in progress stays present. And it is **not «Відвідано»** — that needs attendance the feed contract does not carry (`IEventFeedItem` has capacity and `BookingId`, no attendance; #3110), and deriving it from `BookingId` would tell a person they attended a class they missed.

### Whether the seat was PAID for — orthogonal to whether it happened (#5622)

The booked-label answers *do I have a seat*; `fc-payment-label` (`IEventFeedItem.PaymentMark`, `BookingPaymentMark`) answers a different question, *did I pay for it* — the two do not gate each other and both can be true or false independently of the past mark above. A refund can land on a class already attended; a payment can still be awaited on one that has not started yet. So this mark renders **outside** both the `_showPastMark`/`fc-booked-label` branches, on past rows and future rows alike, whenever the projection has something to say — **with one exception, below.**

Four states, an owner ruling (2026-09-14, #5622) that settled an open question the task shipped with — a booking can be unpaid-and-not-required (free), refunded, or paid by a membership rather than money, none of which the original "Оплачено / Очікує оплату" pair covered:

| `BookingPaymentMark` | Label | Ink | When |
|---|---|---|---|
| `None` | *(nothing renders)* | — | Not booked, **or** a free class. Absence is the honest answer here — «Оплачено» for something that cost nothing is not true, and «Очікує оплату» invites a payment that was never due. |
| `Paid` | «Оплачено» | `--take-ink` | Settled in money (`PaymentStatus.Completed`/`Accepted`). Same word `PaymentStatusFormatter` already uses for the studio-facing payments cell — #5622's own ask was that the two surfaces share vocabulary. |
| `AwaitingPayment` | «Очікує оплату» | `--ouchre-ink` | Money is owed and nothing (or nothing settled) has been paid, **and the class has not yet ended** — see #5765 below for what happens once it has. The mark is not a separate button — the row's existing tap → `EventDetail` is the route, **for a FUTURE class only**: `EventDetail` renders `Detail.Pay` when `_paymentState.OwesPayment && _model.StartUtc > DateTimeOffset.UtcNow` (#3402/#4345), which is the route back #3402 found missing for a still-prospective class. **A PAST unpaid class has no self-serve pay key at all** — #4345's own owner ruling: debt for a class already held is settled through the STUDIO's side (`RecordPaymentSheet`/`DebtDetail`'s «Записати платіж»), never through the future-booking prepay flow, so the mark there is informational only, same as `Refunded`/`Membership`. |
| `Membership` | «Абонемент» | `--sumi` | Drawn from a `MembershipPlan` rather than money (`Booking.MembershipId` non-null) — resolved from the booking alone, without asking Payments at all, so a membership visit can never disagree with itself about whether it was "paid". |
| `Refunded` | «Повернено» | `--sumi` | `PaymentStatus.Refunded` or `RefundOwed` — the payer's own card reads "getting money back" the same way whether or not the provider call has actually completed (`RefundOwed`'s own doc comment: a human settles it manually); that operational distinction is the studio's business, not the payer's. |

`Paid`/`AwaitingPayment` reuse the exact semantic inks `Attended`/`Missed` already carry (`--take-ink`/`--ouchre-ink`) — they are exempt from §6a-ink for the same reason those are: real meaning, not a neutral run. `Membership`/`Refunded` are neutral *facts*, not warnings, so they take `--sumi` like `fc-past-label--count`.

Today only `StudentCommitmentFeedSource` (the student's own «Актуальне» — the surface the owner actually asked about) populates `PaymentMark`; every other `IEventFeedItem` implementer keeps the interface default (`None`) and is visually unchanged.

#### The one exception: AwaitingPayment on a class that has ended (#5765)

Before #5765, `BookingPaymentMarkClient.Resolve` computed `PaymentMark` purely from payment/order state, with no read of `SubjectIsEventInTime`/`EndUtc` — so a booking for a class that had already happened, with payment still outstanding, kept showing «Очікує оплату» indefinitely: the past mark (§6c, above) rendered too, and the two coexisted the same way `Paid`/`Refunded`/`Membership` legitimately still do on a past row.

**Owner ruling: for `AwaitingPayment` specifically, the past mark supersedes rather than coexists.** Once `_showPastMark` is true (the row's subject is an event in time, that event has ended, and the facet is not a living stream), an `AwaitingPayment` mark is suppressed — «Відбулося» is the only thing the row says about the class. Money still owed for a class already held is a different, out-of-band/collections-style concern (the same one #4345 already routed to the studio's own side, above) rather than a live "you still owe for an upcoming class" nudge, and the informational-only prepay mark for a past class had no self-serve action behind it anyway. `Paid`/`Membership`/`Refunded` are **not** affected — they keep #5622's original orthogonality and still render on a past row (`FlowCard_PaymentMark_SurvivesOnAPastRow`); only the specific past+unpaid combination changes. `FlowCard._showPaymentMark` is the gate; `BookingPaymentMarkClient.Resolve` itself is unchanged — the projection still says what it owes, FlowCard decides whether that fact is still worth a line once the class is over.

## States

`default` (receded per depth) · `focus` (Depth 0 — lit bottom border + swelled aura, title ×1.06) · `booked` (`fc-card--booked` + a `--take` check badge on the avatar) · `hover` (the row's **bottom border lights to the take line + glow** — see below) · `focus-visible` (take outline on the row). No card fill, no frame, no drop-shadow in any state — **only the bottom border** expresses the row (canon §0/§6).

**Hover is a second trigger for the «зараз» lit state, not a state of its own (#3987 → #3997 → #4047).** The row is the button, so it must answer edge-to-edge; the only channel canon leaves open is the line, so hover lights the same line, to the same values, that the drum's focus row already reaches. Three passes to get there, and the last two are the instructive ones. **#3987** removed a hover *fill* — a background plane behind a row with no border-radius reads as a hard-cornered box, against §0's line law — leaving a colour shift on a 20px chevron as the whole cue, which is not perceptible at a glance. **#3997** lit `.fc-card::after`, FlowCard's own hairline, and had no effect on anything shipped: **every belt this row renders in hides that pseudo-element and draws the line itself** — `FeedPage.razor.css` (`.fd`, all 19 call sites in `FeedPage.razor`) and `FlowCalendar.razor.css` (`.fcal-panel-body`, `.fcal-week`). **#4047** moved the trigger to the element that actually owns the row's line in the feed belt — `.fd-item::after` — via `:has()` from the ancestor, reusing the drum's own lit values (86% / 2px / `--take` / `0 0 9px --take-glow`; the client/student living stream keeps its own 94% width, see the page spec). **The calendar's two belts are covered too, as a separate fix (#4052, tracked at the time of #4047 rather than folded in — see `FlowCalendar/spec.md` → Month/Week behaviour)** — their rows carry `.fcal-panel-item::after` / `.fcal-week-item::after`, each lit via `:has()` to their own belt's values (`fcal-line`'s lit mark), not the feed's 86%/2px. So current-focus and hover are two triggers for **one** visual event, on **one** element, rather than two mechanisms on two elements competing to be seen. FlowCard's own `#3997` rule stays for the non-belt case, which nothing suppresses and nothing currently renders.

Two consequences worth stating, because both were missed once: a hover rule on that line must switch the row's **animation off** (`fd-line` runs with `both` fill, and CSS animations outrank normal author declarations — a plain rule is silently overridden), and a **declared** rule is not a **rendered** one, which is why this state's guard is a computed-style E2E check (`FeedHoverLineTests`) and not a stylesheet string match.

### The one row that ASKS instead of telling — pending trust reflection (#2601)

A row of kind `Trust` is a sealed act you were present at whose **reflection window (48 h from the class's expected end) is still open**. It carries a right-column label — `fc-trust-label`: the `trust` icon + «Чи змінила довіру?», `--take`, the same weight as the booked label — and its next-move **navigates** to `/me/reflection/{OccurrenceId}` rather than opening a detail sheet in place (§6b: one detail per feed-item kind; the choice «Сторінки» made in #2510).

It needs the label because **every other row in the feed tells you something and this one asks you something**, and without it the row is visually indistinguishable from the ordinary class row it stands in for — which would leave the trust form as hidden as it was when nothing in the app linked to it at all. Icon **and** text, never the tint alone (status is never carried by colour).

Two rules the row depends on, both enforced upstream rather than here:

- **It supersedes the attended-booking row for the same class** (`DefaultActiveFeedStore.MergeReflections`, keyed on slot) — one class shows once. When the window closes or the reflection is given, the act stops being pending, the row is simply not returned, and the ordinary history row takes its place back. Nothing has to remember to clear it.
- **It is the person's question, not a studio's** — the read behind it is deliberately cross-tenant, because a person is not owned by a studio and the classes they attended this week may be at three of them.

### Read-only rows — no `OnOpen`, no chevron (#2506)

A row given **no `OnOpen`** renders `role="article"`, is not focusable, and shows **no chevron**. The chevron is the row's *"this opens something"* affordance, so a row that opens nothing must not display it — a row that advertises a drill-in and does nothing when tapped is the defect users report as *"the app froze"*.

This is a real state, not a theoretical one: a feed cell whose items are **facts rather than tasks** has no next-move to offer. «Досягнення» (an achievement unlock — nothing to accept, cancel or settle) is the first. The chevron used to render unconditionally, which stayed invisible only because every consumer happened to supply an `OnOpen`; live verification of that cell exposed it.

### Some rows have no time at all — and then show none (#2512)

An item may legitimately **have no time**, and the row must then render **no time and no day** — not a fabricated one. `IFeedItem.HasTime` (default **true**) declares it; `FlowCard` renders the `fc-rtime` block only when it is set.

Every feed the drum carried until now stood on a real instant — a payment's creation, an achievement's unlock, a page's last edit — so the time slot was computed unconditionally from `StartUtc`. A **product catalogue** is the first projection with no clock anywhere in it (`ProductDto` carries name, category, price, stock, availability — and no timestamp). Rendering the slot anyway would print `03:39` on a T-shirt: the same class of quiet lie as a chevron that opens nothing (#2506) or a month-old row that reads as today (#2479). A row that does not know when may not pretend.

A cell whose items have no time also has **no axis of time** — page-canon §6 requires it to say what orders and bounds it instead (for «Товари»: availability above «зараз», the catalogue itself as the bound).

### When — the row carries a time; the DAY lives on the divider (#6862, supersedes #2506)

The right column shows the **time only** (`fc-rtime`). The relative-day text under it (`fc-rwhen` — yesterday · today · tomorrow · weekday · `d MMM`) is **removed from every cell** (owner ruling 2026-10-02, #6848 point 5). #2506 had added the absolute-date fallback so a backward 90-day row never read as «this morning»; that job now belongs to the **day divider**, which appears in every dated cell whose rows span two or more distinct days ([`me/feed` → Day markers](../../pages/me/feed/spec.md)). A row therefore never says a date itself — the divider above it does.

## Accessibility

- An **openable** row is `role="button"`, focusable, `aria-label` = «Відкрити» + title, and the whole row is the hit-area (≥44px, canon §1 touch-target guard) — not just the chevron, which is decorative (`aria-hidden`). A **read-only** row (no `OnOpen`) is `role="article"`, carries no `tabindex` and no chevron: it is content, not a control, and must not be announced as one.
- Booked badge carries `aria-label`; capacity block carries `aria-label` = «N з M місць».
- Colour is never the only signal — element aura is decorative; capacity has dots **and** text; booked has a check glyph. Focus-visible = `2px --take` outline.
- `prefers-reduced-motion` respected (static fade). `prefers-contrast` → deepen tone, never add lines.

## Composition

- **Composes:** `FlowAvatar` (person accent — thin ring + discipline aura), `FlowIcon` (check badge, location pin, open chevron). Type-accent projections use the squircle `FlowIcon` (border-radius 33%, type colour).
- **Composed by:** the **FeedPage drum** (`Components/Pages/Student/FeedPage.razor` → `.fd-item` wrappers), and detail sheets (the *expanded* same item). **Not** composed by any `FlowFeed<TItem>` — that host was removed (#1944).

## Guest instructor marker (#4936 / DEC-105, owner ruling 2026-09-03)

A teacher with an **Active** `StudioCollaboration` at the row's tenant is a **guest**, not a resident —
`IEventFeedItem.IsGuestInstructor` (default `false`) says so; `DiscoveryFeedSource` (shared by
`FollowedStudiosFeedSource`) is the only source that populates it today, by joining each instructor
actor's collaborations to the slot's tenant. The row is otherwise byte-identical to a resident's — same
accent, same essence, same detail line — so without a marker a studio's own audience cannot tell it hosts
this person rather than employs them, which is the legibility DEC-105 left open.

The eyebrow (`fc-studio`, §6 person-focus law: studio-only for a person row) appends `" · <label>"` when
`IsGuestInstructor` is true — the same "append a label" shape the booked-state row already uses (mockup:
*Booked state*, «… · ви записані»). **Text only, one neutral ink** (`--sumi`, canon §6a-ink) — no colour,
no badge, no second line. The label is `Localizer["Feed.GuestInstructor"]` (`Feed.GuestInstructor` resx
key, en "guest" / uk "гість").

**The marker is viewer-relative, not merely source-relative (DEC-131, #5740).** `IsGuestInstructor`
being true is necessary but not sufficient to render the append: it must also be true that the row's
tenant is **not** the viewing user's own operating tenant (`FlowClaimTypes.TenantIdSnakeCase`, null for
a login with no studio of its own). A viewer who operates the row's own tenant is not "the studio's
audience" DEC-105 defined the marker for — they are the studio. Any consumer of
`DiscoveryFeedSource`/`FollowedStudiosFeedSource` output must apply this gate; it is not specific to one
widget (see `DiscoveryFeedSource.GetAsync`'s `viewerTenantId` parameter, threaded from
`WorkspaceUpcomingSource` → `WorkspacePage` (#5769), and from `FollowedStudiosFeedSource`/
`FollowedActorsIntentFeedSource` via `DefaultActiveFeedStore`'s «Обране» and tracked-«Актуальне» legs
(#5839, DEC-131)). The Discover cell needs no such wiring: it never renders this marker at all —
`PractitionerDiscoveryFeedSource`'s `PractitionerFeedItemDto` never overrides `IsGuestInstructor`.

## Status-word marker (#6108)

A cell whose axis is **STATUS via row position** (§6 — «Навчання», the «Оплати»/«Сторінки» shape) needs
its settled half marked, but not every such cell can carry the mark the way «Оплати»/«Сторінки» do —
those two are single-tenant, so their eyebrow can be **repurposed** entirely for the status word
(`IEventFeedItem.StudioNameIsEntityName = false`, #4046/DEC-081). «Навчання» is **cross-tenant**: its
eyebrow's main slot must stay `StudioName` (which studio owns which curriculum is a fact row position
cannot carry for a student enrolled at more than one — `docs/ui/pages/me/feed/spec.md` → «Навчання»), so
repurposing it was never available here.

`IEventFeedItem.StatusSuffix` (default `null`) is the escape hatch — but it renders in the row's **RIGHT
column** (`fc-status-label`, beside the time, the same slot family as `fc-past-label`/`fc-payment-label`),
**not** the eyebrow. Text only, one neutral ink (`--sumi`, canon §6a-ink) — no colour, no badge, matching
«Оплати»/«Сторінки»'s own plain status word. `EnrollmentFeedItem` is the first (and, as of #6108, only)
populator: `null` while `Active` (the unmarked default — the row's position above «зараз» and its
progress fraction already say "unfinished"), `Enrollment.Completed`/`Enrollment.Withdrawn` (the same resx
keys `EnrollmentDetail`'s own hero pill uses) once settled. Resolved in the owning feed source
(`EnrollmentsFeedSource`), never inside the feed-item record itself — the same already-resolved-string
contract `ContentPageFeedItem.StatusLabel` established.

**Two shapes were tried and rejected before this one, both live-verified against `stand.student@demo.flowos.ua`'s real dev-DB enrollments (mixed Active/Completed/Withdrawn, all one tenant) rather than a synthetic fixture — a screenshot proves a slot renders, not that it survives real data:**

1. **An eyebrow `" · <label>"` suffix, the same shape `IsGuestInstructor` draws.** This looked right by
   analogy but failed two different ways in the same run. First: `FlowCard`'s `HideEyebrow` (#5948)
   suppresses the whole eyebrow div whenever `FeedEyebrowPolicy.Key` (`StudioName` + the guest marker)
   is *constant* across the cell's loaded rows — true for the ordinary, non-cross-tenant student (one
   studio), which is exactly the account this was verified against. Folding `StatusSuffix` into `Key` the
   way the guest marker already is fixed that half. Second, and only visible once the first was fixed and
   the eyebrow actually rendered again: the real tenant's own name (`Демо-стенд · перевірка бронювання`)
   plus a trailing `" · Завершено"` overflowed `.fc-studio`'s `text-overflow:ellipsis` at 390px, and the
   suffix — always the LAST thing appended — is exactly what a right-truncating ellipsis cuts. A studio
   name is not bounded, so a suffix appended after it is only ever as safe as the text ahead of it.
2. **A standalone fallback `<div class="fc-studio">` rendered only when `HideEyebrow` is true**, tried
   as the fix for the first failure above before the second was found. It duplicated `FeedEyebrowPolicy`'s
   own constancy reasoning in a second place (a render branch in `FlowCard` deciding, again, whether the
   eyebrow content is "the same as always") and still shared the eyebrow's column, so it did not survive
   contact with the second (truncation) failure either.

The right-column placement has neither problem: it never shares a text run with `StudioName`, so nothing
ahead of it can grow long enough to push it off-screen, and it does not participate in `HideEyebrow`'s
constancy question at all — `FeedEyebrowPolicy.Key` is unchanged from before #6108, still `StudioName` (+
the guest marker) only.

## Discrepancies / backlog

- **`FlowFeed<TItem>` host removed (#1944)** as dead code — the real host is the FeedPage drum. Any older spec text saying "composed by FlowFeed" is corrected here.
- **`FlowCard` is still event-specific** (studio/title/capacity/time) — one projection, not yet the fully generalised §6 frame (Контекст/Суть/Подробиці + reorderable right role-stripes). Generalise, then map payments/CRM/students onto it. (#1886)
- **Fold `CrmClientCard` + `CrmClientDetail`** into the CRM projection (card = row, detail = expanded row). (#1886)
- Two **ratified-but-unbuilt** feeds (`bookings`, `crm-reminders`) will project into this frame once built — each a future domain-projection + UI task. *(narrowed, canon-rot sweep #2460: `payments` **is built** — `Feed/FeedGroupPolicy.cs:14,53-54`, #2326.)*
- Sparse-fill (filler rows after the terminus so an empty and full feed look identical) is an **open context** — proposal in #1943.
- Related: #1886 (feed system) · #1943 (sparse-fill). *(The old "#1949 — follow/subscribe" pointer is retired: follow shipped for teacher + studio and the Favorites feed is built on it, #2412.)*

## The right column's order, and a status that has a tone (#6845 — shared with #6846 and #6848)

**The status mark sits ABOVE the time, in every cell that sets `IEventFeedItem.StatusSuffix`** (owner ruling 2026-10-02, recorded on #6848 and #6845: one right-column order everywhere, not a per-cell choice). Top to bottom: **status** (`fc-status-label`) · **time** (`fc-rtime`) · then whatever the row already carried below it (occupancy / past-mark / payment mark). Before this it rendered *under* the time, so a row with a status read «14:00 / Скасовано» and the exceptional word was the quietest thing on the right. A row with no `StatusSuffix` is unchanged, so every projection that does not set one stays byte-identical.

**All supported statuses show the mark, the normal state included** (owner ruling, #6848/#6845 2b): a confirmed booking says «Підтверджено», not nothing — silence on the normal state was the earlier rule (`EnrollmentFeedItem` returns `null` while Active) and it stays that cell's own choice until it is ruled on; nothing here forces it.

**Coloured text, no fill (owner ruling #6845 2).** `IEventFeedItem.StatusTone` (`Neutral` default · `Positive` · `Warning`) picks the ink: `--sumi` (the unchanged default, §6a-ink), `--take-ink`, `--ouchre-ink` — the same two semantic inks the past-mark and payment mark already use, which is why they stay AA under a receded row. **Never a pill, never a fill, never a border** (canon §0/§6): a filled badge was offered and declined for now. The projection chooses the tone; the card only draws it. Today only the bookings projection sets a non-neutral tone; `EnrollmentFeedItem` and the practitioner discovery rows keep `Neutral`.

**A row's eyebrow may be row DATA, and then it must not collapse (#6845).** `FeedEyebrowPolicy` drops the eyebrow when it says the same thing on every loaded row (#5948), which is right when the eyebrow is chrome (a studio name the header already states). Where the eyebrow is the row's own subject — the bookings row's event title — a constant value is information nobody else on screen supplies: a cell holding three bookings of one class would hide which class. `IEventFeedItem.EyebrowIsRowData` (default `false`) opts a projection out; one row saying it is enough to keep the tier for the whole set.

**The calendar's source chip heads the column, above the status (#7226).** Only where the host sets `FlowCard.ShowSource` (the student's calendar Week list): a followed teacher's or studio's row carries the `CalendarSourceMark` chip («Викладач» / «Студія») as the column's FIRST item — the row's top-right corner — then status · time · the rest as above. It is the one pill-with-fill on the row, and a **named exception** to the "never a pill, never a fill" rule above. The owner asked for small chips in the top-right corner (2026-10-09, #7226: «Як вариант, можно разместить небольшие бейджи (чипы)»); **the tinted fill is this PR's proposal, not an owner ruling** — it is the «Фільтр подій» tag's own swatch at row scale, so the row and the filter that hides it share one vocabulary. **Open for the owner:** tint (as built) or a neutral chip; the second is a CSS-only change in `CalendarSourceMark.razor.css`. An `Own` row and every non-calendar cell are unchanged. Rules: [`pages/calendar` → Event sources](../../pages/calendar/spec.md).

**The day word is gone (#6862).** Split from #6845 so the two could be reverted independently: `fc-rwhen` is removed from `FlowCard` for every cell, and the day dividers took over its job (see *When* above).

## A figure as the essence (#6846)

`IEventFeedItem.EssenceIsFigure` (default `false`) marks a row whose essence line is a NUMBER, the payment/debt/credit amount of «Оплати». The card draws that line larger (`calc(var(--text-lg) * var(--k))`, still derived from `--accent`), with `font-variant-numeric: tabular-nums` so amounts in a column of rows align by digit, and it stays one non-wrapping line. The same flag removes the essence from the accent-letter candidates: **the letter names an entity, never a status or a number** (#4046), and a price is the one essence that would otherwise pass `FirstInitial`'s «letter or digit» test. A figure row's eyebrow is therefore its entity (the class title, `StudioNameIsEntityName` = `true`) and is row data (`EyebrowIsRowData`), exactly as the bookings row's is.
