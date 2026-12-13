# PractitionerDetail — spec

Board: `canvas/TeachDiscPublic.html`, `canvas/PublicProfile.html`, `canvas/DeskPublic.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

| field | value |
|---|---|
| **Type** | `PractitionerDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/PractitionerDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Status** | spec-done (#2621) |

## What it is

A member of the **detail-sheet family**: the drill-in of one feed-item kind (§6b — one detail per kind). It renders in `FlowMasterDetail`'s detail pane, carries its actions on the **dock**, and **never opens a sheet of its own**.

**Its behaviour is specified by the family, not restated here.** See [the family spec](../DetailSheet/spec.md) for the law (no nested sheets · actions on the dock · a destructive key is Danger, confirmed, and does not wear the dismissal's glyph · the keys are the aggregate's rules, not the retired screen's habits) and for this sheet's own row in the members table — what it opens from, which dock keys it shows, and which domain guard each key respects.

Restating it here is exactly what this spec refuses to do: eleven copies of one law drift apart at the first change to it.

## The hero — what this member renders (#2818)

The family spec governs how this sheet *behaves*. What it *shows* is its own, because Discover's rows are **people** and the question the sheet answers is **"who is this, and should I follow them?"** — not "what is this thing".

| element | source | rule |
|---|---|---|
| **Avatar** | `AvatarRef` (person, not role — #2681) | `FlowAvatar` with the aura/initials fallback. One face across the product. |
| **Name** | `DisplayName` | the essence line, unchanged |
| **City** | `City` | the existing location-pin line, directly under the name |
| **Disciplines** | `Disciplines` | **under the city** (`.prd-hero-ctx`): ONE line of plain text in one ink, what does not fit is not shown (#6891 — *Disciplines in the hero*, below) |

**The hero name is 19px serif, weight 600 (#7218, owner request 2026-10-08) — the person-focus hero of an event-context sheet, the SAME size and weight as `EventDetail`'s teacher `<h1>` and `SlotDetail`'s.** It was 26px (the `StudentDetail`/`SpaceDetail` entity-hero size), which read as out of proportion when this sheet opens from an event card straight after the 19px teacher row. **The hero is three lines: name, city, disciplines (#6891).** The «практикує N років» and «N занять» lines are gone from this sheet — owner request, 2026-10-02. Neither was withdrawn as a fact: the own-profile hero still states both (`ProfileHeroClient`, `ProfileSocial.PracticeYears` / `ProfileSocial.Classes`), and the practitioner still declares `PracticeSinceYear` in settings. They stop being shown *here* only, so the Discover sheet answers "who is this?" with a name, a place and a craft and nothing that reads as a score.

### Where the data comes from — and where it must not

Everything above arrives **on the feed row**, through `PractitionerDiscoveryFeedSource`. The sheet does not fetch, and therefore has no loading state — that is the family's law, shared with `SpaceDetail` and `StudentDetail`, and it is why the classes list has no spinner either.

So a new hero field is added to the **projection**, never by calling a client from the sheet. `ProfileHeroClient` assembles a near-identical set for the *own-profile* hero and is deliberately **not** reused here: reusing it would put a fetch inside a sheet the family forbids from fetching.

## Disciplines in the hero (#6839 one line, #6891 plain ink under the city; supersedes the #5318 count cap)

Owner request (2026-10-02, #6891), **superseding #6839's element colouring**: the disciplines lose their element colour — **plain text, one ink** — and move from above the name to **under the city**. The one-line cut and the 10px size of #6839 are unchanged.

- **One line of «·»-separated words, one word per discipline** (ruling b). Each word is a `<span class="prd-disc">`; the separator is the *leading* «·» of every word after the first.
- **Only what fits that one line is shown; nothing wraps** (ruling c). The line is a one-line-high box (`height: 1.5em; overflow: hidden`) of wrapping words: a word that does not fit wraps to a second line the box has no room for and is clipped **as a unit**. So the cut always falls **between whole disciplines, never mid-word**, and — because the separator belongs to the word that follows it — **never leaves a trailing «·»**. There is no «ще N» / «+N» marker (none was asked for). The full list is reachable on the full profile («Переглянути»).
- **The separate `prd-disciplines` paragraph is gone.** It existed only to repeat the disciplines the eyebrow had truncated; with nothing truncated-and-lost-in-place it has no reason to exist. The count cap `DisciplineSelectionLimit.Max` no longer applies to this line (the box is the bound — the #5318 wall of text, ~40 disciplines wrapping over eight lines, cannot recur: a second line is clipped).
- **Size:** 10px / 600 / `.06em` uppercase — the `pub-ak` caption step. Sits under the city line, in the identity block's own 4px rhythm.
- **Colour — one ink, `--sumi-2`.** No `data-element`, no element tokens: the element colouring is gone from this surface (#6891). The separator «·» stays `--sumi-3`. `DisciplineElements` had no other consumer once this sheet stopped reading it (checked: only `PractitionerDiscoveryFeedSource`, `FollowedPeopleFeedSource` and this sheet touched it), so the **data path is removed** — the DTO field and both feed-source assignments — rather than left carrying a value nothing reads. The avatar's aura still comes from `Element` (the face, not this line) and is untouched.
- **Data:** `PractitionerFeedItemDto.Disciplines`. The sheet still does not fetch.

## Years of practice and conducted classes — not shown here (#6891)

The sheet no longer renders either (owner request, 2026-10-02; see *The hero*). History kept because the own-profile hero still depends on it: `PractitionerProfile.PracticeSince` is owner-declared (#2818, ruling 2026-07-20/21 — a teacher with twenty years who registered last month is not a beginner), edited in the «Основне» settings body, and `ProfileHeroClient` reads `PracticeSinceYear` for «N років практики» on the person's own profile. The localized plural strings (`ProfileSocial.PracticeYears`, `ProfileSocial.Classes`) are that hero's and stay. `PractitionerFeedItemDto.ConductedClasses` / `PracticeSinceYear` are no longer read by this sheet; dropping them from the projection (and the per-page conducted-count batch behind `ConductedClasses`) is a follow-up, not made here.

## «Запросити» — the invite carries the host's own identity (#5544)

The Host-viewer's invite key passes the **viewer's own identities** to `CollaborationClient.InviteAsync`,
not just the tenant and the practitioner it names. `StudioCollaboration.Invite` resolves them and records
`InitiatedBy` (DEC-129), which is what makes the resulting invitation the practitioner's to accept or
decline and the studio's to withdraw — a distinction that did not exist while both directions of invite
(this one, and a practitioner's request from `/practitioner/find-space`, #4785) produced identical rows.
A caller who holds neither identity is now refused by the aggregate (`studio_collaboration.not_a_party`);
before this, `Invite` asked nobody who they were.

## «Зробити учнем» — the Teacher-viewer dock key (#4953)

DEC-123 point 2 names `EstablishTeacherEdgeCommand` as the teacher-initiated, named-exception
establisher for a relationship formed outside any booking (referral, an offline walk-in, a
cross-studio contact). This sheet is where it lives: `ViewerIsTeacher` (set by `FeedPage` from
`ActiveFacetState.Active == AppFacet.Teacher` — the active facet, never "does this account hold
the Teacher role anywhere") gates a third dock key alongside «В обране»/«В обраному», offered only when
the row is not the viewer's own (`TeacherStudentEdge.Open()` refuses `teacher == student`, EDGE-001
— excluded from the key rather than left to reach the refusal). `GetStudentsForTeacherHandler`
backs the idempotency read (`LoadStudentStateAsync`): already-a-student renders a disabled «Учень»
key rather than offering «Зробити учнем» again.

**Open question this sheet does NOT resolve — reach is bounded to Discover.** `PractitionerDetail`
only ever opens on a row carrying a `PractitionerProfileDto` — reached via Discover/«Викладачі»
search. DEC-123's "offline walk-in-turned-platform-student" case (a person with no practitioner
ambitions, and so no discoverable profile) has no surface here or anywhere else in the product
today; no canon describes a "search any registered platform actor" pattern to build one from, and
per the canon-check gate this spec does not invent one. #4953 ships the referral/cross-studio-contact
case (a person already discoverable through Discover) as sufficient for its own scope; a genuine
no-profile walk-in remains unreachable by hand until a follow-up names the surface for it.

## «Запросити» (was «Запросити на заняття») — the actor viewer's entry point to `RequestSessionInterestCommand` (#6292)

**With `Release.Relationships.Seek` on (D52-X63m, #12147) there is no in-body step:** the key closes the card and opens the «Запропонувати» sheet (`ProposeSessionSheet`, boards ProposeSheet / DeskProposeSheet) with this teacher in «Кому»; the request asks days and part of day, never a date. The step below describes the flag-off path.

Gap closed: `SessionInterestRequest` (#6226/#6231/#6232) had every command a caller could ever need and
no surface that called `RequestSessionInterestCommand` — the parent Feature built the aggregate, the
inbox (#6235/#6236) and the student's own-requests list (#6235/#6237), but never the one thing that
starts a request. This is that surface, and it lives here rather than as a new page because Discover's
`PractitionerDetail` is already the sheet that answers *"who is this, and what can I do about them"* —
the same reasoning that put «Зробити учнем» here rather than on a new page (#4953).

**A SECONDARY key beside «В обране», offered in the same non-studio branch** (`else if (_actor is not
null)`, spec's own dock-branching structure) **whenever the row is not the viewer's own** —
`SessionInterestRequest.Request` refuses `student == practitioner`
(`relationships.self_request_forbidden`), so self is excluded from the key rather than left to reach
the refusal, the exact `EDGE-001`/«Зробити учнем» shape this spec already follows. **Not gated on
`ViewerIsTeacher`, unlike «Зробити учнем»** — the aggregate's `StudentId`/`PractitionerId` are both bare
`PlatformActorId`s with no facet check anywhere in `RequestSessionInterestHandler`, so any actor
viewing another practitioner's row — a student or a teacher browsing Discover — may ask for a session;
narrowing the key to one facet would be inventing a restriction the domain does not have.

**The input lives in the body, the dock confirms (family law #1).** Pressing the key reveals, in place
(no second sheet), the same shape `AddEndKey`'s reason picker already uses — the key itself relabels
from «Запросити на заняття» to «Надіслати» rather than a second key appearing beside it:

- **Day + time** — two `FlowDateTimeField`s bound to one string, the exact `DateOnlyMode`/`TimeOnlyMode`
  split `CreateSlotPage`'s Дата/Початок pair already establishes, parsed through the same
  `StudioTime.TryParseWallClock` every other wall-clock input in this codebase uses (`StudioTime` is one
  configured zone for the whole app, not a per-tenant lookup — see its own header comment — so it applies
  here exactly as it does to a tenant-scoped slot, with no tenant in scope). `Min` is "now": the aggregate
  refuses a past window (`relationships.window_already_past`, INV-REL-009), and the picker states the
  same floor rather than letting every submit reach that refusal.
- **Format** (#6768, owner decision 3 on #6763) — an `OptionPicker` (the picker this sheet already uses
  for the end reason), «Індивідуальне» / «Групове», not clearable and preselected to
  `SessionInterestRequest.DefaultFormat`, between the time and the note. The request carries it and
  `SessionInterestDetail` states it back to both sides as a labelled fact; the words are
  `SessionInterestFormatter.FormatLabel`'s on all three surfaces. It never disables «Надіслати» — a value is
  always chosen.
- **Note** — a single free-text line, optional, capped at `SessionInterestRequest.MaxNoteLength` (500) —
  the aggregate's own bound (`relationships.interest_note_too_long`), not a UI-invented one.
- **Studio hint — deferred, not built here (Open, below).**

**«Надіслати» is `Primary`, not `Danger`** — sending a signal commits nothing and is fully reversible by
the student's own Withdraw (`SessionInterestDetail`, #6235), the same non-destructive judgement already
recorded for that sheet's own Відкликати key. Disabled until a day/time is chosen and it is not in the
past (mirrors `AddEndKey`'s reason-required disable). A refusal (duplicate / too many open / window
already past / self — impossible here, since self is excluded from the key itself / unavailable — a
block or a non-practitioner target, which this key's own gating already never reaches) renders in the
existing `_notice` slot, same as every other mutation on this sheet — **`relationships.
interest_request_unavailable` must read exactly the same whichever of its two causes fired** (owner
decision, #6232's own refusal-parity rule) — this sheet adds no branch that could tell them apart.

**Success gives no `OnResolved`-style callback into the feed row.** Unlike Invite/Withdraw/Pause/Resume,
sending a session-interest signal changes nothing about the `PractitionerFeedItemDto` this sheet already
rendered — the row is still the same practitioner, still followable, still the same standing — so the
sheet simply closes the in-body step and shows a transient confirmation, the same "close the step,
nothing about the item behind it changed" shape a body-handoff hand-off uses (`DetailSheet/spec.md` →
*Body handoffs are not dock keys*), not the family's usual "item leaves the drum" success shape (there is
no drum to leave — this is not a mutation of the *practitioner* row's own aggregate).

## «Порадити» — a student recommends a studio and a practitioner to each other (#6771, canon #6778)

**Mockup:** `./mockup.html` — the first one this component has; frames 1–6 are this section, frame 7 is the open question below. **Domain:** `CollaborationRecommendation` (TRC-COLLAB-RECOMMEND-001, #6775): the recommender follows BOTH the studio and the practitioner, and a recommendation is a signal only — it never creates or alters a `StudioCollaboration`. **No new component, no new sheet and no new inbox**: everything below lands in this sheet, `FlowMasterDetail`'s one-sheet law, and the existing `FlowOS` field components. If a surface seems to need a new one, stop and raise it on #6771.

### The recommender's side — an in-body step, the dock confirms

**The key's word is «Порадити», not «Рекомендувати».** Measured in the mockup at 390px: with «Назад» · «Запросити» · a third key, «Рекомендувати» truncates to «Рекоменд…» — and a dock key is a short verb (#6659). «Порадити» fits. The sheet's own words stay «Рекомендація» / «Ваші рекомендації» (headings, not keys), and the notification says «рекомендує».

**A key beside «Запросити», offered in the non-studio branch** (`else if (_actor is not null)`, the same branch as «Запросити» and «Зробити учнем») **when all four hold**:

1. **the viewer's active facet is Student** (`ActiveFacetState.Active == AppFacet.Student`, never «does this account hold the Student role somewhere» — the same gate shape as «Зробити учнем» uses for Teacher). Owner ruling, 2026-10-01: a recommendation is a student's act, so the key is **absent in every other facet**. This is a **UI gate by owner decision, not a domain rule** — `RecommendCollaborationHandler` checks no facet, only the follow edges — so the implementer must not mistake it for one and must not add a facet check to the handler;
2. the row is not the viewer's own (`CollaborationRecommendation.Recommend` refuses `recommender == practitioner`, `relationships.self_recommendation_forbidden` — excluded from the key, the same EDGE-001 shape as «Зробити учнем»);
3. the viewer **follows this practitioner** (`_isFollowing`) — the aggregate's gate, so the key is not offered where the answer is always `relationships.recommendation_unavailable`;
4. the viewer **follows at least one studio**.

Facts 3 and 4 are **viewer state, not row data**: they come from one read when the sheet opens (`ICollaborationRecommendationClient`, a fresh `IServiceScopeFactory` scope per ADR-0014 — the same kind of read as `LoadStudentStateAsync`, which is the family's allowance for a per-viewer fact the feed row cannot carry). Until it returns the key is simply absent: nothing is reserved, so nothing shifts. The studio-follow list never travels on the feed row.

Pressing the key reveals, in place (no second sheet), and relabels the SAME dock key from «Порадити» to **«Надіслати»** — the `AddEndKey`/«Запросити» shape:

| field | component | rule |
|---|---|---|
| **Direction** | `OptionPicker`, not clearable, preselected to the first value | two values: **«Студію — цьому викладачу»** (`StudioToPractitioner`: the practitioner is told) and **«Цього викладача — студії»** (`PractitionerToStudio`: the studio's hosts are told). One label states who is recommended to whom; the picker is the only place the direction is chosen. |
| **Studio** | `OptionPicker` over the viewer's followed studios | required — «Надіслати» stays disabled until one is chosen. The list is **not** filtered by existing recommendations or by an existing collaboration: filtering by a Dismissed one would make the studio vanish from the list, which discloses the dismissal (a dismissal must read as «already recommended» and nothing more); a collaboration or an invitation is not known to a student at all. The server refuses, and the refusal is a notice. |
| **Note** | `FlowLineField`, optional | capped at `CollaborationRecommendation.MaxNoteLength` (500) — the aggregate's bound, not a UI invention. |

**«Надіслати» is `Primary`, not `Danger`**: sending a signal commits nothing and is not destructive. A refusal renders in the existing `_notice` slot, as every other mutation on this sheet does, in the words `DomainErrorLocalizer` already carries:

| code | reads as |
|---|---|
| `relationships.recommendation_unavailable` | «Не вдалося надіслати рекомендацію.» — **identical whichever of its causes fired** (no follow of either side, a block by the practitioner, a pending invitation, no such target): this sheet adds no branch that could tell them apart. |
| `relationships.duplicate_recommendation` | «Ви вже рекомендували цю пару.» — for an Open row **and** for a Dismissed one. |
| `relationships.too_many_open_recommendations` | «У вас уже забагато відкритих рекомендацій для цього адресата.» |
| `relationships.already_collaborating` | «Ця студія і цей викладач уже співпрацюють.» |
| `relationships.recommendation_note_too_long` | the 500 cap — unreachable through the field's own `MaxLength`, mapped anyway. |

**Success closes the step**: the in-body step is removed, a transient «Рекомендацію надіслано.» shows in `_notice`, and the sheet's own «Ваші рекомендації» region (below) gains the new line. As with the session-interest step there is **no `OnResolved` callback into the feed row** — nothing about the `PractitionerFeedItemDto` this sheet rendered has changed.

### «Ваші рекомендації» — the recommender's own status, inline, read-only

A body region directly under the hero (after the relationship region where there is one), **absent entirely when the viewer has sent none about this practitioner** — the family's «a READ-ONLY region the dock has no action for» allowance. One line-row per recommendation: the recommended party, the direction, and one status word. No feed cell: a feed cell would be a new row kind, and the recipient has no list either — notification only.

**The recommender is never told «dismissed».** The domain keeps `Dismissed` as the permanent per-recommender block, and the duplicate refusal already answers a blocked retry identically to an open one — a status word that said «Відхилено» would undo that. So the Web client maps the domain status to **what the recommender may know**, deriving the lapse from age so the three can never be told apart:

| domain status | age | the recommender sees |
|---|---|---|
| Open **or Dismissed** | before `ExpiresAtUtc` (7 days) | «Надіслано \<date\>» |
| Open **or Dismissed** (Dismissed never leaves that state) | past `ExpiresAtUtc` | «Термін минув» |
| Expired | — | «Термін минув» |
| Superseded | — | «Тепер співпрацюють» |

(The mapping happens in the Web client, inside the Blazor Server process; the browser never receives the raw status.)

### The recipient's side — notification only, the link lands on an existing surface

There is **no inbox**. The recipient is told by notification (#6777) and the link lands on a surface that already exists:

- **Direction B — the studio is told** («Цього викладача — студії»): the link opens **this sheet as the studio (Host) viewer**, where the invite key «Запросити» already is (#5544). When the recommendation is still **Open** and addressed to that studio, a read-only region appears directly under the hero — **«Рекомендація»**: the recommender's name (resolved at render time from their `PlatformActorId`, never a snapshot), their note as a quote, «Надіслано \<date\>». The dock gains **«Відхилити»** (secondary, not `Danger`: dismissing deletes nothing, takes no confirmation; any host of the studio may press it and it applies to the studio as a whole). No standing yet → the host's key is the existing «Запросити»; **acting on it needs no change here**, and the recommendation closes by itself when the collaboration appears (`Superseded`, #6776).
- **Direction A — the practitioner is told** («Студію — цьому викладачу»): the link opens the practitioner's existing request-a-studio flow, which is **specified on its own page** — [`find-space`](../../pages/practitioner/find-space/spec.md) → *«Рекомендована студія»*.

Both recipient surfaces **degrade to the plain surface**, with no region and no «Відхилити», when the recommendation is not Open or is not addressed to the viewer (a stale link, someone else's link): the page does not say why — a recommendation that lapsed, was dismissed or was superseded is not the recipient's concern, and a guessed id must reveal nothing (`relationships.recommendation_not_found` covers both a missing id and a foreign one).

### Dock — what each viewer sees

| viewer | idle | step open |
|---|---|---|
| Student facet, follows the practitioner and ≥1 studio | «Назад» · «Запросити» · **«Порадити»** | «Назад» · **«Надіслати»** |
| Student facet, not following the practitioner or no studio | «Назад» · «Запросити» | — |
| Teacher facet (or any other non-Student facet) | «Назад» · «Запросити» · «Зробити учнем» — **no «Порадити»**, so the dock never reaches four keys | — |
| studio host, a recommendation Open for this studio | the host's status-gated keys · **«Відхилити»** | — |

### What this section is NOT adding

A `RecommendSheet`, a recommendation inbox or feed cell, a counter or badge on the row, a «Відхилено» status, a confirmation dialog on «Відхилити», a second place to choose the direction, a search for any studio (only studios the viewer follows are offered), and any change to `InviteCollaborationHandler`'s own rules.

## Open (recommendations, #6771)

- ~~**The dock reaches four keys for a teacher viewer.**~~ **Resolved (owner, 2026-10-01):** «Порадити» is offered to the **Student facet only**, so the teacher's dock keeps its three keys (mockup frame 7 shows it). Recorded as a UI gate, not a domain rule — see the key's first condition.
- ~~**Which glyph each new key takes.**~~ **Resolved (#6779):** «Порадити» takes `share` — the closest word in `FlowIcon`'s closed registry for passing a suggestion on, and not `add`, which «Запросити» beside it already wears (two adjacent keys with one glyph read as one action). «Надіслати» takes `check`, the confirm glyph «Запросити» → «Надіслати» already uses (family law #5).
- ~~**The deep link that opens this sheet as the studio viewer.**~~ **Resolved (#6780):** `/me/feed?group=practitioners&item=<practitioner actor id>&recommendation=<id>`. `?group=` also switches a Host to the studio facet, `?item=` is the feed's existing one-row deep link (extended to «Практики», whose row id is the practitioner's actor id), and `recommendation` is read only when that link opened this sheet. **Limit, shared with every `?item=` link:** «Практики» lists practitioners matching the studio's welcomed disciplines, so a recommended practitioner outside them is not a row and the link opens the plain feed — the recommendation is then simply not shown; carrying it past the discipline filter is a feed-source change, not made here.

## Open

- **Studio hint is not offered by this entry point yet.** `RequestSessionInterestCommand.StudioHint` is
  optional and this key always sends `null`. Populating it means picking one of the student's own known
  studios (followed studios? a studio the two share no relationship to yet?) and no canon or precedent
  names which set that should be — inventing one here would be exactly the guess the canon-check gate
  exists to stop. A follow-up names the source before wiring the field.
- **Which glyph the key takes.** Family law #5 (`FlowIcon`'s closed registry) means the icon must already
  exist in `FlowIcon.razor`'s `@switch` — left to the implementer to resolve against the live registry
  rather than guessed here (the same open item `SessionInterestDetail/spec.md` records for its own
  Acknowledge key).

## Relationship — the studio's own standing, on the row and in the body (#6420)

Before this, a studio's standing with a practitioner surfaced only as a **disabled** dock key
(«Запрошено»/«Співпрацюєте»/«Призупинено», `Feed.Practitioner.Standing.<Status>`) — the single fact a
host scans the «Викладачі» cell for was reachable only by opening the sheet, and even then offered no
next-move. Two changes, one fact:

**On the row**, `CollaborationStatus` (already threaded onto `PractitionerFeedItemDto`, #2543) now
renders in the row's existing status-axis slot — `IEventFeedItem.StatusSuffix` (component-canon,
`FlowCard`'s `fc-status-label`, #6108) — never a new text line. Resolved upstream in
`PractitionerDiscoveryFeedSource`, per that slot's own law ("a projection that owns this slot resolves
the localized word upstream... never here"), from the same `Feed.Practitioner.Standing.<Status>` keys
the dock already uses. Absent (no marker shown) when the practitioner carries no collaboration record at
all. **Student Discover never populates `CollaborationStatus`** (`PractitionerDiscoveryFeedSource`
only reads standing `if (studioTenantId is { } tenant)`) — this is existing behaviour, restated so a
later change does not accidentally cross that line.

**In the body**, a read-only relationship region — the family's "body may own a READ-ONLY detail, a
region the dock has no action for" allowance (`DetailSheet/spec.md`) — renders directly below the
hero, before the bio (#6316's own content order continues below it), and **only for the studio
viewer with a non-null `CollaborationStatus`**:

| element | source | rule |
|---|---|---|
| **Standing** | `CollaborationStatus` | the same localized word as the row's own marker — one fact, not two vocabularies |
| **Since** | `InvitedAt` | «Запрошено \<date\>», honestly labeled as the invite date regardless of current status — the aggregate carries no `ActivatedAt`/`PausedAt`/`EndedAt` (see Open question below), so nothing later can be claimed |
| **Classes at this studio (upcoming)** | `Classes`, filtered to `studioTenantId` for this region only | the sheet's existing `Classes` list (below) is NOT scoped to the viewing studio — it is the practitioner's classes across every studio matching the discovery discipline filter. This region reads a studio-scoped subset, kept separate from the unscoped list rendered lower on the sheet |

Dock keys live on the contextual dock per the family's law (never in this region) — see
[`DetailSheet/spec.md`](../DetailSheet/spec.md) → the members table's `PractitionerDetail` row for the
full `CollaborationStatus` → key mapping, each verified against `StudioCollaboration`'s own guards.

**Завершити follows `BookingDetail`'s in-body reason shape, not a native `<dialog>`.** Pressing
«Завершити» (Danger) reveals a reason picker over `StudioCollaborationEndReasons.All`'s codes in this
same region (shared vocabulary with the «Викладачі» roster page's own End flow, `InstructorsPage`) and
relabels the SAME dock key to the family's confirm shape (Danger, disabled until a reason is chosen) —
never a second sheet, per law 1.

**Open question, not resolved by this spec:** `StudioCollaboration` records only `InvitedAt` — there is
no `ActivatedAt`/`PausedAt`/`EndedAt`. "Since when Active/Paused" cannot be stated precisely without a
follow-up to add per-transition timestamps to the aggregate; this spec renders the one honest fact
available (`InvitedAt`) rather than approximating one that does not exist.

**Open question, not resolved by this spec:** whether a practitioner-initiated request (`InitiatedBy ==
Practitioner`, #4785) surfacing in this same discovery list should also offer Прийняти/Відхилити here,
or stay exclusive to the dedicated «Запити»/`CollaborationRequestDetail` surface (DEC-129). This spec
assumes the latter (no duplicate action surface) pending an owner ruling.

**Naming note:** this section and the issue that requested it (#6420) refer to the host's discovery
cell by its internal/code name, «Практики» (`PractitionerDiscoveryFeedSource`, #2543 comments). The
actual on-screen, localized label is **«Викладачі»** (`FeedGroupPolicy.PractitionersId` →
`Feed.GroupPractitioners`) — this spec and the family table above use the correct on-screen name.
Whether «Практики» should be restored as the visible label, or the code comments are simply stale, is
an open question for the owner; it does not change anything in this section.

## Content below the hero — filling the empty sheet (#6316)

Before this, the sheet was hero-only: everything below it was either the classes list or, absent
one, «Поки без занять» over an otherwise blank pane. The hero answers "who is this, and should I
follow them?" (#2818) but a visitor who wants more — a bio, a way to reach them off-platform, where
they actually teach — found nothing, on a profile that already carries all of it
(`PractitionerProfile.Bio`/`SocialLinks`/`Gallery`/`Slug`). The public `/p/{slug}` page
(`PractitionerPublicProfilePage.razor`) already renders this exact content for an anonymous visitor;
this section is the same content, reusing its wording and visual pattern (not its fetch — the family's
"no fetch" law, below, still holds), for the signed-in student's in-feed sheet.

Order, **every block divided from the next** (#6891 — *Dividers*, below): hero → **practice block** (the bio, or its placeholder) → **key group** («Переглянути» · «В обране», #6839 — *The key group*, below) → «Студії» (where they teach). Keys and «Студії» are absent entirely (no empty heading) when their data is; the practice block is not — see below. **#6839 removed three blocks from this sheet**: the full-discipline paragraph (the hero's one line replaces it), the social links and the gallery — all three stay on the public `/p/{slug}` page, which has its own page and is untouched. The bounded classes list (next section) stays last, unchanged in position.

| element | source | rule |
|---|---|---|
| **Practice block** | `Bio` | a single paragraph, same copy and styling family as `pub-bio` on the public page. **Never dropped (#6891):** when `Bio` is blank the block shows a placeholder line in the quiet ink (`--sumi-3`), so the divider rhythm does not change with the data and a visitor sees that the description is *missing*, not that the sheet is broken. Placeholder copy — uk **«Опис практики ще не додано»**, en **«No practice description yet»** (`Feed.Practitioner.BioPlaceholder`); it states a fact and does not apologise (the same posture as `Feed.Practitioner.NoClasses`). |
| **Where they teach** («Веде заняття», #7218 — was «Простори», which names rooms; the key is `Feed.Practitioner.TeachesAt`, no longer the public page's shared `PractitionerPublic.ActionStudios`) | roster linkage (`IStudioInstructorRepository.GetByLinkedActorIdsAsync`, DEC-032 consent) | the same data the feed ROW's own sub-line already reads (`Feed.Practitioner.NowTeachesAt`) — not a second, parallel "active collaboration" read. One **identity chip** per studio, linking to `/s/{TenantSlug}`: the studio's own logo (`Tenant.LogoRef`, a squircle `FlowAvatar` at 24px — squircle = place, component-canon §6; the name's initial when no logo is set) beside its name. Chips wrap inline, the same compact link shape as the social links above (no fill, no border, a tonal plane on hover only — §0), not one full-width bulleted row per studio (#6337). Absent when the practitioner has no linked roster entry anywhere — except a studio-less teacher with an upcoming class, who gets one static «Самостійно» chip (#7221, *Resolved — what «Веде заняття» shows…* below). |
| **Link to full profile** | `Slug` | **Moved by #6839 into the key group** (*The key group*, below) — it is no longer in the hero. Its words stay #6420's: visible «Переглянути» (`Feed.Practitioner.ViewProfile`), never icon-only; to `/p/{Slug}`; present whenever the profile has a slug. History: #6337 icon-only → #6420 visible words → #6659 small text link on the hero's meta line → #6839 a key of the group. Applies identically on the anonymous `/p/{slug}` context (`PractitionerPublicProfilePage`), which keeps its own plate. |

### Where the data comes from — extends the existing rule, does not relax it

The family's law (above, *Where the data comes from — and where it must not*) still holds: **the
sheet does not fetch.** Every field above is threaded onto `PractitionerFeedItemDto` in the feed
source that already assembles the row (`PractitionerDiscoveryFeedSource`, `FollowedPeopleFeedSource`)
— `Bio`/`Slug` (and, still on the row but no longer drawn here since #6839, `SocialLinks`/`GalleryRefs`/`DefaultGalleryRef`) read straight off the
`PractitionerProfileDto` already loaded there (no new query), each studio's name/slug/`LogoRef` off
the `Tenant` the source already loads once per distinct studio (#6337, no new query), and `Studios` from the same
`IStudioInstructorRepository.GetByLinkedActorIdsAsync` batch call the row's own sub-line already
depends on (`FollowedPeopleFeedSource`) or a new equivalent call added to Discover's own source
(which did not previously consult it at all).

## Upcoming classes — the nearest one only (#7218, supersedes #6316)

Owner ruling 2026-10-08: the sheet shows **the nearest class and nothing else**, under its own caption **«Найближче заняття»** (`Feed.Practitioner.NextClass`) — the same small-uppercase section label as the «Веде заняття» caption above it (`.prd-studios-heading`). The «ще N» control and the multi-class list are gone: the full schedule is on the practitioner's page and in the calendar. #6316 had capped the render to one row plus an expander; the expander (and the render of more than one row) is removed. The read stays soonest-first; only `Classes[0]` is drawn.

- With no upcoming class the caption stays and «Поки без занять» (`Feed.Practitioner.NoClasses`) sits under it.
- The studio **relationship** region's own studio-scoped class list (the host's view, `StudioClasses`) is a different list and keeps its cap-plus-«ще N» (`Feed.Practitioner.ShowMoreClasses`) — not part of this ruling.

## Compact identity block (#6659)

The hero is a **single non-wrapping row**: avatar, then `.prd-hero-id` (`flex: 1 1 0`, `min-width: 0`). The block used to have `flex: 1 1 auto` inside a `flex-wrap: wrap` row, so a long uppercase discipline eyebrow made its intrinsic width exceed the remaining space and the whole block — discipline, name, city, «1 заняття» — dropped **below the photo**. With a zero basis the block takes whatever width the avatar leaves and its own lines wrap *inside* it; the name wraps, the eyebrow wraps, nothing goes under the image at 390px.

The dock key formerly labelled «Запросити на заняття» (`Feed.Practitioner.RequestSession`) is now **«Запросити»** (en «Invite»): the body step already says what is requested, and a dock key is a short verb. Behaviour of the key (the in-body day/time/note step, «Надіслати») is unchanged. The studio-host invite key is a different key on a different viewer.

**«В обране» leaves the dock (owner ruling, #6659) — and, since #6839, the hero too: it is a key of *The key group*, below the bio. What follows in this paragraph is the #6659 reasoning, kept for the dock half.** The follow toggle was a **small inline button on the hero's meta line**, right after «Переглянути» — same 13px / 600, take-ink, 44px `::after` hit area; once following it reads «Відписатися»'s word in `--sumi-2` with a minus (`remove`, #6887) and `aria-pressed="true"`. Shown to the non-studio viewer only (same branch that used to add the dock key). The dock keeps «Назад», «Запросити» and, for a teacher, «Зробити учнем». **This is a deliberate, named exception to the family's "actions on the dock" law** (DetailSheet/spec.md): following is a light, reversible toggle on the person, not a next move, and the dock was too crowded with three keys. The family spec's row for this sheet is updated accordingly.

## Sheet grammar (#6726)

**`PractitionerDetail` is out of scope for [The sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721) — decided, not omitted.** The grammar is for *record sheets* (one record, its state, its facts). This is a public-profile sheet: a person's identity, offerings and relationship actions, with no single record state to put in a badge and no fact rows to caption. If its relationship state («Ви навчаєтесь у …», «Запит надіслано») is ever wanted as a badge, that is a fresh design decision for this sheet, not a borrow.

## The key group — «Сторінка», social networks, the heart (#7218, supersedes #6839)

Owner ruling 2026-10-08: ONE group of keys below the bio, in this order — **«Переглянути»** (the profile page; `Slug` present) · **the practitioner's social networks** (`PractitionerFeedItemDto.SocialLinks`, one key per network, glyph over caption, opens in a new tab with `rel="me"`) · **the heart** (D46-N3: never the bell, #7656; follow / stop following; the non-studio viewer's key, `!IsStudio && _actor is not null`, icon `heart` (was `bell` until #7656) — #7218 item 7, one subscription icon everywhere). This reverses #6839, which had moved the social row out and left two keys on their own plate.

- **N keys on a `FlowPlate` with `data-key-row`**, the pub-ak language (glyph over caption, equal width, a hairline between), max 420px, centred. The shared key-row script folds the keys that do not fit behind a «…» toggle (`FlowKeyRowToggle`, [`FlowKeyRow`](../FlowKeyRow/spec.md)); the **heart is `data-key-pinned`**, so it never folds. The toggle sits between the networks and the heart.
- **No socials:** page + heart (the two-key plate of #6839, unchanged). **A single key** (no slug, no networks, or a studio viewer with no networks) is §3's solo action, never a plate of one.
- **Gating unchanged.** «Переглянути» needs a `Slug`; the heart is withheld from a studio viewer; networks are the practitioner's public ones and show for every viewer.
- Heading history (#6839's own text, superseded): the two keys «Переглянути» · «В обране» on a 300px plate.

## Dividers — every block is divided from the next (#6891)

Owner request (2026-10-02). The blocks below the hero read as one run of text and keys; each is now separated from the next by a rule, **in this order**: hero → *(rule)* → practice block → *(rule)* → key group → *(rule)* → «Студії».

- **No new rule.** The vocabulary is the sheet's own: the hero already ends in a fading hairline (`linear-gradient(90deg, var(--line-1) 0 70%, transparent)`), so *that* is the first rule — after the hero, before the practice block — and the two inner rules are the same hairline, drawn as `.prd-divider` (`aria-hidden`, 1px, same gradient). One rule, three places; not a second line style.
- **A rule sits only between two blocks that both exist.** The practice block always exists (placeholder above), so the rule before the key group and the rule before «Студії» are each drawn exactly when their following block is — never a rule at the end of the run and never two in a row. The conditional regions that sit between hero and practice block (a recipient recommendation, an in-body step, the studio's relationship, «Ваші рекомендації») keep their place and are not themselves bounded by rules; they are state, not a fixed block of the sheet.
- **Spacing:** the shell's 16px gap above and below the rule — the same rhythm the hero's rule already has, so the three read as equal.

## Resolved — social-network buttons beside the keys (#6891 → #7218)

The open question is answered by the owner (2026-10-08): the networks return, inside the key group above, together with «Переглянути» and the heart.

## Resolved — what «Веде заняття» shows for a teacher who organises on their own (#7221)

Owner ruling 2026-10-09 («consistent and clear»): a practitioner with **no studio but at least one upcoming class** gets the block with **one static chip, «Самостійно»** (`Feed.Practitioner.TeachesSolo`) — the same chip shape as a studio chip, minus the logo and the link (it names a way of teaching, not a place with a page), so no hover plane. A practitioner with neither a studio nor an upcoming class still gets no block (no empty heading). A studio-less teacher who also teaches at a studio shows only the studio chips: the chip is the *absence* of a studio, not a second fact.

Option (a) of #7218 — the places of their events as «city · Онлайн» chips — was not taken: `PractitionerClassDto` carries no place (a studio-less class is named «Без студії»), and online venues (#6978) are not merged, so it would need a new read for a fact the sheet's hero already states (the city). Revisit with #6978.
