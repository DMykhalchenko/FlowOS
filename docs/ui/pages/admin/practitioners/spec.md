# Practitioners (`/admin/practitioners` → «Ведучі» of the settings tree) — page spec

Board: `canvas/Leaders.html`, `canvas/LeaderSheet.html`, `canvas/LeaderRemove.html` (and `canvas/Access.html` for the tree item «Доступи», not built yet) — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

> **Since #8328 (owner ruling 2026-10-22) the route is a redirect to the settings tree's «Ведучі»** (`/practitioner/instructors`), with no screen and no board of its own. Everything below describes the feed cell «Викладачі» the route used to lead to — a feed of the practitioners a studio might work with. The cell still exists (the recommendations open it, `CollaborationRecommendationRoutes`); whether it stays or is retired is the owner's call (his 21c leaves the space three cells «Оплати · Розклад · Абонементи»).

| field | value |
|---|---|
| **Route** | `/admin/practitioners` — **redirect only**, to `/practitioner/instructors` |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Admin/PractitionerBrowsePage.razor` (a redirect) |
| **Cell** | «Викладачі» (`FeedGroupPolicy.PractitionersId`), host facet — reached by the recommendations, not by this route |
| **Detail** | `PractitionerDetail` (shared with the student's Discover — component-canon §6b) |
| **Archetype** | Feed cell (relationship feed) — page-canon §6, §6c A |
| **Status** | redirect to the tree (#8328); folded earlier (#2543, epic #2473) |

## Purpose

The practitioners a studio might work with — **the studio's own Discover**. It is scoped by the **studio's** welcomed disciplines (`PlaceCharacteristics`), not by the viewer's personal ones: a host looking for a teacher is asking *"who fits my studio"*, not *"who fits me"*.

It is a **relationship feed of people**, the same nature as the student's Discover (page-canon §6c A) — **not a time axis**. A person is not an event, and a practitioner the studio has not met has no time to be placed at. Ordering is relevance (a practitioner with a class coming soonest first, then those with none, never omitted); there is no «зараз» marker and no history below.

## The two defects the fold repaired

**1. The browse offered no move.** The retired page showed matching practitioners as flat rows, each linking out to `/p/{slug}`. A host looked at exactly the people they might work with and **could do nothing about it**.

**2. The move existed and was unreachable.** `InviteCollaborationCommand` was implemented and `/practitioner/collaborations/new` rendered the invite form — with **zero inbound links anywhere in the app**. An orphan route, reachable only by typing the URL.

So the possibility existed, the intent existed, and there was no road between them.

**3. And the domain had no rule for it.** `InviteCollaborationHandler` did **not** check for an existing collaboration: a studio could invite the same practitioner endlessly, each press creating another row. The defect was invisible *precisely because the button did not exist* — nothing ever pressed it twice. The handler now refuses a duplicate (`practitioner.collaboration_already_exists`) while a **live** standing exists (Invited / Active / Paused). A **Declined / Withdrawn / Ended** collaboration is finished history: asking again after a refusal is a legitimate move, not a duplicate, and the guard must not turn a *no* into a *never*.

## Behaviour

- One row per practitioner matching the studio's welcomed disciplines, deduped: a practitioner who teaches two of them is one person, not two rows.
- The row is the person, with or without a class (#8239, owner 2026-10-28, board `ActualPractitioners`; this reverses #2696): the disciplines as the eyebrow, the name as the essence line, and the nearest class as one sub-line («сьогодні, 19:00 · Вечірня віньяса») or «Поки без занять» — **no clock** and no seat meter on a person's card (`FlowCard`; `PractitionerDiscoveryFeedSource` carries the class, `PractitionerNextClassLine` words it).
- Tap opens `PractitionerDetail` — the same sheet the student's Discover opens. Only the dock's next-move differs, which is exactly what a contextual dock is for.
- **The dock says what the domain allows.** No live standing → «Запросити». Already invited / working together / paused → the standing is **shown, disabled** («Запрошено» · «Співпрацюєте» · «На паузі»). A key that would be refused is never offered — that is the defect #2520 shipped from the other direction.
- A domain refusal is **shown in the sheet**, not swallowed (#2487/#2492).

## What the retired screen could do, and where it went

| Retired | Where it went |
|---|---|
| the row list | the drum (`FlowCard` rows, tap → `PractitionerDetail`) |
| the discipline chips | **dropped, deliberately.** They filtered the studio's *own* welcomed disciplines down to a subset — that is not a filter, it is a second declaration. The studio already said which practices it welcomes, in settings; re-asking on every visit made the declaration look provisional. |
| the link to `/p/{slug}` | the detail sheet. The public page is what an **anonymous** visitor sees; a host deciding whom to invite is not anonymous and should not be sent outside the app to decide. |
| the configure-prompt (no disciplines → "go to settings") | the cell is **empty** when the studio has declared nothing. With no declaration there is no question to answer, and returning every practitioner on the platform would be a directory, not discovery. |
| *(nothing else)* | because there **was** nothing else — see *the two defects* above. |

## A populated cell still says how to widen it (#6844)

The empty state carries a card («Поки ніхто не веде заняття з ваших дисциплін» → the studio's disciplines, #2724). A cell that is **populated but narrow** carried nothing, so a host who saw only their existing collaborators had no way to learn *why* — the filter is the studio's own welcomed disciplines, and the only way to see more people is to welcome more disciplines. A persistent `AssistRow` («Більше викладачів — додайте дисципліни студії», → `/admin/settings/disciplines`) sits above the drum whenever the cell has rows, the same shape as #2890/#6498. **The filter itself is unchanged** (#2500, no widening to "everyone"): this makes the cause visible and the way out one tap away; it does not reverse the ruling. *«Studio with no disciplines» is not a state of this cell* — such a studio is held at the disciplines hard-gate and never renders a feed.

## Required states

| State | Handling |
|---|---|
| loading | the drum's own skeleton |
| empty (no welcomed disciplines, or nobody matches) | the cell's empty state — no invented rows, no fallback to "everyone" |
| populated | rows, ordered by relevance, under the persistent «Більше викладачів» assist row (#6844) |
| invite in flight | the dock key disables while the call is in flight |
| domain refusal | shown in the sheet (`flow-inline-message-error`), the sheet stays open |

## Discrepancies / backlog

- ~~**`/practitioner/collaborations/new` is still an orphan route.**~~ **RESOLVED (#2552).** Retired as a deep-link fallback — a redirect into the cell, mirroring this route's own resolution. Correction while resolving it: this route's claimed "zero inbound links" was never quite true — `CollaborationsPage.razor` had linked to it since #2180, a link this fold's own grep review missed. That link now points straight at the cell too, so the redirect is no longer routed through internally, only reachable by an old bookmark/deep link.
