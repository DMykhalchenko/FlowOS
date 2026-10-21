# LearningPathDetail — spec

| field | value |
|---|---|
| **Type** | `LearningPathDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/LearningPathDetail.razor` (new — spec-first #5241) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) · [`../../page-canon.md`](../../page-canon.md) §6 (document-with-status volume rule) |
| **Family** | [`PaymentDetail`](../PaymentDetail/spec.md) · [`DebtDetail`](../DebtDetail/spec.md) · [`RentChargeDetail`](../RentChargeDetail/spec.md) · [`HostLeaseDetail`](../HostLeaseDetail/spec.md) · **LearningPathDetail** · [`EnrollmentDetail`](../EnrollmentDetail/spec.md) |
| **Vocabulary** | FeedItem (expanded) — **learning-path** kind, `LearningPathFeedItem` |
| **Board** | `canvas/Learning.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-first, not yet implemented (#5241, epic #4900 — the domain shipped with no surface at all) |

The **expanded view of one curriculum the studio has authored** — the drill-in of a row in the «Плани навчання» cell (`pages/me/feed`, Host + Teacher facets). Unlike every other document-with-status cell folded so far (`docs/ui/pages/admin/content/spec.md`'s pages, «Види абонементів»'s plans), a curriculum's row opens a **sheet**, not the editor directly — because a curriculum carries state worth reviewing before you touch it: who is enrolled, and how far they have gotten (epic #4900's own acceptance criterion).

FOCUS = **what state this curriculum is in, and who is moving through it** — the title is the focus, the status pill the eyebrow, the step count the sub-line. The decision this sheet supports is *"is this curriculum working, and does it need attention"* — never *"let me change it"*, which is one dock key away, not this sheet's own act.

## Why this is a sheet at all (and not «Сторінки»'s straight-to-editor)

`docs/ui/pages/admin/content/spec.md`'s own law: *"The row's next-move is «open the editor» … It navigates to the editor route rather than opening a detail sheet: [it] is a create/edit surface, and page-canon §6 keeps those as forms. A sheet here would only repeat the row and offer a button to leave it."* That law holds for a page, and for «Види абонементів»'s plans, because neither carries anything to *review* beyond its own fields — editing IS the only decision. A `LearningPath` is different: it has **enrolled students** attached to it, an aggregate this sheet's own author (the `LearningPath` row) does not own and cannot show inline without becoming a second, competing "Навчання" list. This sheet exists to be that review surface, exactly the same reason `ClientDetail` exists instead of every CRM row navigating straight to an edit form.

## Why lifecycle actions live on the EDITOR, not here

**Publish / Unpublish / Archive are not dock keys on this sheet.** «Види абонементів»'s own precedent: *"Activate/withdraw lives on the edit FORM, not a dock key: a Status segmented field calls `SetMembershipPlanActiveCommand` as its own step."* A curriculum's lifecycle is authored **alongside** the content it gates — you decide to publish a path while looking at whether its steps are actually ready, not from a passerby review of who has enrolled. Putting the same three commands on two different surfaces (this sheet AND the editor) would let them drift, and — the `Publish` refusal AC below — a status change attempted from here has no step list in view to explain why it might fail.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Path` | `LearningPathFeedItem` | — | **EditorRequired.** The row (id, slug, title, status, step count); no fetch on open — everything the hero needs is already on the row, the §6b "no fetch if it's already on the loaded row" rule. |
| `TenantId` | `Guid` | — | **EditorRequired.** Scopes the enrollment-progress read below. |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key. |

No `OnResolved` — **this sheet makes no mutation of its own** (see above), so there is nothing for a caller to read back or replace the row with. Opening the editor is a **navigation**, not a callback: the dock's «Редагувати» key routes to `/admin/learning-paths/{Id}` the same way «Сторінки»'s row does, just one tap later.

## Content

- **Hero** — the path's title as the focus, the localized status word (Чернетка / Опубліковано / Архів) as the ctx eyebrow, the step count («3 кроки») as the sub-line.
- **Progress section — a READ-ONLY region with no dock action** (component-canon §6b: *"body may own a READ-ONLY region… auto-loaded for its audience when the reveal need not cost a tap"*). One row per enrolled client: name, enrollment status (Активний/Завершено/Відкликано), and a required-steps-complete fraction (`Enrollment.Progress`, filtered to `IsRequired` — the same gate `Enrollment.MarkStepComplete` itself uses to decide completion, so the studio's read and the domain's own "is this done" question never disagree). Sourced by a **new** read — `GetEnrollmentsForLearningPathQuery(TenantId, LearningPathId)` — named here because it does not exist yet; wiring it is #5242's job, not this spec's.
- **Empty enrollment state** — «Ще ніхто не записався» when the query returns nothing. Not the same message as an empty FEED (page-canon §8): this is a body region, not a required top-level state, and it renders inline rather than replacing the sheet.
- **Draft hint** — for a `Draft` path with zero steps, one line naming the reason it cannot be published yet («Додайте хоча б один крок, щоб опублікувати»), mirroring `LearningPath.Publish`'s own refusal (`learning_path.requires_step`) **as information, not as a key this sheet offers** — the actual Publish action, and the moment this hint stops applying, both live on the editor.
- **Error** — not applicable in v1: this sheet issues no command of its own, so there is no domain refusal to render here (contrast `HostLeaseDetail`'s error slot, which exists because that sheet DOES mutate).

## Dock

| State | The dock offers |
|---|---|
| any status | «Назад» + **«Редагувати»** (primary — navigates to `/admin/learning-paths/{Id}`) |

A single, status-independent row: unlike every mutating sibling in the family table above, this sheet has no transition of its own to gate a key on. The status pill still changes what the hero SAYS; it changes nothing the dock OFFERS.

## What this sheet deliberately does not offer

- **No Publish / Unpublish / Archive keys.** See *Why lifecycle actions live on the editor* above.
- **No step list, no step editing.** The ordered curriculum content is the editor's own surface (`docs/ui/pages/admin/learning-paths/spec.md`); this sheet reviews outcomes, it does not author inputs.
- **No per-enrollment action from the studio side** (e.g. force-withdrawing a student). `Enrollment.Withdraw` exists, but no command today calls it on the STUDIO's behalf against a student's own enrollment — only the enrolled client's own [`EnrollmentDetail`](../EnrollmentDetail/spec.md) withdraws it. Recorded as an open question below rather than invented silently.

## Open

- **Should a studio be able to end a student's enrollment from this side?** No command exists for it today (`Enrollment.Withdraw(now)` takes no actor argument, so nothing in the domain distinguishes "the student left" from "the studio removed them"), and the epic's own AC never asks for it. Left unaddressed rather than guessed at — raise it as its own issue if the need appears, the same discipline `HostLeaseDetail`'s own *Open* section follows.
- **The enrollment-progress read's exact shape** (percentage vs. fraction, whether withdrawn enrollments still render or are filtered out of the review list) is a wiring-time decision for #5242, not fixed here beyond "required-steps-complete over required-steps-total, the same gate the domain itself uses."

## Sheet grammar (#6726)

Follows [The sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721). The curriculum's state pill moved out of the hero's eyebrow and became **the sheet's one badge** under the hero: «Чернетка» (**wait**) · «Опубліковано» (**ok**) · «Архів» (**term**).

- The sub-line (step count) stays: it says *what this is*, not what state it is in.
- The enrolled-students list is a read-only list («Ім'я · статус — n/m»), not facts, and is unchanged.

