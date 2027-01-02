# FlowWizardShell — spec

> **#7317 (D13-W2…W4 = DEC-204, owner's answers of 2026-10-17).** The shell of the event wizard, and of the premises wizard that is «built on the wizard shell of #7317» (#7359). It owns the **header, the progress, the step title and the dock of each step** — and nothing inside a step. The page that uses it keeps its own fields, its own validation and its own save.

| field | value |
|---|---|
| **Type** | `FlowWizardShell` |
| **Source** | `src/Web/FlowOS.Web.UI/Components/Shared/FlowWizardShell.razor` — built in #7317 slice 2; its first caller is `EventWizardHost`, mounted by `CreateSlotPage` behind `Release.Scheduling.EventWizard` (default off) |
| **Canon** | [`../../pages/admin/schedule/new/spec.md`](../../pages/admin/schedule/new/spec.md) → *Wizard* (the steps and the dock sets) · [`../../component-canon.md`](../../component-canon.md) §4a-event · [`FlowDock`](../FlowDock/spec.md) Mode 3 (*contextual, morphed keys*) |
| **Vocabulary** | *(form chrome)* — sibling of [`FlowCreatePanel`](../FlowCreatePanel/spec.md), which stays the chrome of the single-screen forms |
| **Board** | `canvas/EventForm.html`, `canvas/NewSpace.html`, `canvas/DeskWizard.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | spec-done |

## What it draws

**The frame is the one every form already has** — `app.css` «FlowCreatePanel — create/edit form shell»: `flow-create-view` / `-head` / `-body` / `-form` (the 20 px sides, the centred 640 px column, the reserve under the content for the dock). The wizard draws no frame of its own; a first version that did sat a few pixels off every other form, found by looking at it at 390 px.

**Create** (a wizard of N steps, five for the event wizard):

1. the **eyebrow** — «Нове заняття · крок 3 з 5» (the consumer gives «Нове заняття»; the shell adds «· крок N з M»). Below 1024 px they are two 12/600 items — the name at the left edge, «крок N з M» at the right (boards EventForm, NewSpace; #10119) — and the step title is Cormorant 24/600; from 1024 px they join into the one uppercase line of DeskWizard;
2. the **progress** — N segments in an ordered list (`ol` labelled «Кроки»; **not** `role="progressbar"` — ARIA 1.2 makes a progressbar's children presentational, so a screen reader may hide the step buttons, #7941 review); a segment is a button — **a tap raises `OnStepRequested(step)`** (D13-W2: «тап — переход к шагу») and the page decides whether to go (it may validate first, or save the draft);
3. the **step title** in Cormorant 24 (`h1`), given by `StepTitles[step - 1]`;
4. the step body (`ChildContent`);
5. the **dock** of the step (below).

**Edit** has **no progress, no «крок N з M» and no «Чернетка»** (D13-W4): the *overview* shows the eyebrow «Зміна заняття» and the class title as the step title; a *step opened by «Змінити»* shows the eyebrow «Зміна заняття · <class title>» and the step's own title.

## API

| Parameter | Type | Default | Purpose |
|---|---|---|---|
| `Mode` | `WizardMode` (`Create` · `EditOverview` · `EditStep`) | `Create` | Decides the header and the dock set. |
| `Step` | `int` | `1` | The current step, 1-based. **The page owns it**: the shell never changes it, it raises `OnBack` / `OnNext` / `OnStepRequested` and the page moves `Step`. Ignored in `EditOverview`. |
| `StepCount` | `int` | `5` | Number of steps (progress segments). |
| `StepTitles` | `IReadOnlyList<string>` | — | One title per step. In `EditOverview` the title comes from `Title`. |
| `Eyebrow` | `string` | — | «Нове заняття» / «Зміна заняття». |
| `Title` | `string?` | `null` | The class title — the step title of the edit overview, and the second half of the eyebrow in `EditStep`. |
| `CanNext` · `CanFinish` · `CanSave` | `bool` | `true` | Whether the forward key is enabled (see *Keys*). Never makes a key disappear — a disabled key stays and reports on press (#3650, #7208). |
| `FinishLabel` | `string?` | «Створити» | The last create key: the event wizard passes «Створити заняття», or «Надіслати студії» for a foreign-studio organiser (D21-O3, W9-07); the premises wizard keeps «Створити». |
| `NextLabel` | `string?` | «Далі» | The forward key of a step that is not the last, when it must say something else: the event wizard's step 3 says **«Активувати Pro»** when the week's online quota is taken (D17-Q4, owner 2026-10-17 20:10 — the only «Активувати Pro» on the screen). The page decides when; the shell only shows it. |
| `OnCancel` · `OnBack` · `OnDraft` · `OnNext` · `OnFinish` · `OnSave` | `EventCallback` | — | The keys. A key whose callback is not given stays in the dock and does nothing when pressed. |
| `ShowDraft` | `bool` | `true` | «Чернетка» on a create step. The premises wizard passes `false`: its boards (`NewSpace` … `NewSpace5`) draw none. |
| `DeclineLabel` · `OnDecline` | `string?` · `EventCallback` | — | Set on the last create step, the row is «Назад» · `DeclineLabel` · `FinishLabel` (the main key) — no «Чернетка» (board `NewSpaceQuota`, D28-Q2: «Без оренди» · «Активувати Pro»; «Назад» on the left by D52-K1, owner 04.11 — D28-Q2 never forbade it, it was written when the way out was a link at the top of the page). The page decides when. Ignored before the last step. |
| `HasFormBefore` | `bool` | `false` | The wizard was opened from a shorter form (#14115): step 1 draws «Назад» and raises `OnBack` instead of «Скасувати» and `OnCancel`. |
| `OnStepRequested` | `EventCallback<int>` | — | A progress segment was tapped. |
| `ChildContent` | `RenderFragment` | — | The body of the current step. |

## Keys (D13-W3, D13-W4) — the dock of each state

The shell publishes them through `ShellDockState` as *contextual, morphed keys* (FlowDock Mode 3) — **no new dock mode**. They are re-published when the mode, the step, a `Can*` flag or a label changes, not on every render.

| Mode | Step | Keys (left → right; the last is the lit key; «Чернетка» only with `ShowDraft`, the default) |
|---|---|---|
| `Create` | 1 | «Скасувати» · «Чернетка» · «Далі» |
| `Create` | 2 … N−1 | «Назад» · «Чернетка» · «Далі» |
| `Create` | N | «Назад» · «Чернетка» · `FinishLabel` |
| `EditOverview` | — | «Скасувати» · «Зберегти» |
| `EditStep` | — | «Назад» · «Зберегти» |

«Чернетка» is shown only in a wizard whose board draws it; the premises wizard is without it (`ShowDraft = false`). It does not publish. «Скасувати» leaves the wizard (the page decides where); «Назад» goes one step back in `Create` and back to the overview in `EditStep`. The shell does not decide what «Далі» validates — it raises `OnNext` and the page moves `Step`.

## States

- **Disabled key** — `Can*` false: the key stays and says why on press (the consumer reports it; the shell never swallows a press silently).
- **Busy** — while a callback runs the keys are disabled so a double press does not send twice.
- **Reduced motion** — no step transition; a step change is an instant swap. Nothing animates on a persistent element.
- **Mobile** (390 px): the progress is one row of equal segments; the step title wraps rather than truncates; the dock is the shell's own FlowDock, so no second action bar is drawn in the body.

## Accessibility

the list is an `ol` (`role="list"` stated, because Safari drops the list role from an `ol` with `list-style: none`) with `aria-label` «Кроки» (the position is said by the eyebrow «крок N з M» and by `aria-current`); each segment a `button` in an `li` with `aria-label` «Крок N з M: <title>» and `aria-current="step"` on the current one; the step body is a `role="group"` labelled by the step title; the focus moves to the step title on a step change. Touch targets: a segment's **hit area ≥ 44 px** (the drawn bar is 3 px).

## Not in the shell

The fields of a step, per-step validation (D45), the draft save, the route, the organiser/Pro logic, the «Змінити» rows of the overview — all are the page's. The shell is built so that the **premises wizard (#7359)** reuses it unchanged with `StepCount = 5` and its own titles.

## Test plan

Component tests (bUnit): the dock key set per `Mode`/`Step` (every row of the table), «Чернетка» present on every create step of a wizard that shows it (`ShowDraft`), absent in edit and for `ShowDraft = false`, the decline dock, `OnStepRequested` raised by a segment tap and no step change by itself, `aria-valuenow` follows `Step`, a disabled forward key stays in the dock, the dock is released on dispose.


## «Назад» / «Скасувати» in the foot, no link at the top (#9483, owner 04.11)

The way out of a wizard is the **first key of the row, at the left**: «Назад» goes one step back, on the first step it is «Скасувати»; the secondary action («Чернетка») stands between it and the main key, which is at the right. The link «← Скасувати» at the top of the page is gone — one place to leave by. The key carries no `page-back` role any more, so the dock (phone) and the foot of a panel (≥768 px) draw it like any other key. A detail's foot is different: there the close is the ✕ of the panel's head and the drill-in «Назад» is the swipe.
