# PractitionerDetail — spec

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
| **Disciplines** | `Disciplines` | the eyebrow line (`.prd-hero-ctx`), bounded to `DisciplineSelectionLimit.Max` names + `+N` past it (FlowOS#5318) |
| **Name** | `DisplayName` | the essence line, unchanged |
| **City** | `City` | the existing location-pin line, unchanged |
| **Conducted classes** | sealed attendance occurrences | **omitted entirely when zero** — see below |
| **Years of practice** | `PracticeSinceYear` (owner-declared) | «N років практики» via `ProfileMetaFormatter.YearsOfPractice`, computed from the declared start year; **omitted below one year and when undeclared** — owner-stated, never derived (#2818, shipped) |

### Two rules that look like polish and are not

**A zero is not a fact worth stating.** «Провів 0 занять» on a teacher who has simply not taught *through this platform yet* reads as a verdict on them, and it would be shown to nearly everyone: on staging, 9 of 554 slots are in the past. So the stat is **absent** below one, exactly as `ProfileMetaFormatter` already suppresses practice-years below one. A reputation surface may omit; it may not understate.

**The count is cross-tenant, and that is deliberate.** `GetConductedClassCountQuery` partitions strictly by trust subject, never by the studio it happened in (#1753) — a practitioner's tally belongs to the person. This is the **opposite** of the Telegram Mini App's commitments read, which is tenant-scoped on purpose (#3052), and the two are not in conflict: *"what has this person taught"* is a reputation question, *"what did you book"* is a privacy one.

### Where the data comes from — and where it must not

Everything above arrives **on the feed row**, through `PractitionerDiscoveryFeedSource`. The sheet does not fetch, and therefore has no loading state — that is the family's law, shared with `SpaceDetail` and `StudentDetail`, and it is why the classes list has no spinner either.

So a new hero field is added to the **projection**, never by calling a client from the sheet. `ProfileHeroClient` assembles a near-identical set for the *own-profile* hero and is deliberately **not** reused here: reusing it would put a fetch inside a sheet the family forbids from fetching.

## Discipline eyebrow bound (FlowOS#5318)

`.prd-hero-ctx` carries no `nowrap`/`overflow`/clamp — unlike `FlowCard`'s `.fc-studio`, which already wraps its own discipline eyebrow in a single-line ellipsis and so needed no change here. A profile with ~40 disciplines (the reported case: QA Probe 4737) wrapped this line freely across eight-plus lines and pushed the practitioner's name down, exactly matching the owner's screenshot (uppercase, `--sumi-3`, 11px — small, sparse, and long). The join is now capped to `DisciplineSelectionLimit.Max` names with `+N` appended past it — display-only, since (unlike the feed row's `StudioName`) nothing searches against this string. A CSS line-clamp on `.prd-hero-ctx` was considered and deliberately deferred: the count cap already resolves the reported case, and ten long discipline names could still wrap onto more than one line — a real but smaller residual than the one reported, left as a follow-up rather than bundled into this fix.

## Years of practice — shipped (#2818, owner-declared)

Owner ruling (2026-07-20/21, #2818): it comes from an **owner-editable profile field**, never derived from platform history — a teacher with twenty years who registered last month is not a beginner. The field is `PractitionerProfile.PracticeSince` (a `PracticeSince` value object holding the start year, lower-bounded at 1900; the "not in the future" bound is enforced on `SetPracticeSince(year, now)`). The practitioner edits it in the «Основне» settings body (`ProfileBioEditBody`, alongside bio — city moved to settings' «Особисті дані» by #5602); it flows through `PractitionerProfileDto.PracticeSinceYear` → `PractitionerFeedItemDto.PracticeSinceYear` on the projection (never a client-call from the sheet), and the hero renders «N років практики» from the years since it, suppressed below one and when undeclared.

**One source, not two.** The derived form previously shipped on the OWN-profile hero: `ProfileHeroClient` set `PracticeYears` from `WholeYearsSince(profile.CreatedAtUtc)`, which understated a teacher who practised before joining (at fourteen months it said «1 рік» for someone with twenty years). That source is **replaced** here too — `ProfileHeroClient` now reads `PracticeSinceYear` — so a person shows the same practice-years on Discover and on their own profile. (The student hero's `WholeYearsSince(CreatedAtUtc)` is a different fact — «member since» — and is unchanged.)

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
the Teacher role anywhere") gates a third dock key alongside Стежити/Не стежити, offered only when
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

## Content below the hero — filling the empty sheet (#6316)

Before this, the sheet was hero-only: everything below it was either the classes list or, absent
one, «Поки без занять» over an otherwise blank pane. The hero answers "who is this, and should I
follow them?" (#2818) but a visitor who wants more — a bio, a way to reach them off-platform, where
they actually teach — found nothing, on a profile that already carries all of it
(`PractitionerProfile.Bio`/`SocialLinks`/`Gallery`/`Slug`). The public `/p/{slug}` page
(`PractitionerPublicProfilePage.razor`) already renders this exact content for an anonymous visitor;
this section is the same content, reusing its wording and visual pattern (not its fetch — the family's
"no fetch" law, below, still holds), for the signed-in student's in-feed sheet.

Order, each block absent entirely (no empty heading) when its data is: bio → disciplines (only when
the eyebrow already had to truncate, see below) → social links → where they teach → gallery. The link
to the full public profile lives in the hero instead (#6337, table below). The bounded classes list
(next section) stays last, unchanged in position.

| element | source | rule |
|---|---|---|
| **Bio** | `Bio` | a single paragraph, same copy and styling family as `pub-bio` on the public page. Absent when blank. |
| **Disciplines (full list)** | `Disciplines` | rendered **only when `Disciplines.Count > DisciplineSelectionLimit.Max`** — i.e. only when the hero's own eyebrow (`.prd-hero-ctx`) had something left to truncate. A profile whose disciplines already fit the eyebrow gains nothing from repeating them below it. |
| **Social links** | `SocialLinks` | one link-button per network, same shape as the public page's `pub-ak-social` (brand icon + localized network label, `rel="me noopener noreferrer"`, opens in a new tab). Body content, not a dock key — see *Body handoffs are not dock keys* in [the family spec](../DetailSheet/spec.md#body-handoffs-are-not-dock-keys-4805): each link navigates to a destination outside this sheet's own aggregate, the same reasoning that already lets `ClientDetail`'s quick actions live in the body. |
| **Where they teach** | roster linkage (`IStudioInstructorRepository.GetByLinkedActorIdsAsync`, DEC-032 consent) | the same data the feed ROW's own sub-line already reads (`Feed.Practitioner.NowTeachesAt`) — not a second, parallel "active collaboration" read. One **identity chip** per studio, linking to `/s/{TenantSlug}`: the studio's own logo (`Tenant.LogoRef`, a squircle `FlowAvatar` at 24px — squircle = place, component-canon §6; the name's initial when no logo is set) beside its name. Chips wrap inline, the same compact link shape as the social links above (no fill, no border, a tonal plane on hover only — §0), not one full-width bulleted row per studio (#6337). Absent when the practitioner has no linked roster entry anywhere. |
| **Gallery** | `Gallery`/`DefaultGalleryItem` | the canonical `<Gallery>` drum (component-canon §6a), read-only, opening on the default photo when one is set. Absent when empty. |
| **Link to full profile** | `Slug` | an **icon-only** link (`profile` glyph, 44px hit area, the localized «Переглянути повний профіль» as `aria-label` and `title`) at the trailing edge of the **hero**, beside the identity it expands, to `/p/{Slug}` — the same destination `EventDetail`'s teacher-name link and the studio home page already use. Not a full-sentence row at the foot of the sheet (#6337): it carries one piece of information, "there is more about this person", and the hero is where that question is asked. It is navigation, not an action, so the icon-system's "never icon-alone for actions" rule does not apply; the accessible name carries the words. Always present when the profile has a slug (every practitioner profile does). |

### Where the data comes from — extends the existing rule, does not relax it

The family's law (above, *Where the data comes from — and where it must not*) still holds: **the
sheet does not fetch.** Every field above is threaded onto `PractitionerFeedItemDto` in the feed
source that already assembles the row (`PractitionerDiscoveryFeedSource`, `FollowedPeopleFeedSource`)
— `Bio`/`SocialLinks`/`GalleryRefs`/`DefaultGalleryRef`/`Slug` read straight off the
`PractitionerProfileDto` already loaded there (no new query), each studio's name/slug/`LogoRef` off
the `Tenant` the source already loads once per distinct studio (#6337, no new query), and `Studios` from the same
`IStudioInstructorRepository.GetByLinkedActorIdsAsync` batch call the row's own sub-line already
depends on (`FollowedPeopleFeedSource`) or a new equivalent call added to Discover's own source
(which did not previously consult it at all).

## Upcoming classes — bounded, not unbounded (#6316)

`Classes` was rendered as a flat, unbounded `@foreach`: a practitioner with a daily recurring class
produced 7+ near-identical rows, pushing the identity content above out of view and the hero's own
title toward the top edge on scroll. The read itself stays unbounded (the `[from, to)` window is a
feed concern, `FeedWindowPolicy`, not this sheet's) — only the **render** is capped, the same
cap-plus-expand shape `PractitionerPublicProfilePage`'s Sessions region already established
(`SessionsInitialCap`/`_sessionsExpanded`), sized to **one** row here rather than five: the ask is
"the nearest class, plus «ще» for the rest," not a second short list.

- Renders exactly the soonest class (`Classes[0]`) when not expanded.
- A «ще N» control (`Feed.Practitioner.ShowMoreClasses`, the same counted phrasing as
  `Calendar.MoreEvents`'s "ще {0}" — a fresh key rather than reusing that one, so a future edit to the
  calendar's own overflow label cannot silently reword this unrelated sheet) reveals the rest when
  `Classes.Count > 1`.
- «Поки без занять» is unchanged for the zero-classes case.
