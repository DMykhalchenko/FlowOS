# ProfileEventRow — spec

| field | value |
|---|---|
| **Type** | `ProfileEventRow` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/ProfileEventRow.razor` (+ `.razor.css`) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6 — the **light static sibling** of `FlowFeedItem` (fc-card) · TRC-FEED-VOCAB-001 |
| **Vocabulary** | FeedItem (retrospective / list variant) |
| **Board** | `canvas/PublicProfile.html`, `canvas/DeskPublic.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | `pages/me/profile/mockup.html` · `pages/practitioner/profile/mockup.html` (ratified smith 2026-07-07, #2131/#2139) |
| **Status** | spec-done (ratified direction; smith + Zenbook blessed the split, 2026-07-07) |

The **retrospective profile-list row** — a deliberately **lighter, static** relative of [`FlowFeedItem`](../FlowFeedItem/spec.md) (`FlowCard`), for the role-scoped event lists on the **Profile** hero (§5a): a student's «Останні заняття», a teacher's «Де викладає», a host's «Заняття в студії».

**Why a separate component, not a `FlowCard` variant (smith + Zenbook, 2026-07-07).** The profile list row is a *different object* from the live feed card: it is **static** (no «зараз» focus, no perspective drum, no `Depth`), **capacity-less** and **chevron-less** (it is a record, not a next-move), and **smaller** (36px avatar vs the fc-card tuning-fork 48/56px). Forcing these into `FlowCard` would fork its one-`--accent` sizing law (§6) with conditional branches. `ProfileEventRow` instead **shares the row-law primitives** — `FlowAvatar` (aura + discipline element-tint), the washi tokens, the hairline-bottom composition — while staying a thin, purpose-built list row. It is the §6 *light sibling*, not a parallel pattern.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Focus` | `ProfileEventFocus` | `Teacher` | `Teacher` → circular avatar, **essence = the person** (teacher name). `Studio` → **squircle** avatar (`border-radius: 33%` — reads as *place, not person*), essence = the **studio** name. |
| `Element` | `string?` | — | Discipline element (`wood/fire/water/earth/metal`) driving the avatar aura tint. Absent → neutral. |
| `Initial` | `string` | `"?"` | Avatar glyph (first letter) when no photo. |
| `AvatarRef` | `string?` | — | Optional photo; else `Initial`. |
| `Context` | `string?` | — | Eyebrow above the title (`fd-ctx`) — e.g. `studio — city · discipline` (teacher-focus) or `discipline · city` (studio-focus) or `зал · discipline` (host). |
| `Title` | `string` | — *(EditorRequired)* | The essence (`fd-title`) — the focused subject's name (teacher or studio). |
| `Detail` | `string?` | — | Secondary line under the title (`fd-det`) — date/time, or the class name (studio-focus). |
| `Trailing` | `string?` | — | Right-edge text (`fd-when`) — a relative day/time. Ignored when `Completed` (see below). |
| `Completed` | `bool` | `false` | Retrospective (attended/taught) row: **grayscales** the avatar and renders a **`✓ CompletedLabel`** marker on the right edge (`fd-status`) instead of `Trailing`. |
| `Href` | `string?` | — | **Opens the class (#6364).** When set, the row renders as an `<a>` to the class's event detail (`/me/event/{SlotId}`) with a trailing chevron; absent → the original static row. |
| `CompletedLabel` | `string` | `"Відвідано"` | `Completed` only — the text after the `✓`. Callers pass the localized value (`StudentProfilePage.razor:68` → `ProfileSocial.AttendedMark`); the default is the Ukrainian fallback. |

EventCallbacks: none. A row with `Href` is a **plain link**, not a callback. Slots: none; the row is fully data-driven.

**Static → navigable (#6364, owner request 2026-09-26).** The row was static by design: "a record, not a navigation surface". In use, that made every past class a dead end. A teacher could see that a class happened but not who came, so the record could not be read. The row now opens the class's own event detail, which gained a past state (`components/EventDetail/spec.md` → *A class that has happened*). It still has no `Depth`, no capacity dots and no «зараз» focus; it gains only a link and the chevron that announces one.

## Composition & law

- **Composes** `FlowAvatar` (thin ring + discipline aura; the same identity primitive `FlowCard` uses) at **36px**, grayscaled when `Completed`. `Focus="Studio"` renders the squircle (`--sq`) form.
- **Row law (§6):** icon/avatar · body (`Context` eyebrow · `Title` essence · `Detail`) · trailing (`Trailing` / `✓ Відвідано`), a **hairline bottom border** only — no card fill, frame, or shadow. Retrospective rows sit at reduced opacity (`~.7`) — they have receded into the past.
- **No** `Depth`/perspective and **no** capacity dots: the things that make `FlowCard` a live-feed object and that this row deliberately drops. A **chevron** appears only when `Href` is set (#6364). A link must look like one, and the whole row is its ≥44px hit area.
- **Focus = the person** stays the default (§6, #2097): teacher-focus is the norm; `Focus="Studio"` is the owner-context inversion (a teacher's own «Де викладає» list, where the person is constant — the profile owner — so the *studio* becomes the varying subject).

## Per-lens usage (from the эталон)

| Profile list | `Focus` | `Completed` | Context | Title | Detail | Trailing |
|---|---|---|---|---|---|---|
| Student «Останні заняття» | `Teacher` | `true` | `studio — city · discipline` | teacher name | date · time | `✓ Відвідано` |
| Teacher «Де викладає» | `Studio` | `false` | class name | studio name | `d MMM · HH:mm · N/M присутні` | — (chevron, `Href` → `/me/event/{SlotId}`) |
| Host «Заняття в студії» | `Teacher` | `false` | `зал · class name` | teacher name | `d MMM · HH:mm · N/M присутні` | — (chevron, `Href` → `/me/event/{SlotId}`) |

## States

`default` (per lens) · `completed` (grayscale avatar + `✓ Відвідано`). Lists own their **empty** state (a message + a relevant action) and **loading** skeleton at the page level, not in this row.

## Accessibility

- `role="listitem"` inside the list's `role="list"`. A static row has nothing to tab to. An `Href` row is one `<a>` whose accessible name is the title and detail; focus-visible uses the washi focus ring, and there is no hover-only affordance, because the chevron is always drawn.
- Colour is never the only signal — the `✓` glyph accompanies «Відвідано»; the element aura is decorative. AA contrast on title/context in both themes.
- `prefers-reduced-motion` / `prefers-contrast` respected (static; deepen tone, no added lines).

## Discrepancies / backlog

- ~~**Data source pending** — the three lists need the `ProfileHero` read-model extension (**#2150**: attended-events, taught-events, host halls). Until it lands, the page ships the row + **empty states**.~~ **RESOLVED (#2150)** — the read-model landed: `ProfileHeroDto` carries `AttendedEvents` / `TaughtEvents` / `Halls` (`src/Web/FlowOS.Web/Profile/ProfileHeroDto.cs:24-28`, populated by `ProfileHeroClient`), and both pages render **live rows** (`PractitionerProfilePage.razor:66,80-89`; `StudentProfilePage.razor:56-65`), keeping the empty state only for a genuinely empty list. (canon-rot sweep #2460)
- ~~**Photo avatars still render initials — the gap is now in the call sites, not the read-model.** The read-model half landed: `ProfileEventItemDto` carries `InstructorPhotoUrl` / `StudioPhotoUrl` (`src/Web/FlowOS.Web/Profile/ProfileEventItemDto.cs:19-20`). But neither page passes `AvatarRef` to the row — both pass only `Initial` (`PractitionerProfilePage.razor:89-95`, `StudentProfilePage.razor:65-72`) — so every profile-list row is still a letter glyph. Wiring the focus-appropriate photo (`InstructorPhotoUrl` for teacher-focus, `StudioPhotoUrl` for studio-focus) into `AvatarRef` at those two call sites is all that remains. (narrowed, canon-rot sweep #2460)~~ **RESOLVED (#5483)** — a deeper gap surfaced first: the component had no `<FlowAvatar>` composition at all (a hand-rolled `<span class="per-av">` initial glyph, predating this spec's own "shares `FlowAvatar`" line), so `AvatarRef` didn't exist as a parameter to wire. `ProfileEventRow.razor` now composes `FlowAvatar` at 36px (squircle clip on the wrapper for `Focus="Studio"`, grayscale filter on `Completed`) and takes `AvatarRef`, wired at the one live call site (`PractitionerProfilePage.razor` → `RowAvatarRef`, `InstructorPhotoUrl` for teacher-focus / `StudioPhotoUrl` for studio-focus). The student profile's own list was retired separately (#2905 — «Останні заняття» moved into the feed scroll-back), so there is no second call site to wire.

- **The studio-focus row's face is the STUDIO's logo, and it took until #5699 to actually arrive.** `Focus="Studio"` has always meant "the venue is the subject" (API table above), and `PractitionerProfilePage.RowAvatarRef` has read `StudioPhotoUrl` for that branch since #5483 — against a field **no projection ever wrote**, so a teacher's own «Де викладає» rendered a monogram for a studio whose logo the public pages (`StudioClassesPage`, `PractitionerDirectoryPage`) draw from the same `Tenant.LogoRef`. Measured side by side on the dev server (#5597's own audit, recorded on #5699): the host's «Заняття в студії» showed the teacher's photo while the teacher's own list one screen away showed a letter, for the same data. `ProfileHeroClient.BuildEventsAsync` now reads `Tenant.LogoRef` out of the tenant lookup it was already doing, so the logo costs no extra query. The reverse half of the same decision: `StudioPhotoUrl` is **not** an `IEventFeedItem` member any more — that contract is `FlowCard`'s row-law, `FlowCard` is person-focus by construction (component-canon §6), and 25 implementers carried a `=> null` line asserting an affordance no card had. The studio face belongs to this row, on `ProfileEventItemDto`.

## Related

- [`FlowFeedItem`](../FlowFeedItem/spec.md) (`FlowCard`) — the live-feed sibling this row is deliberately lighter than.
- [`Profile`](../Profile/spec.md) — the hero this row's lists sit below (button row retired, #2131).
- Pages: `pages/me/profile`, `pages/practitioner/profile`.
