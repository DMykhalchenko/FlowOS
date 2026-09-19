# Learning path editor (`/admin/learning-paths/new`, `/admin/learning-paths/{Id:guid}`) — page spec

| field | value |
|---|---|
| **Route** | `/admin/learning-paths/new` (create) and `/admin/learning-paths/{Id:guid}` (edit) — **the same page file**, the `CreateSlotPage`/`ContentBlockEditor` shape: one form, `Id` present or absent decides its mode. |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/LearningPaths/CreateLearningPathPage.razor` — not yet created (#5241) |
| **Layout** | AdminDisciplineGateLayout |
| **Auth** | gate / auth |
| **Archetype** | §4a Form — **the one real dedicated route in this whole task**; everything else #5241 specs is a feed cell or a detail sheet (page-canon §6, DoD item 3). |
| **Canon** | [`../../../component-canon.md`](../../../component-canon.md) §4a (the one form pattern) · [`../../../components/ContentBlockEditor/spec.md`](../../../components/ContentBlockEditor/spec.md) (the ordered-sub-list interaction this form reuses) |
| **Mockup** | `./mockup.html` |
| **Status** | spec-first, not yet implemented (#5241, epic #4900) |

## Purpose

Author and publish one `LearningPath`: its title/slug, its ordered list of `PathStep`s, and its lifecycle (Draft → Published → Archived). Reached from the «Шляхи» feed cell's create trigger (`/admin/learning-paths/new`) and from [`LearningPathDetail`](../../../components/LearningPathDetail/spec.md)'s «Редагувати» dock key (`/admin/learning-paths/{Id}`) — never from a second, competing edit surface.

## Fields (§4a flat line-fields)

| Field | Command it feeds | Notes |
|---|---|---|
| Назва (Title) | `CreateLearningPathCommand.Title` | Required. |
| Слаг (Slug) | `CreateLearningPathCommand.Slug` | Required; the domain lower-cases and trims it (`LearningPath.Create`) — the field need not duplicate that itself. |
| Кроки (Steps) | `AddStepCommand` / `RemoveStepCommand` / `ReorderStepsCommand` | An embedded **`ContentBlockEditor`-shaped** ordered list, not a bespoke widget — see below. |

**Steps reuse `ContentBlockEditor`'s own interaction pattern** (reorder up/down, remove, edit-inline), because a `PathStep` list and a content-block list are the same shape (an author-ordered set of small records) and page-canon §6/§4a's "one design, one experience" rule means a second implementation of the identical interaction is the thing to avoid, not a design choice to make fresh. Each step line-row carries: Назва (title, `FlowInput`), a lesson picker (`ContentPageId`, optional — `FlowSelect` over the tenant's published pages) and/or a class-type picker (`ClassTypeId`, optional — `FlowSelect` over the tenant's disciplines), and an Обов'язковий (`IsRequired`) toggle. **A step needs neither picker filled** — `PathStep` allows both `ContentPageId`/`ClassTypeId` to be null — so the row's own validation is "has a title", nothing more; a step that names neither a lesson nor a class type is a placeholder/checklist item, a legitimate shape the domain does not forbid.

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

`FlowCreatePanel` (title + "back" chrome, `ParentHref` → the «Шляхи» cell via `/me/feed?group=learning-paths`) · `EditForm` + `DataAnnotationsValidator` · `FlowForm` / `FlowField` / `FlowInput` (Назва, Слаг) · a **`ContentBlockEditor`-shaped** steps sub-editor (new — reuses the pattern, not the component verbatim, since a step's own field set differs from a content block's) · `FlowSelect` (per-step lesson/class-type pickers, Обов'язковий as a checkbox or `FlowSelect`) · the status-gated dock described above, not a page-level submit button (§4a: actions live on the dock, never a full-width button).

## Required states (page-canon §8)

| State | Behaviour |
|---|---|
| ready — create mode (`/new`) | Empty Назва/Слаг, zero steps, Draft dock (no «Опублікувати»). |
| ready — edit mode (`/{Id}`) | Fields and steps loaded from the path; dock reflects its current Status per the table above. **No single-path GET endpoint exists yet** (`LearningPathAdminEndpoints` today lists only `GetTenantLearningPathsQuery` — see Discrepancies) — this is a wiring gap for #5242, not a design one: the edit-mode load reads the tenant's list and finds the one row by id, or a dedicated single-get query is added, whichever #5242 finds cheaper. |
| validation failure (client) | Назва/Слаг required — per-field `ValidationMessage`, submit blocked, the `admin/content/new` shape. |
| validation failure (server) | A step or lifecycle command refused (`learning_path.requires_step`, `learning_path.invalid_status_transition`) — inline localized error, form/steps stay exactly as filled, no navigation. |
| a lifecycle transition in flight | the acting dock key shows "…" and disables (see Lifecycle table). |
| mutation success (create) | Navigates to `/admin/learning-paths/{NewId}` — the newly created path's OWN edit mode, not back to the feed, so the author can immediately add steps without a second navigation (unlike `admin/content/new`, which returns to a list — there is no list here to return to; the feed cell is one tap away via the dock's own «Назад»). |
| mutation success (edit / lifecycle) | Stays on the same page; the dock re-renders for the new Status. |

## Discrepancies / backlog

- **No single-path GET endpoint exists today** (`LearningPathAdminEndpoints.cs`: list, create, add-step, reorder-steps, remove-step, publish, unpublish, archive — no `GET /{id}`). Edit mode's load path is a wiring decision for #5242, named here so it is not silently assumed solved by this canon pass.
- **The lesson/class-type pickers' own data source is not designed here.** `ContentPageId` reads against the tenant's `ContentPage`s (Content Hub, #5241's sibling cell «Сторінки») and `ClassTypeId` against its disciplines/class-type catalogue; both already exist as tenant data, so this is a read to wire, not a new concept — left to #5242.
- **No skeleton before the form appears in edit mode**, matching `admin/content/new`'s own recorded gap — there is nothing to fetch in create mode, and the fetch in edit mode is a single small read.
