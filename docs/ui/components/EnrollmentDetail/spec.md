# EnrollmentDetail — spec

| field | value |
|---|---|
| **Type** | `EnrollmentDetail` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/EnrollmentDetail.razor` (new — spec-first #5241) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — Master-detail (item-open detail) + **detail-sheet family** · §6 (feed-item row law) |
| **Family** | [`PaymentDetail`](../PaymentDetail/spec.md) · [`DebtDetail`](../DebtDetail/spec.md) · [`RentChargeDetail`](../RentChargeDetail/spec.md) · [`HostLeaseDetail`](../HostLeaseDetail/spec.md) · **EnrollmentDetail** |
| **Vocabulary** | FeedItem (expanded) — **enrollment** kind, `EnrollmentFeedItem` |
| **Board** | a plan by levels or by hours: `canvas/MyPlanLevels.html`, `canvas/MyPlanHours.html` and their `Desk*` pair — via [`board-index.md`](../../redesign/board-index.md); a plan by steps has no board yet (#13924) |
| **Status** | spec-first, not yet implemented (#5241, epic #4900 — the domain shipped with no surface at all) |

The **expanded view of one of the student's own enrollments** — the drill-in of a row in the «Навчання» cell (`pages/me/feed`, student facet). A curriculum the client is working through, its steps, and how far along they are.

FOCUS = **what you're doing, and how far you've gotten** — the learning path's title is the focus, the enrollment status the eyebrow, the required-steps fraction the sub-line. Unlike its sibling `LearningPathDetail` (the STUDIO'S review of who is enrolled), this sheet is the STUDENT'S own working surface — it is where a step actually gets marked complete, not merely reported on.

## Why this is not `LearningPathDetail` (and not a status row on the enrollment)

Same aggregate family, opposite subject and opposite next-move. `LearningPathDetail` reviews **everyone** enrolled in one curriculum and offers no domain mutation of its own; this sheet acts on **one person's own** progress through it and is where `Enrollment.MarkStepComplete`/`Enrollment.Withdraw` are actually called. §6b's family test — a different kind of next-move earns a different sheet — applies exactly as it does between `HostLeaseDetail` and `RentChargeDetail`.

## Owner-agnostic since #6306

A teacher-plan enrollment (`PlanOwner.Kind == Practitioner`) has no tenant at all (`IPlatformOwned`), so this sheet can no longer be scoped by a bare `TenantId` — it now reads `Enrollment.Summary.PlanOwner` directly (carried on the row since #6306) and passes that straight through to `GetProgressAsync`/`MarkStepCompleteAsync`/`WithdrawAsync`/`GetStepsAsync`, each of which already took a `PlanOwner` at the Application layer — only the Web client's own signature was tenant-shaped. The sheet's own behaviour (hero, step list, dock law) is unchanged for a studio-plan row; a teacher-plan row completes and withdraws through the identical code path, `PlanOwner.Practitioner(actorId)` in place of `PlanOwner.Studio(tenantId)`.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Enrollment` | `EnrollmentFeedItem` | — | **EditorRequired.** The row (id, learning path id + title, status, progress fraction, and — since #6306 — the plan's own `PlanOwner`); no fetch on open for the hero. |
| `OnStepCompleted` | `EventCallback<EnrollmentProgressView>` | no-op | Raised after a step is successfully marked complete, carrying the state **read back** from `GetEnrollmentProgressQueryHandler` (already exists — `GetEnrollmentProgressQuery`) — never inferred client-side, so a `MarkStepComplete` call that also silently completed the WHOLE enrollment (the last required step) is reflected honestly rather than left showing "Active" one tap after the domain moved to "Completed." |
| `OnResolved` | `EventCallback<EnrollmentProgressView>` | no-op | Raised after a successful **Withdraw**, carrying the same read-back type `OnStepCompleted` already uses (no separate `EnrollmentDto` exists — `IEnrollmentClient.WithdrawAsync` returns `EnrollmentProgressView`, which already carries `Status`/`CompletedAt`). The cell moves the row to the settled half of «Навчання» in place and clears the selection — the `HostLeaseDetail` shape. |
| `OnClose` | `EventCallback` | no-op | Raised by the dock's «Назад» key, and by «Готово» of a plan with no steps. |

Hosts: the cell «Навчання» of `/me/feed` on the web, `/me/plans?plan=…` in the app (#13921).

## Content

- **Hero** — the learning path's title as the focus, the localized enrollment status (Активний/Завершено/Відкликано) as the ctx eyebrow, the required-steps fraction («2/5 кроків») as the sub-line.
- **Step list** — one line-row per `PathStep`, in `Order`: title, an `IsRequired` marker (an optional step reads «необов'язковий», never a bare asterisk — page-canon §8's "no raw technical value" rule applies to a boolean exactly as it does to a GUID), and its own completion state.
  - **A pending required/optional step carries an inline INPUT, not a page-level trigger** (component-canon §6b — "body may own an input, never a trigger"; the trigger this rule protects is a state-changing ACT gated behind confirmation, which a single, low-stakes, per-item checkmark is not, the same reasoning that lets a settings row save itself inline). Tapping it calls `MarkStepComplete(stepId, now)` immediately — no confirm step, no dock round-trip — and the row flips to its complete state on success. A failure (e.g. the enrollment withdrew in another tab between load and tap: `enrollment.not_active`) renders the localized error under that ROW, not the whole sheet, and leaves the checkbox unticked.
  - **A completed step is not reversible in this UI, because it is not reversible in the domain.** `StepProgress.Complete()` has no inverse (`Enrollment.cs` — no `UncompleteStep` exists), so a completed row renders its checkmark **disabled**, not merely checked. Inventing an "undo" affordance here would offer a key the domain refuses before it is even tapped — §6b's named failure.
  - **The last required step completing transitions the WHOLE enrollment**, silently, inside `MarkStepComplete` (`Enrollment.cs`: `if (_progress.Where(p => p.IsRequired).All(p => p.IsComplete)) Transition_Complete(now)`). The hero's status pill and the dock (see below) must read the **freshly re-fetched** enrollment after that tap, not the value held from before it — this is exactly why `OnStepCompleted` carries a read-back rather than a bare success flag.
- **Completion line** — for a `Completed` enrollment: the completed date (`CompletedAt`), plain fact, no further action implied.
- **Not read** (#13921) — «Не вдалося завантажити план.» with «Спробувати ще раз» in place of the steps, never an empty list; a host that shows the failure itself (`ScreenFailure`, the app) is asked first.
- **Error** — a localized domain error under the body for a `Withdraw` refusal (`enrollment.not_active` — already withdrawn or completed), same placement and rule as every §6b sibling's error slot.

## A plan by levels or by hours (#13924, boards MyPlanLevels, MyPlanHours and their `Desk*` pair)

Such a plan has no steps, so nothing is fetched on open and nothing is marked here.

- **Hero** — the title, then «owner · kind» («… · рівні», «… · години практики»). No eyebrow, and the badge is drawn only when the plan is no longer active.
- **Progress** — the row's own words, as one labelled fact: the level's name, or «12 з 40 год».
- **Levels** — the numbered list: the passed ones «пройдено», the student's own one «ваш рівень», the later ones muted; a finished plan has every level passed. Below it: «Рівень відзначає {owner}.»
- **Hours** — one bar, and what counts: the student's hours in classes of the plan's discipline since the day they started it.
- **Dock** — «Відкликати» (the same confirmation step) and «Готово», the main key, which closes the sheet. There is no «Назад». From 768 px «Готово» is not drawn (`DockRoles.Done`): the panel's ✕ closes it.
- **The menu tile «Мій план»** says the same: the level's name over one segment per level with the student's own one half full, or the hours over one solid bar.

## Dock

| State | The dock offers |
|---|---|
| **Active** | «Назад» + **«Відкликати»** — an ordinary key (`Role = confirm-opener`) that only **opens the confirmation step** below; it no longer withdraws (#7749) |
| the confirmation step is up | «Назад» (back to the body, not a close) + **«Відкликати»** (danger, the destructive key of [`FlowConfirmStep`](../FlowConfirmStep/spec.md)) |
| a withdraw is in flight | the step's destructive key stays enabled (a disabled key drops the focus, #7752); a second press is ignored by the component |
| **Completed** or **Withdrawn** (terminal) | «Назад» only |

Marking a step complete is **never** a dock key — it is a per-row body action (see *Step list* above), because there are as many of them as there are steps, and a dock holds one act at a time.

### Why «Відкликати» needs no argument

Asked of the aggregate, not assumed: `Enrollment.Withdraw(now)` takes only the clock and refuses anything but `Active` (`enrollment.not_active`). No reason is collected because the domain records none — unlike `HostLease.End`, which requires one. If a future ruling asks students to state why they left a curriculum, that is a domain change (`Withdraw(reason, now)`) before it is a UI one; this sheet does not invent a reason field the aggregate cannot store.

## What this sheet deliberately does not offer

- **No editing the curriculum's own steps, title, or lifecycle.** That is the owner's plan sheet (board LearningPlanDetail); a student enrolled in a path has no authoring right over it.
- **No re-enrolling from a `Withdrawn` state.** `Enrollment` carries no "reactivate"; a fresh commitment is a new `Enrol()` call from wherever enrolling itself happens — a surface `docs/ui/pages/me/feed/spec.md`'s own Discrepancies section already records as not-yet-specced.
- **No un-completing a step.** See *Step list* above — the domain has no such transition, so the UI must not pretend one exists.

## Open

- **Where a step's own content is reached from.** A step may name a `ContentPageId` (`PathStep.cs`; the old `ClassTypeId` is removed, #10469); whether tapping a step's TITLE (as opposed to its completion input) navigates to that lesson page is left to wiring time (#5242) — recorded here as a real gap, not assumed away, because the epic's own AC ("a student sees their own progress") is silent on whether progress alone is the whole surface or a launchpad into the content itself.

## Sheet grammar (#6726)

Follows [The sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721). The status pill that sat inside the hero's eyebrow (`.end-pill`, 1px 8px, its own metrics) is now **the sheet's one badge**, directly under the hero — there are no fact rows to sit under — at the grammar's metrics (11px/600, 3px 9px, never filled).

- Tone: «Активний» and «Завершено» **ok**, «Відкликано» **term**. (Before: completed read as neutral grey and withdrawn as ouchre; withdrawn is over, so it takes full ink.)
- The ctx eyebrow is now the kind alone («План навчання»).
- The step list is self-saving inputs, not facts, and is unchanged.

## The withdraw is a step (#7749, D41-F6a / D41-F6b)

«Відкликати» used to call `WithdrawAsync` on the first press, guarded only by an in-flight flag. `Enrollment.Withdraw` is **terminal** — `Withdrawn` has no way back (`Enrollment` carries no reactivate, see *What this sheet deliberately does not offer*), so D41-F6b requires a **step**, not a toast, and it must not run on the first press.

The dock key replaces the body (under the same hero) with [`FlowConfirmStep`](../FlowConfirmStep/spec.md): the question «Відкликати запис на план?», the plan's title as the fact, the consequences in words, the dock «Назад» · **«Відкликати»**. No reason is asked for (`Withdraw(now)` takes none — see above), so the focus enters on «Назад», never on the destructive key.

**The consequences say only what the code does** (`WithdrawEnrollmentHandler` writes one thing, the status): the enrolment in this plan ends for good and cannot be reopened; the steps already marked stay on that record, but a later enrolment is a **new** one and starts from the beginning (`Enrol` builds fresh progress for every step); **nobody is notified** (`EnrollmentWithdrawn` has no consumer in `src`).

After success the cell settles the row and clears the selection (`OnResolved`, as before) and «Запис відкликано» is announced politely; after a refusal (`enrollment.not_active` — settled in another tab) the step stays, the error is a `role="alert"` on it and the focus stays on the destructive key. `DockKeyKind.Danger` leaves `EnrollmentDetail.razor`: it is removed from `Baselines/dock-danger-keys.txt` in the same change (one use, one file fewer than `main` had when this was written: 17 in 11 → 16 in 10).

