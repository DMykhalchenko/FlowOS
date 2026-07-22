# UI Normalization & Feed-First Plan — interview feedback response

Trace ID: TRC-UI-NORMALIZE-001
Status: DRAFT plan (mockup + implementation). Source: pre-launch interview (2026-06-18,
18 annotated screenshots) + Web-layer code discovery. Phase-0 decisions resolved 2026-06-18.
Feed-card spec resolved 2026-06-18/19 (mockup iterations v1→v8 + full screen).
Related:
- design-concept.md / design-concept-addendum-palette-logo.md — washi system, "flow" wordmark.
- target-audience.md (TRC-TARGET-AUDIENCE-001) — feed-first acquisition, density.
- trust-mechanism-spec.md (RES-009 feed, DEC-035 feed never trust-ranked).
- _m7-verification-report.md — feed backend built (GetStudentFeed), FlowFeed.razor exists.
- personas-human-first.md — facets (one person, roles as facets) — the "facets поплыли" issue.
- onboarding-spec.md (TRC-ONBOARDING-001) — verification gates booking; mandatory-core gate.
- Mockups: docs/ui/_mockup-phase1-normalization.html, _mockup-feed-card.html,
  _mockup-flowfeed-screen.html (washi tokens, owner-reviewed).

---

## Framing — two layers, do not mix

The 18 screenshots reduce to **two layers** of different nature:

**Layer 1 — systemic UI normalization** (one cause each, repeated across pages — NOT 18 bugs):
design tokens + shared components fixed once propagate everywhere.

**Layer 2 — structural/UX decisions** (product decisions, decided in Phase 0 below):
facets, navigation model, feed-as-entry-point, onboarding-as-settings, landing.

---

## CONFIRMED IN CODE (discovery, not assumption)

| Feedback | Code fact | Implication |
|---|---|---|
| Feed "реализован, но не виден" | `FlowFeed.razor` + `IFeedItem.cs` exist; used only in `Student/FeedPage` | Component READY; extend its use, don't build |
| Nav "вперемешку / не везде", roles | `RoleNavigationShell` already does role-specific `NavItems(ActiveFacet)`; BUT a second global `.flow-nav-island` (layout-shell) renders everywhere | Conflict between two navs — unify |
| "Прыгающие переключатели ролей" | `FacetSwitcher` renders only when `available.Count > 1`, positioned in different containers per page | Single fixed placement |
| "Логотип крошечний" | `FlowWordmark` is size-parameterized (`FlowWordmarkSize.cs`) | Pass larger size; not a rebuild |
| "Титульний шрифт інородний" | `zen-old-mincho` (serif) titles + `zen-kaku-gothic` (sans) body | Title-font decision (L1-3) |
| "Дисципліни хаотично, потрібна у-сін таксономія" | `DisciplinePicker.razor` shared; `IDisciplineTaxonomyReader` → `DisciplineTaxonomyEntry(Name, Element)` flat list | One component fix → all onboardings |
| "у-сін як UI-контент" | discipline groups labelled земля/вогонь/метал/вода as headers | Demote to color-indicator only |
| Feed projection fields | `StudentFeedSlotDto{Id,Title,StartUtc,EndUtc,TenantId,InstructorDisplayName,CapacityTotal}` | Missing: photo, address/geo, price/payment, booked-count → backend task |
| Theme tokens | washi tokens in `app.css :root` — single source | One pass fixes color/spacing globally |

---

## PHASE 0 — DECISIONS (resolved 2026-06-18, owner)

1. **Title font (L1-3): fix sizing, proportion is the real issue.** Not the typeface; normalize
   logo↔title↔body proportion. Mincho stays.
2. **Feed event types: slots are the base, role-dependent.** Booking is an indicator on the card,
   not a separate item type. Minimum collapsed; detail + buttons on expand (chevron).
3. **Assist nudges: start minimal** (empty-state only).
4. **Onboarding IS settings.** Wizard → settings tabs with mandatory-core gate.
5. **Ensō undecided; flow-lines removed 100%.**
6. **у-син = glowing color indicators only** (little LEDs), names removed from UI.

---

## FEED-CARD SPEC (resolved via mockup iterations 2026-06-18/19)

The card is the core reusable unit. Final composition, owner-approved:

### Layout — balance of masses (vertical weight rule)
- **Two blocks: left (content) and right (time + status).**
- **The LEFT side sets the card height; the RIGHT side's total height is ≤ the left and is
  vertically centred** — the resulting top/bottom padding makes the (full-height) left side read
  as "suspended." Right is subordinate to left, NOT symmetric.

### Left block (practitioner-first — the teacher IS the card)
- **Square avatar/backing ~64px** (photo of the practitioner) — the visual anchor.
- **Main text = practitioner NAME** (~22px, ≈ half the avatar height) — the event has no title of
  its own; it is identified by the teacher (RES-009 / market-thesis: students come for the person).
- **Above the name:** small secondary info — discipline · studio.
- **Below the name:** **address (clickable, links to map/geo)** + **capacity indicator** (the
  occupancy diodes moved here, next to the address — capacity is a property of place/event).
- Element **colour = the left card border (4px)** only — no duplicate discipline dot.

### Right block (light — time + status rail)
- **Relative time above** (e.g. "за 3 год." / "in 3h") — small, computed client-side.
- **Time, both numbers full size** (e.g. `10:00–12:00`, ~22–25px) — compact, not stretched in
  length; second-most-important after the name.
- **Status rail — a constant "instrument panel" of indicators, beside the time (not stacked
  above it):**
  - Always shows the **full set** of statuses; **inactive = dimmed (disabled)**, **active =
    takes colour + faint glow (diode).**
  - **Booking** indicator: on (green) / off (dim).
  - **Payment** indicator as a **single sprite with states**: **grey = chargeable-not-paid →
    green = paid**; plus free (struck coin). One glyph, state by class/sprite-position — cheap
    for Blazor Server (CSS state, no server round-trip).
  - Try small badges; icons sized to read (≥26px) — bare tiny icons without label were unclear,
    so either label OR make them clearly stateful (the sprite-state approach satisfies this).

### Expand
- **Chevron** affordance (NOT a notch/tab — tried, rejected). Expanding reveals detail + action
  buttons (Деталі / Забронювати / Сплатити / Профіль). Expansion is a CSS layer (no server
  round-trip), consistent with the "floating layer via transparency" technique below.

### Capacity & status visual language
- Occupancy = **diodes with minimal glow** (lit = taken, ring = free), `N/M` label.
- All colour indicators across the product = **emitting (LED-like), minimal glow**, never flat dots.

---

## REUSABLE COMPONENT — capsule selector (day-picker / nav-island / facet-switcher)

Owner insight (confirmed via reference Image 5): the **capsule day-picker** (horizontal row,
active item in a coloured "pill", `backdrop-filter` blur, floating) is **the same pattern as the
nav-island** at the bottom. ONE component, multiple uses:
- **Day-picker** (week strip, active day pill, dots under days = "events that day").
- **Nav-island** (role-filtered nav, active item pill).
- **Facet-switcher** (same capsule, fixed placement).

This also embodies the owner's **"floating window via transparency" technique**: visual depth and
temporal layers via CSS (`backdrop-filter`, semi-transparent `--paper-1`) rather than Blazor
server state — a way to do popovers/expansions/sheets without a server round-trip. Make the
capsule selector a base design-system component.

---

## FLOWFEED SCREEN (full flow, mockup _mockup-flowfeed-screen.html)
Top→bottom: title + **Week/Month** segmented toggle → week nav (‹ range ›) → **day-picker
capsule** (dots = days with events) → **day-grouped cards** (spec above) → **empty-day assist**
("Створити подію", minimal, Decision 3) → **nav-island**. All on washi tokens.

---

## LAYER 1 — Systemic normalization (token + component level)

### L1-1 — Form proportion & spacing (Login, Register, Onboarding, Host-wizard)
Forms vertically stretched (root: `.flow-create-form{max-width:clamp(300px,30%,420px)}` — a phone
column on desktop), uneven spacing, small font. Fix: proportional form-card max-width for web; one
spacing-rhythm token; bump web base font; logo+title proportion is the primary lever (Decision 1).
**Owner: logo placed UNDER the form on auth pages (if kept minimal).**

### L1-2 — Wordmark size
`FlowWordmark` already sized — larger default for auth/landing, proportional to card.

### L1-3 — Title proportion/sizing
Size mincho titles deliberately against the form; fix logo↔title↔body scale.

### L1-4 — у-син as glowing color-indicators ONLY
Disciplines as a **tag cloud / tree** (owner: tag clouds preferred over a node-graph for
selection), wu-xing **names removed from UI** entirely; only colour remains, as a **glowing LED
indicator**. Functional/plain-language classification may replace esoteric element names
(owner: "structure actual practice types, compress to existing colours"; taxonomy may be
actualised). Discover bare dots: hide or rework.

### L1-5 — Navigation unification
ONE nav source, role-filtered by `ActiveFacet`, on every page, fixed. Island renders role-specific
`NavItems`. `FacetSwitcher` one fixed placement. (Same capsule component as day-picker.)

### L1-6 — Theme/spacing tokens audit
Sweep `app.css :root`; web vs mobile breakpoint proportions.

---

## LAYER 2 — Structural / UX

### L2-1 — Feed as the reusable entry point
See FEED-CARD SPEC + FLOWFEED SCREEN above. Constraint (DEC-035): relationship-driven, never
trust-ranked; assists are operational nudges.

### L2-2 — Facets: stop them "поплыли"
Activate shows only not-yet-active facets; active → "go to workspace." Switching facet swaps the
WHOLE workspace; nav + switcher always reflect `ActiveFacet`.

### L2-3 — Onboarding IS settings (Decision 4)
Wizard → settings tabs; **mandatory core** gates save/activation, **optional tail** editable
anytime; first entry routes to settings, doesn't release until core filled. Per-role mandatory:
student (≥1 discipline? or none if browse-only), teacher (≥1 discipline, already enforced), host
(studio name; address optional). Removes onboarding↔profile duplication.

### L2-4 — Post-onboarding flow
Mandatory-core filled → optional avatar pass → role home WITH role nav.

### L2-5 — Landing
Remove flow-lines (100%); ensō exploration (undecided); de-lined hero + copy rewrite + wordmark
sizing. "Line is never load-bearing" — ensō stays decorative.

---

## BACKEND DEPENDENCY — extend StudentFeedSlotDto (separate task)
The approved card needs fields the projection does NOT yet have. Current:
`{Id, Title, StartUtc, EndUtc, TenantId, InstructorDisplayName, CapacityTotal}`. Add:
- `InstructorAvatarUrl` (left-block photo — practitioner-first card)
- studio **address + geo** (clickable map link)
- **price / payment status** (chargeable / paid / free — drives the payment sprite state)
- **BookedCount** (have CapacityTotal; need taken count for `N/M` + diodes)
Relative time ("за N год.") is computed client-side from StartUtc — no field needed.
This is a Scheduling-module projection change (+ its sources), guarded by hard-rules (no
cross-module refs; the Web composition root still orchestrates). Separate planning task.
NOTE: `StudentFeedItemDto` (in `StudentClient`) already carries InstructorPhotoUrl, Location,
CapacityBooked, BookingId, DisciplineElement — the gap is smaller than the table above implies.

---

## OPERATIONAL TRIAD — schedule · booking · attendance (mockups _mockup-05/06/07)

Admin/working side (teacher/studio). Mockups drawn against the **real clients** so they sit on
actual DTOs, not invented shapes:

**Code facts (verified 2026-06-19):**
- `ScheduleSlot` = `{Title, TimeRange, Capacity, Status, InstructorId?, RecurrenceGroupId?}`.
  Lifecycle: `Draft -> BookingOpen (OpenBooking) -> Cancelled (Cancel, reasonCode required)`.
  Availability is a **separate query** (confirmed count vs capacity), not stored on the slot.
- `Booking`: create by client+slot; **cancel takes a `cancellationWindow` (TimeSpan) + reasonCode**
  -> late-cancel is a distinct path (matters for trust later).
- `Attendance`: statuses **Pending / Present / NoShow**; mark Present/NoShow; Present + MembershipId
  consumes a visit. Deeper engine present but NOT surfaced in admin UI: `ActOccurrence` +
  `MutualConfirmationPresenceProof` (RES-010), `RecordStudentPresent`/`RecordTeacherPresent`,
  `SealActOccurrence`, `IssueTrustSignal` -> presence becomes a trust signal under the hood. UI just
  marks; the trust emission is deliberate downstream behaviour, not a button.

### DECISION — slot venue (owner-confirmed 2026-06-19)
Venue attachment is **obligatory** on every slot. Model:
- **default = tenant (studio) address** (from `StudioSettingsDto.StreetAddress/AddressLocality`);
- **override = own place** (park, other address — teacher-as-host running outside the studio) **or
  online**.

`ScheduleSlot` has **no venue field today** -> needs a new **`VenueRef`** (type: studio / custom /
online + address/geo). Backend dependency, bundled with the projection task below.

### DECISION — host with many studios (owner-confirmed 2026-06-19)
A host with several studios = **several tenants**, switched via `FlowSpaceSwitcher` (already in
code). A slot is always in the context of one active tenant. **No** multi-location-per-tenant model
(verified: `StudioSettingsDto` = one address per tenant). Question closed.

---

## PROFILE — core + aura + metrics + role (mockup _mockup-08)

Owner model (confirmed 2026-06-19): **one person = a shared core; the role extends it.**
- **Core** (any person): DisplayName, Slug, AvatarRef, Disciplines, Gallery — verified in
  `PractitionerProfileDto` / `PublicPractitionerProfileDto`.
- **Facet switch** (Як учитель / Як учень): one profile, role-block swaps; not two screens.
  Mockup _mockup-08 has a working switch; aura + metrics + role-block all change with the facet.
- **Role block extends core:** trust is computed **per facet** (`RoleTrustBreakdown` /
  `GetTrustByRoleQuery` — separate trust as teacher vs student, real in code); practice qualities
  are **owner/participant-only** (DEC-037, never in public API).

### Aura (design-philosophy "mastery as colour map" — first source, verified)
Aura behind the avatar = blend of discipline colours, on **two honest axes**:
- **saturation <- Довіра** (recognition);
- **glow/aura intensity <- practice** (repetitions).
Shows the *nature* of mastery, not just size. Source = practice qualities (private, DEC-037):
publicly only the overall aura shows, exact numbers hidden. Owner refinement: aura fills the
**whole core card** (radiates from under the avatar to the edges), not a centred square.
**OPEN ISSUE — DEFERRED TO IMPLEMENTATION (owner, 2026-06-19):** the aura does NOT render in the
static mockup. First diagnosed as the `color-mix(... var(--sat))`-in-stop bug and rewritten to
`rgba(...)` fixed-position stops with `--sat`→opacity — but it still does not glow in the mockup
(likely a compounding `mask` + `blur` + `opacity` interaction on this layer, not just the stop
syntax). **Decision: stop iterating on the static mockup; finish the aura on real data during
implementation** — its two axes are data-driven (saturation←Довіра, glow←practice), so it is
cheaper and more honest to realise on live values than to chase pixels in a static file. Carry-
forward notes for impl: discipline stop colours earth `182,133,47` / fire `194,96,62` /
water `63,107,143`; NEVER put `color-mix`+`var`/`calc` in a gradient stop position (renders blank);
drive intensity via opacity/blur, not the colour-mix percentage; re-check the `mask`+`blur` combo.
Mockup direction (aura fills the core card, two axes, dims for the student facet) is approved; only
the CSS realisation is deferred.

### Metrics (all-time) — backend dependency
Profile shows all-time metrics: **classes run · students all-time · trust acts · years practising.**
Only **trust acts** is real now (`TrustLedgerSummaryDto.EntryCount`). The rest need an aggregate
projection from Scheduling (completed slots), Booking/Attendance (unique clients), profile created-at
(years). Bundle into the profile-projection task. Student facet metrics mirror this (classes
attended, my-teachers count [real, from Relationships], trust acts, years learning).

### "My teachers / my students" — M7 edge IS in code (corrected 2026-06-19)
**Correction of an earlier stale flag.** The teacher/student edge **is materialised** — a full
`Relationships` module exists: `StudentTeacherEdge` / `TeacherStudentEdge` (directed edges,
`IPlatformOwned` — relationship lives between people at platform level, not inside a tenant;
source actor owns the edge; `EstablishedAt` recorded; self-edge forbidden; domain comment:
"Edge != ledger: severing never modifies trust history", RES-009/DEC-033). Queries
`GetTeachersForStudentQuery` and `GetStudentsForTeacherQuery` return actor-id lists -> hydrate
profiles from Practitioner (two-step, as `StudentClient.GetFeedAsync` does). `StudentProfileDto`
= `{DisplayName, Status, DisciplinePreferences, OnboardingSkipped}`. So my-teachers /
my-students live on **real data**, not prospective; profile "Як учень" (_mockup-08)
shows "Мої учителі" on this edge.

**DECISION — browse = the profile section, NOT a separate screen (owner, 2026-06-19).** "Мої учителі"
(and symmetrically "Мої учні" on the teacher facet) live INSIDE the profile facet, on the real
edge. No standalone full-screen browse list for MVP — it would duplicate a section that already
exists. The person-card row used there (avatar · discipline-dot · studio · EstablishedAt date ·
chevron→profile) is the shared "person-card" language; reuse it wherever people are listed (e.g. a
future teacher's "Мої учні"). Search/filter over relationships is deferred (not needed at MVP scale).

NOTE — `TeacherStudentEdge` is RICHER than `StudentTeacherEdge` (asymmetric by design, human-first):
the teacher-owned edge carries `IsTrusted` (bool) + `Open/Sever/RevokeChannel/MarkTrusted/
ClearTrusted` and raises `RelationshipChannelRevoked` separately from Sever. The student-owned edge
is light (Open/Sever only). The student "follows"; the teacher LEADS. `IsTrusted` is NOT used for
the trust model below — that earlier "my students + IsTrusted toggle" mockup was rejected (wrong
model). `IsTrusted` remains a private teacher-side flag with no consumer yet (flag: once a privilege
is attached to it, its privacy becomes de-facto observable).

---

## TRUST / LIGHT MODEL — the past-event card (mockup _mockup-11-past-feed-light)

Resolved 2026-06-19 over a long owner-driven iteration. The model went through ~8 rejected forms
(+/−/0 buttons; scales+weight; handshake slider; triple yin-yang rotating selector; per-event
feedback page) before converging on a **light / cooperation economy** with NO numbers and NO
negative signals. This is the canonical trust-interaction model. It is largely TARGET behaviour
(see code flags at the end) — current code has the substrate but not the polarity/window/light fields.

### Core metaphor — light, not score
Trust is **light**, expressed in the existing visual language (discipline colour + aura glow), not
a number or a +/−. Discipline = colour (already in system). Mastery, discipline and trust are ALL
expressed by light and colour, top to bottom (LED diodes → aura → trust). The past-event card is
**the same feed card** (reuse), just a different state — a Майбутні / Минулі (future / past) toggle
on the feed.

### Economy — 1+1+1, guaranteed 100%, trust = bonus
- Each participant contributes `1` → shared pool `3`.
- **Each participant gets their 100% back guaranteed, for participating** (base, unconditional —
  the "+1 of growth" for showing up). This base is inviolable.
- If trust was extended → a **bonus** on top of 100%. Cooperation multiplies (positive-sum).
- **No negativity, no dark/colourless signal.** "Distrust" = simply LESS brightness (light not
  added), never a punitive strike. Falling trust = natural decay over time, never another's act.
  (Owner accepted a temporary `−` as a brightness-modulating DERIVATIVE in the aura — see aura
  note — but the EVENT-CARD gesture is additive-only: give light or not.)

### How light is shown
- **On the past-event CARD:** the discipline indicator comes alive — a soft **left-to-right
  gradient fill** of the card in the discipline colour, fading to the paper background EARLY
  (~56% width) so text stays readable. **Intensity of the fill = the event's light** (full vs
  base). This is the SHARED light of the event, visible to all participants (either base 100% or
  100%+bonus). No numbers, no countable diodes (owner corrected this twice).
- **Personal bonus** goes ONLY to the recipient's **aura**, aggregated — you cannot tell WHO gave
  it (privacy preserved; aura is an aggregate, like the profile aura).
- **Right info block** (replaces an earlier orb): time · duration · participant count · presence
  confirmed · **badge "майстерність ↑"**.
- **Badge "майстерність ↑"** = the guaranteed growth for participating, shown as a discipline-
  coloured capsule (spark + up-arrow), NO number. **Trust (довіра) is NOT shown on your own card**
  — it is private on the side of whoever assesses; you never see "довіра ↑/↓" about yourself
  (keeps "each sees only their own numbers" + no negative-in-the-face). Owner decision 2026-06-19.

### Giving light — by role, in the expand section
- The card expands (chevron) to a lower "функціональщина" section with **"передати світло"
  (give light)** gestures, **by role** of the event's participants (student → teacher / host;
  teacher → students). Maps to `IssueTrustSignal(Signaller→Subject, EdgeKind=Teacher/Host/Student)`.
  Give-button has a fog-orb that fills with the discipline colour when light is given.
- Park / no-host events: host absent → light only to the teacher (roles drive which gestures exist).
- Privacy line on every card: who you gave to is not shown to others; light goes to the recipient's
  aura as an aggregate.

### Time window — deadline to assess (~24–48h)
- The trust record is NOT tied to the moment the event ends. After the event there is a window of
  **~24–48h to "give light"**; miss it → the event **freezes neutral / base** (no blame — quiet
  neutral tone, not a red reproach). This is "deadline to assess" (chosen over "window to change
  your mind"). Mirrors the existing `cancellationWindow` pattern (Booking) — window-after-event.
- Eligibility: only a real, presence-confirmed event grants the right to give light (no event → no
  gesture). Maps to `TrustEdgeEligibilityRaised`.

### Aura = base + temporary bonus (closes the loop)
The profile aura IS the "return light". Aura = **base (disciplines × repetitions, permanent)** +
**temporary bonus**. The two bonus axes (re-expressing the aura's two axes):
- **brightness ← trust-light** (the bonus from light given to you);
- **colourfulness ← event DURATION** (longer act = more saturated discipline colour).
The bonus is **temporary** — brightness/colourfulness from an event decays over time, leaving the
base +1 for participation. Teacher receives light from students; student receives light from events
(and glows for a while); a space (studio/venue) glows from the events/disciplines/teachers in it.

### Light source shape — "from fog"
Any light orb (give-buttons, indicators) = **dense core → fade → dissolve, no hard edge** — a light
source in mist, not a filled disc. Same rgba-stop technique as the card fill.

### Visualisation vs ledger — owner-flagged, criterion TBD
"Some scenarios can be written to the trust-ledger; some only visualised for participants without
being recorded." The criterion for ledger-vs-only-visualise is an OPEN owner item.

### CODE FLAGS — what is TARGET, not yet in code (verify before implementing)
1. **Polarity / light-strength on `IssueTrustSignal`** — the diagram shows
   `{Signaller, Subject, EdgeKind, Occurrence}`, NO sign/intensity field. The give-light gesture
   needs this added (or derived).
2. **Trust assessment window (24–48h)** — not in code; only `cancellationWindow` (Booking) exists
   as the analogous pattern.
3. **Light / bonus / aura aggregation** — the "100% + bonus", the per-recipient aura aggregate, and
   the brightness←trust / colourfulness←duration mapping are all target visualisation, not fields.
4. **Ledger-vs-visualise criterion** — undecided (owner open item).
5. **Participants on the card ("who attended")** — `ActOccurrence.ParticipantPart.Subject` is
   `TrustSubjectRef.Opaque` (subject obfuscated by design). "Photos of students who attended"
   conflicts with this — show only those who self-disclosed (consent) or aggregate/placeholder
   avatars. To verify.
6. **CSS gradient fix** — the discipline-colour fill/orb must use `rgba(var(--el-rgb), α)` stops at
   fixed positions, NOT `color-mix`+`calc` in stop positions (that renders blank — same root cause
   as the profile-aura bug). Proven working in _mockup-11.

### Rejected forms (do not revisit)
+/−/0 buttons (cheap like/dislike); scales + weight; handshake slider; triple yin-yang rotating
selector (owner liked the geometry but moved on); separate per-event feedback PAGE
(_mockup-10 — superseded by the in-card expand); "my students + IsTrusted toggle" list
(_mockup-09-my-students — wrong model). Intermediate iterations live as
_mockup-09-trust-through-events / -handshake / -triyin and _mockup-10-trust-feedback-page —
candidates for _archive (move when convenient).

---

## Suggested sequencing (mockup -> implementation)

**Phase 0 — decisions:** done (2026-06-18).
**Phase 1 — token/system mockup (Layer 1):** done (_mockup-design-system.html).
**Phase 2 — feed-first mockup:** done — card v11 + week screen + month (_mockup-01/02/03).
**Phase 3 — facets + onboarding-as-settings (L2-2/3/4):** done — settings with Roles tab + Тиша
(_mockup-04-settings.html); Activate folded into a settings tab, standalone archived.
**Phase 4 — landing (L2-5):** done — both variants; Claude variant approved (_mockup-00-landing.html);
declaration variant archived; ensō removed; lines 100%.
**Phase 5 — operational triad:** done — schedule+venue (_mockup-05), booking (_mockup-06),
attendance (_mockup-07). All on real clients.
**Phase 6 — profiles + trust/light:** DONE — profile core+aura+metrics+role (_mockup-08, both
facets working; aura CSS deferred to impl, see PROFILE); "Мої учителі" lives inside the profile
facet on the real Relationships edge (browse = section, not a separate screen — owner decision);
past-event feed + full TRUST/LIGHT model (_mockup-11-past-feed-light).
**Phase 7 — shop:** product list + add product.
**Phase 8 — implementation:** per-phase via Claude Code, vertical slices with tests, hard-rules.

### Backend projection task (grows — one task)
Prerequisite for live profile + feed + schedule:
- StudentFeedSlotDto fields (avatar, address+geo, price/payment, BookedCount)
- VenueRef on ScheduleSlot (studio/custom/online)
- Profile all-time metrics aggregate (classes run, unique students, years)

### Trust/light extension task (separate — TARGET behaviour, see TRUST/LIGHT flags)
- polarity / light-strength on `IssueTrustSignal`
- trust assessment window (~24–48h) — pattern off `cancellationWindow`
- light / bonus / aura aggregation (base 100% + temporary bonus; brightness←trust, colour←duration)
- ledger-vs-only-visualise criterion (owner open item)
- participants-on-card vs `TrustSubjectRef.Opaque` (consent / aggregate only)

---

## What this plan does NOT do
- Does NOT implement anything yet — mockup-first, owner review before code.
- Does NOT change domain/trust model — UI only; feed stays relationship-driven (DEC-035). The
  trust/light model above is a UI/interaction design over the EXISTING trust substrate
  (ActOccurrence + IssueTrustSignal + eligibility); the listed code flags are extensions to plan,
  not silent changes.
- Does NOT build a standalone browse screen for relationships — "Мої учителі/учні" live as profile
  sections on the real edge (owner decision 2026-06-19).
- Does NOT re-introduce kanji/wu-xing as content — glowing color-indicator only.
