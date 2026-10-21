# Learning path editor (`/admin/learning-paths/…` studio · `/practitioner/learning-paths/…` teacher) — page spec

| field | value |
|---|---|
| **Route** | `/admin/learning-paths/new` (create) and `/admin/learning-paths/{Id:guid}` (edit) — a **studio** plan. **Teacher plan (DEC-146 (item 5 is DEC-154's), #6305):** `/practitioner/learning-paths/new` and `/practitioner/learning-paths/{Id:guid}`. Each pair is **one page file**, the `CreateSlotPage`/`ContentBlockEditor` shape: `Id` present or absent decides its mode. The two pairs are thin route pages over **one shared form** — see *Two owners, one form*. |
| **Page file** | Form: `src/Web/FlowOS.Web/Components/Shared/LearningPathEditor.razor`. Routes: `Components/Pages/Admin/LearningPaths/CreateLearningPathPage.razor` (studio) · `Components/Pages/Practitioner/LearningPaths/PractitionerLearningPathPage.razor` (teacher) |
| **Layout** | Studio: AdminDisciplineGateLayout · Teacher: PractitionerGateLayout |
| **Auth** | Studio: `StudioStaff` (the `/admin` folder default) · Teacher: `Practitioner` — **no studio needed** |
| **Archetype** | §4a Form — **the one real dedicated route in this whole task**; everything else #5241 specs is a feed cell or a detail sheet (page-canon §6, DoD item 3). |
| **Canon** | [`../../../component-canon.md`](../../../component-canon.md) §4a (the one form pattern) · [`../../../components/ContentBlockEditor/spec.md`](../../../components/ContentBlockEditor/spec.md) (the ordered-sub-list interaction this form reuses) |
| **Board** | `canvas/Learning.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Status** | implemented (#5244) |

## Purpose

Author and publish one `LearningPath`: its title/slug, its ordered list of `PathStep`s, and its lifecycle (Draft → Published → Archived). Reached from the «Плани навчання» feed cell's create trigger (`/admin/learning-paths/new`) and from [`LearningPathDetail`](../../../components/LearningPathDetail/spec.md)'s «Редагувати» dock key (`/admin/learning-paths/{Id}`) — never from a second, competing edit surface.

## Two owners, one form (DEC-146, #6305)

A plan belongs to a studio **or** to a teacher as a person (DEC-146 rule 1). Both are authored in **this same form** — one design, one experience (page-canon §6) — and the owner decides only four things, never the layout:

| | Studio plan | Teacher plan |
|---|---|---|
| Route | `/admin/learning-paths/…` | `/practitioner/learning-paths/…` |
| Owner | `PlanOwner.Studio(tenant)` from the signed-in account's tenant claim | `PlanOwner.Practitioner(actor)` from the signed-in account's **own** actor claim — never from the URL or a form field, so no teacher can author or open another's plan (DEC-046's actor-match rule). A teacher plan is invisible to every studio. |
| Lesson picker lists | the studio's published `ContentPage`s | the teacher's **own** published `PlatformContentPage`s («Сторінки», #5013) |
| «Назад» / «Скасувати» | `/me/feed?group=learning-paths` | `/me/feed?group=learning-paths` — the Teacher-facet plans cell that lists teacher plans there is #6270 |

**The picker's scope is enforced on the server too, not only by what the picker offers.** `AddStep` refuses a lesson outside the owner's scope with `learning_path.step_content_out_of_scope` (DEC-146 rule 3) — a stale tab, or a page id from another owner, cannot attach it. No class-type picker in either form (below); a teacher plan could not carry one anyway (`learning_path.class_type_requires_studio_owner`).

## Fields (§4a flat line-fields)

| Field | Command it feeds | Notes |
|---|---|---|
| Назва (Title) | `CreateLearningPathCommand.Title` | Required. |
| Слаг (Slug) | `CreateLearningPathCommand.Slug` | **No input of its own** (#6198) — derived from Назва on every keystroke (`LearningPathSlugs.Derive`, Cyrillic-transliterated) and sent silently; the domain additionally lower-cases and trims it (`LearningPath.Create`). Shown read-only, edit mode only, as the URL the path already publishes under — create mode shows nothing until there is a title to derive from. A punctuation-only title that derives to nothing falls back to a short random slug rather than leaving `[Required]` to block the submit with no field left to explain why. A slug collision (`learning_path.slug_taken`) surfaces as the ordinary inline domain error; the author resolves it by editing Назва, which re-derives the slug along with it. |
| Кроки (Steps) | `AddStepCommand` / `RemoveStepCommand` / `ReorderStepsCommand` | An embedded **`ContentBlockEditor`-shaped** ordered list, not a bespoke widget — see below. |

**Кроки's empty state offers a starter-preset picker, create mode only** (component-canon.md §4a's Learning-path row, "Кроки's empty state carries a starter-preset picker", #6128): 2–4 named, single-select-fire text triggers — no border/fill/pill — visible only while zero steps exist AND the path itself does not yet exist (a preset fires `CreateLearningPathCommand`, which has no meaning against an already-created path). Picking one issues `CreateLearningPathCommand` from the form's own Назва/Слаг, then one `AddStepCommand` per preset step in order with that preset's `IsRequired` flags, then proceeds exactly as an ordinary create (navigates to the new path's own edit mode). Re-selecting a preset once steps exist is **N/A by construction** — the picker is gone the moment ≥1 step exists, absent rather than disabled, matching the dock's own «Опублікувати»-absent-at-zero-steps posture. The four seed presets (static `LearningPathPreset` data, never persisted, never a domain type — `LearningPath` itself already owns "template" as a concept, `docs/architecture/domain/content-hub-blueprint.md` §B2):

| Preset | Steps (title — required?) |
|---|---|
| Привітальна серія | Знайомство (required) · Перше заняття (required) · Зворотний зв'язок (required) |
| Прогрес навичок: 3 кроки | Базовий рівень (required) · Середній рівень (required) · Просунутий рівень (required) |
| Онбординг + оцінка | Вступний матеріал (required) · Практика (required) · Підсумкова оцінка (required) · Додаткові матеріали (optional) |
| Один модуль | Модуль (required) |

**Steps reuse `ContentBlockEditor`'s own interaction pattern** (reorder up/down, remove, edit-inline), because a `PathStep` list and a content-block list are the same shape (an author-ordered set of small records) and page-canon §6/§4a's "one design, one experience" rule means a second implementation of the identical interaction is the thing to avoid, not a design choice to make fresh. Each step line-row carries: Назва (title, `FlowInput`), a lesson picker (`ContentPageId`, optional — `FlowSelect` over the **owner's** published pages: the studio's for a studio plan, the teacher's own for a teacher plan), and an Обов'язковий (`IsRequired`) toggle. **No class-type picker is rendered** — see Discrepancies: `ClassTypeId` has no backing catalogue anywhere in the codebase, so this UI cannot offer a picker over data that does not exist; every step this form creates leaves `ClassTypeId` null. **A step needs no picker filled** — `PathStep` allows both `ContentPageId`/`ClassTypeId` to be null — so the row's own validation is "has a title", nothing more; a step that names no lesson is a placeholder/checklist item, a legitimate shape the domain does not forbid.

**No step ever shows a time or a date, anywhere in this form.** `PathStep` carries none (page-canon §6, extended by #5241 — see the *Volume* bullet); a reorder-only ordinal is the whole of a step's position, and the row's own drag/chevron handles say so without a clock ever being asked to.

## Lifecycle — dock keys gated by STATUS, not a segmented field (admin/content's precedent, not «Види абонементів»'s)

`admin/content/spec.md`: *"the whole page lifecycle (Чернетка → Опубліковано → Архів …) already lived inside the editor's dock."* Three states with real transition rules (not a binary Active/Inactive `SetMembershipPlanActiveCommand` toggle) fit a status-gated **dock**, not «Види абонементів»'s single segmented field:

| Path status | The dock offers |
|---|---|
| **Draft**, zero steps | «Скасувати» (create-mode) / «Назад» (edit-mode) + **«Зберегти»** — **«Опублікувати» is absent**, not merely disabled: `LearningPath.Publish` refuses outright (`learning_path.requires_step`) before a step exists, and an absent key states that plainly instead of inviting a tap that can only fail (§6b's named failure — "a key that is offered and then refuses is worse than one that was never offered"). |
| **Draft**, ≥1 step | as above + **«Опублікувати»** (primary) |
| **Published** | «Назад» + «Зберегти» + **«Зняти з публікації»** (`Unpublish` → back to Draft) + **«Архівувати»** (danger) |
| **Archived** | «Назад» + «Зберегти» only — no un-archive: `LearningPath.cs` defines no such transition, so the form does not invent one. |
| a transition is in flight | the acting key shows "…" and disables; the others stay as-is (the `HostLeaseDetail` convention) |

**«Зберегти» never touches Status** — it is `AddStepCommand`/`RemoveStepCommand`/`ReorderStepsCommand`/a future `UpdateDetails`-shaped title/slug edit, whichever fields changed. Publish/Unpublish/Archive are their own calls, exactly as «Види абонементів»'s own Activate/withdraw is "issued as a second call rather than inventing a combined one."

**The domain places NO restriction on editing steps of a `Published` or `Archived` path**, and this form adds none of its own: `AddStep`/`RemoveStep`/`ReorderSteps` on `LearningPath.cs` check nothing about `Status`. A studio may keep improving a live curriculum's steps after publishing it — the cell asks the DOMAIN, not an assumption about what "published" ought to mean.

## Component inventory

`FlowCreatePanel` (title + "back" chrome, `ParentHref` → the «Плани навчання» cell via `/me/feed?group=learning-paths`) · `EditForm` + `DataAnnotationsValidator` · `FlowForm` / `FlowField` / `FlowInput` (Назва; Слаг is a derived, read-only display in edit mode only — no input) · a **`ContentBlockEditor`-shaped** steps sub-editor (new — reuses the pattern, not the component verbatim, since a step's own field set differs from a content block's) · `FlowSelect` (per-step lesson/class-type pickers, Обов'язковий as a checkbox or `FlowSelect`) · the status-gated dock described above, not a page-level submit button (§4a: actions live on the dock, never a full-width button).

## Required states (page-canon §8)

| State | Behaviour |
|---|---|
| ready — create mode (`/new`) | Empty Назва, no Слаг field shown yet, zero steps, Draft dock (no «Опублікувати»). |
| ready — edit mode (`/{Id}`) | Fields and steps loaded from the path (Слаг now shown, read-only); dock reflects its current Status per the table above. **No single-path GET endpoint exists yet** (`LearningPathAdminEndpoints` today lists only `GetOwnedLearningPathsQuery` — see Discrepancies) — this is a wiring gap for #5242, not a design one: the edit-mode load reads the tenant's list and finds the one row by id, or a dedicated single-get query is added, whichever #5242 finds cheaper. |
| validation failure (client) | Назва required — per-field `ValidationMessage`, submit blocked, the `admin/content/new` shape. Слаг carries the same `[Required]` on the model, but `LearningPathSlugs.Derive`'s random fallback (above) means a non-blank Назва always satisfies it — this rule is unreachable from the UI today, kept as defense in depth. |
| validation failure (server) | A step or lifecycle command refused (`learning_path.requires_step`, `learning_path.invalid_status_transition`) — inline localized error, form/steps stay exactly as filled, no navigation. |
| a lifecycle transition in flight | the acting dock key shows "…" and disables (see Lifecycle table). |
| mutation success (create) | Navigates to `/admin/learning-paths/{NewId}` — the newly created path's OWN edit mode, not back to the feed, so the author can immediately add steps without a second navigation (unlike `admin/content/new`, which returns to a list — there is no list here to return to; the feed cell is one tap away via the dock's own «Назад»). |
| mutation success (edit / lifecycle) | Stays on the same page; the dock re-renders for the new Status. |

## Discrepancies / backlog

- **`LearningPathAdminEndpoints.cs` is RETIRED (#5244), not kept.** It shipped as scaffolding (#705/#828) alongside the aggregate, before any UI existed, and at the time of this decision had zero callers — no Blazor page, no test, no external/mobile/webhook consumer, no published OpenAPI contract (FlowOS.Web publishes none). It was also functionally incomplete (list-only, no `GET /{id}` — see below). Source of truth for every LearningPaths write and read the UI needs is **`ILearningPathClient`** (`src/Web/FlowOS.Web/LearningPaths/LearningPathClient.cs`), a Web-layer scoped client resolving each Application handler from its own DI child scope (ADR-0014) — the same shape Memberships already uses with no parallel HTTP surface at all (`IMembershipAdminClient`, no `MembershipAdminEndpoints.cs`). Keeping the HTTP file alongside the client would have opened a second, easily-forgotten write path to the same aggregate — the exact invariant-drift risk this task's own DoD named, and the same debt Content Hub's `ContentAdminEndpoints.cs` already carries unaddressed (also caller-less; a separate cleanup, out of this task's scope).
- **Single-path GET resolved as a query, not a new HTTP route**: `GetLearningPathQuery`/`GetLearningPathQueryHandler` (Application layer), called by `ILearningPathClient.GetAsync`. Returns `LearningPathDetailDto` — every step's own fields (id, order, title, both picker ids, required), not just the feed's `StepCount`. Every write on `ILearningPathClient` (Create/AddStep/RemoveStep/ReorderSteps/Publish/Unpublish/Archive) returns the same DTO shape, so the editor re-renders from one consistent read after any action.
- **The class-type picker has no backing data source anywhere in the codebase and is deferred, not implemented.** `ClassTypeId` exists only as a bare `Guid?` on `PathStep`/`AddStepCommand` — no `ClassType` aggregate, module, or query exists to list one (verified: no match for `ClassType` outside the LearningPaths module, 2026-09-22). This is a materially bigger gap than this spec previously assumed ("already exists as tenant data, ... a read to wire, not a new concept") — no such tenant data exists yet. The editor's step row offers the **lesson picker only** (`ContentPageId`, wired against `IContentAdminClient.GetAllPagesAsync`, real tenant data); a class-type picker is not rendered. `ClassTypeId` stays `null` from this UI until a `ClassType` catalogue exists elsewhere in the domain — a new module/aggregate decision outside a UI task's authority, not filed as part of #5244.
- **The teacher route has no entry point of its own yet (#6305).** The editor ships reachable by URL; the Teacher-facet «Плани навчання» cell that lists a teacher's plans and carries the create trigger is #6270 (re-scoped by DEC-146), which this slice unblocks. Until it lands, the dock's «Назад» returns to a cell that does not yet list teacher plans.
- **No skeleton before the form appears in edit mode**, matching `admin/content/new`'s own recorded gap — there is nothing to fetch in create mode, and the fetch in edit mode is a single small read.
