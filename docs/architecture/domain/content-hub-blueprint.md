# Content Hub & Learning-Path Backend Blueprint

Trace ID: TRC-CONTENT-HUB-001
Parent epic: #370 (Backend Capability Architecture)
Related: TRC-BACKEND-CAPABILITY-001
Issue: #589

---

## Purpose

Define the canonical backend blueprint for two related-but-distinct capabilities that
`backend-capability-architecture.md` previously flagged as a **Gap — "no canonical
backend blueprint yet"**:

- **Part A — Content Hub:** studio-authored content pages with a publish lifecycle.
  This is the backing context for the `/admin/content` admin page shipped as a UI
  shell in #580.
- **Part B — Learning Paths:** structured curricula that students enrol in and
  progress through.

This document answers, before any implementation: which bounded context owns what,
the aggregates and their invariants, the commands/queries/events, tenant and
public-exposure rules, and the read models. It also **resolves the open questions**
recorded on #589.

It does **not** contain implementation code. Implementation Tasks are derived from
this blueprint (the first is the Content Hub admin list read model that gives
`/admin/content` real data).

---

## Context decision (read first)

Content Hub and Learning Paths are **two separate bounded contexts**, each its own
module, even though this single blueprint defines both:

| Context | Module | Owns | Tenancy |
|---|---|---|---|
| **Content Hub** | `src/Modules/ContentHub/` | Authored content pages + publish lifecycle | `ITenantOwned` |
| **Learning Paths** | `src/Modules/LearningPaths/` | Curricula, enrolment, student progress | `ITenantOwned` |

Neither is folded into **Website / Public Experience** (`bounded-contexts.md`):
Website is a *render/compose/convert* layer whose boundary rule is explicitly "Do
not treat Website as the owner of business logic." A Draft→Published lifecycle and
an enrolment/progress workflow are business logic with invariants — they need owning
aggregates. Website is a **downstream consumer**: it renders published content via a
query contract; it does not own it.

Both contexts are **tenant-scoped** (`ITenantOwned`) — content and curricula are
authored by a studio. This contrasts with the platform-scoped Practitioner context
(`practitioner-first-blueprint.md`), which deliberately omits `TenantId`.

---

# Part A — Content Hub

## A1. Ubiquitous language

| Term | Definition |
|---|---|
| **Content Hub** | The bounded context owning studio-authored content pages and their publish lifecycle. |
| **ContentPage** | A tenant-owned authored page (aggregate root): slug, title, body, lifecycle status. |
| **Slug** | URL-safe identifier for a page, unique **within a tenant**; the public addressing key. |
| **Status** | Lifecycle state: Draft, Published, or Archived. |
| **Body** | The page payload — a Markdown blob with a format marker (MVP). |
| **Publish / Unpublish** | The transitions that move a page into / out of public visibility. |

Term-collision note: Website's `PublicPage` is the *rendered projection*; the owned
aggregate is `ContentPage`. Keep these distinct in `ubiquitous-language.md`.

## A2. Aggregate: ContentPage (ITenantOwned)

| Member | Type | Notes |
|---|---|---|
| `Id` | `ContentPageId` (VO) | `readonly record struct(Guid)` |
| `TenantId` | `TenantId` | tenant isolation key (BuildingBlocks) |
| `Slug` | `Slug` (VO) | unique per tenant |
| `Title` | `string` | non-empty to publish |
| `Body` | `ContentBody` (VO) | Markdown blob + `ContentFormat` |
| `Seo` | `SeoMetadata?` (VO) | optional: MetaTitle, MetaDescription, OgImageUrl |
| `Status` | `ContentPageStatus` | Draft / Published / Archived |
| `PublishedAt` | `DateTimeOffset?` | set on publish |
| `CreatedAt` / `UpdatedAt` | `DateTimeOffset` | audit |

Behaviours (invariants enforced on the root; the application layer never sets status
directly):

- `Create(TenantId, Slug, title, ContentBody)` → `Draft`; raises `ContentPageCreated`.
- `UpdateContent(title, ContentBody, SeoMetadata?)` → allowed in Draft and Published;
  raises `ContentPageContentUpdated`.
- `ChangeSlug(Slug)` → handler re-checks per-tenant uniqueness; raises `ContentPageSlugChanged`.
- `Publish()` → `Draft|Archived → Published`, sets `PublishedAt`; throws
  `content.title_required` / `content.body_required` if empty; raises `ContentPagePublished`.
- `Unpublish()` → `Published → Draft`; raises `ContentPageUnpublished`.
- `Archive()` → any → `Archived`; raises `ContentPageArchived`.

### State machine

```mermaid
stateDiagram-v2
    [*] --> Draft : Create
    Draft --> Published : Publish (title + body required)
    Published --> Draft : Unpublish
    Draft --> Archived : Archive
    Published --> Archived : Archive
    Archived --> Published : Publish
    Archived --> [*]
```

Any transition not shown throws `content.invalid_status_transition`.

## A3. Value objects

- `ContentPageId(Guid Value)` — `New()` factory (mirrors `ProductId`).
- `Slug(string Value)` — normalized lowercase `[a-z0-9-]`; invalid → `content.slug_invalid`.
- `ContentBody(string Value, ContentFormat Format)` — `ContentFormat` enum
  (`Markdown` MVP; `Html` reserved); length-bounded.
- `SeoMetadata(string? MetaTitle, string? MetaDescription, string? OgImageUrl)` —
  all optional; present only what the author sets.

## A4. Commands and queries

| Command | Actor | Description |
|---|---|---|
| `CreateContentPage` | Studio staff | New page in Draft |
| `UpdateContentPage` | Studio staff | Edit title/body/SEO |
| `ChangeContentPageSlug` | Studio staff | Re-slug (uniqueness re-checked) |
| `PublishContentPage` | Studio staff | Draft/Archived → Published |
| `UnpublishContentPage` | Studio staff | Published → Draft |
| `ArchiveContentPage` | Studio staff | → Archived |

| Query | Consumer | Description |
|---|---|---|
| `GetTenantContentPagesQuery(TenantId, statusFilter?, page)` | Admin (`/admin/content`) | **Drafts/Published list — unblocks the shipped shell.** Returns `PagedResult<ContentPageListItemDto>`. |
| `GetContentPageQuery(TenantId, ContentPageId)` | Admin editor | Load one page for editing |
| `GetPublishedPageBySlugQuery(TenantId, Slug)` | Website (public render) | Published-only; returns `PublicContentPageDto?` (null → 404) |

Handlers load by `(TenantId, Id)`, enforce slug uniqueness on create/slug-change,
call the domain method, persist; events dispatch post-persistence. Handlers do not
branch on status — the aggregate decides.

## A5. Domain events (sealed record, tenant-stamped)

`ContentPageCreated`, `ContentPageContentUpdated`, `ContentPageSlugChanged`,
`ContentPagePublished`, `ContentPageUnpublished`, `ContentPageArchived`.

`ContentPagePublished` / `ContentPageUnpublished` are the integration facts Website,
SEO, and cache-invalidation may consume.

## A6. Error codes

| Code | Meaning |
|---|---|
| `content.page_not_found` | No page for `(TenantId, Id)` / slug |
| `content.slug_invalid` | Slug fails the URL-safe rule |
| `content.slug_taken` | Slug already used within the tenant |
| `content.title_required` | Cannot publish without a title |
| `content.body_required` | Cannot publish without a body |
| `content.invalid_status_transition` | Transition not allowed by the state machine |

## A7. Read models

- `ContentPageListItemDto` (admin list): `ContentPageId, Slug, Title, Status, PublishedAt, UpdatedAt`.
- `PublicContentPageDto` (public render): `Slug, Title, Body(+format), Seo, PublishedAt`.

MVP serves both read-through from the `ContentPage` table (repository pattern like
Shop's `IProductRepository`); no separate event-fed projection store yet.

---

# Part B — Learning Paths

## B1. Ubiquitous language

| Term | Definition |
|---|---|
| **Learning Path** | A studio-published, ordered curriculum a student progresses through (aggregate). |
| **Path Step** | An ordered item within a path (entity): a lesson (ContentPage reference) and/or a session/class requirement. |
| **Enrolment** | A student's enrolment into a Learning Path (aggregate); tracks per-step progress. |
| **Step Progress** | Per-step completion state within an Enrolment (entity). |
| **Completion** | An Enrolment is Completed when all required steps are complete. |

## B2. Aggregate: LearningPath (ITenantOwned)

The authored curriculum template. Authoring lifecycle mirrors ContentPage
(Draft→Published→Archived).

| Member | Type | Notes |
|---|---|---|
| `Id` | `LearningPathId` | |
| `TenantId` | `TenantId` | |
| `Slug` | `Slug` | unique per tenant |
| `Title` | `string` | |
| `Status` | `LearningPathStatus` | Draft / Published / Archived |
| `Steps` | ordered `IReadOnlyList<PathStep>` | each: `StepId, Order, Title, ContentPageId?, ClassTypeId?, IsRequired` |

Behaviours: `Create`, `AddStep`, `ReorderSteps`, `RemoveStep`, `Publish` (throws
`learning_path.requires_step` if no steps), `Unpublish`, `Archive`.

`PathStep` references a `ContentPageId` (a lesson, Content Hub) and/or a
`ClassTypeId` (a session requirement, Scheduling) **by value** — no cross-context FK
navigation; cross-context reads go through query contracts.

## B3. Aggregate: Enrollment (ITenantOwned)

Per-student progress state. Separate consistency boundary from `LearningPath`
(template vs. per-student instance), referenced by `LearningPathId`.

| Member | Type | Notes |
|---|---|---|
| `Id` | `EnrollmentId` | |
| `TenantId` | `TenantId` | |
| `LearningPathId` | `LearningPathId` | the path enrolled in |
| `ClientId` | `ClientId` | the student (CRM identity within tenant) |
| `Status` | `EnrollmentStatus` | Active / Completed / Withdrawn |
| `Progress` | `IReadOnlyList<StepProgress>` | per-step completion |
| `EnrolledAt` / `CompletedAt` | `DateTimeOffset?` | |

Behaviours: `Enrol` (only against a Published path; idempotent — repeat enrol is a
no-op, `enrollment.already_enrolled`), `MarkStepComplete` (step must belong to the
path; only while Active), `Withdraw`. `Complete` is derived: when all required steps
are complete the aggregate transitions to Completed and raises `EnrollmentCompleted`.

### Enrolment state machine

```mermaid
stateDiagram-v2
    [*] --> Active : Enrol (path must be Published)
    Active --> Active : MarkStepComplete
    Active --> Completed : all required steps complete
    Active --> Withdrawn : Withdraw
    Completed --> [*]
    Withdrawn --> [*]
```

## B4. Commands and queries

| Command | Actor | Description |
|---|---|---|
| `CreateLearningPath` / `AddStep` / `ReorderSteps` / `RemoveStep` | Studio staff | Author the curriculum |
| `PublishLearningPath` / `UnpublishLearningPath` / `ArchiveLearningPath` | Studio staff | Lifecycle |
| `EnrolStudent` | Student / staff | Enrol in a Published path |
| `MarkStepComplete` | Student / staff | Advance progress |
| `WithdrawEnrollment` | Student / staff | Leave a path |

| Query | Consumer | Description |
|---|---|---|
| `GetTenantLearningPathsQuery` | Admin | Authoring list (drafts/published) |
| `GetPublishedLearningPathQuery(TenantId, Slug)` | Public/Student | Discoverable path detail |
| `GetStudentEnrollmentsQuery(TenantId, ClientId)` | Student (authenticated) | My paths + progress |
| `GetEnrollmentProgressQuery(TenantId, EnrollmentId)` | Student/Admin | Progress detail |

## B5. Domain events

`LearningPathCreated/StepAdded/StepsReordered/Published/Unpublished/Archived`;
`StudentEnrolled`, `StepCompleted`, `EnrollmentCompleted`, `EnrollmentWithdrawn`.
All tenant-stamped. `StepCompleted` / `EnrollmentCompleted` are the integration facts
Gamification consumes (progression → points/achievements) — tenant-scoped only.

## B6. Error codes

| Code | Meaning |
|---|---|
| `learning_path.requires_step` | Cannot publish a path with no steps |
| `learning_path.invalid_status_transition` | Transition not allowed |
| `enrollment.path_not_published` | Cannot enrol in an unpublished path |
| `enrollment.already_enrolled` | Idempotent — active enrolment already exists |
| `enrollment.step_not_in_path` | Step does not belong to the enrolled path |
| `enrollment.not_active` | Progress change requires an Active enrolment |

## B7. Read models

- `LearningPathListItemDto` (admin), `PublicLearningPathDto` (discovery),
  `StudentEnrollmentView` (my-progress, authenticated), `EnrollmentProgressView`.

---

## Cross-context relationships and event flow

```mermaid
sequenceDiagram
    participant CH as Content Hub (tenant)
    participant LP as Learning Paths (tenant)
    participant W as Website / Public (render)
    participant G as Gamification (tenant)
    participant M as Memberships (tenant)

    W->>CH: GetPublishedPageBySlugQuery (render published page)
    LP->>CH: PathStep references ContentPageId (lesson) — query contract
    LP->>M: (optional) entitlement check before EnrolStudent — query contract
    LP-->>G: StepCompleted / EnrollmentCompleted → points / achievements
```

Direction rules:
- Website **reads** Content Hub published pages; never writes. No reverse dependency.
- Learning Paths **references** Content Hub pages (lessons) and Scheduling class
  types **by value**, read via query contracts — never EF navigation across modules.
- Learning Paths **emits** progression events consumed by Gamification (matching how
  `SessionCompleted` already feeds tenant gamification).
- Student identity is the CRM `Client` within the tenant; Enrolment references `ClientId`.

---

## Tenant and security rules

- `ContentPage`, `LearningPath`, `Enrollment` are all `ITenantOwned`, non-nullable
  `TenantId`; shared DB with logical `TenantId` isolation (`tenant-strategy.md`).
- Slug uniqueness is **per-tenant** (two tenants may both own `about`).
- Admin commands and admin list queries require a resolved studio tenant context (the
  `/admin/content` shell already gates on `ResolveTenantAsync()`).
- **Public reads** (`GetPublishedPageBySlugQuery`, `GetPublishedLearningPathQuery`)
  expose **Published only** and only render fields; they **must never accept a raw
  `TenantId` from a public client** — Website resolves tenant by host/slug upstream.
- Enrolment progress is **authenticated and student-scoped**: a student reads only
  their own `Enrollment`; staff read within their tenant.

---

## Persistence impact

| Aggregate / read model | DbContext | Key columns |
|---|---|---|
| `ContentPage` | `ContentHubDbContext` (tenant) | `Id`, `TenantId`, `Slug` (unique per tenant) |
| `LearningPath` + `PathStep` | `LearningPathsDbContext` (tenant) | `Id`, `TenantId`, `Slug` |
| `Enrollment` + `StepProgress` | `LearningPathsDbContext` (tenant) | `Id`, `TenantId`, `LearningPathId`, `ClientId` |

Both modules follow the Shop persistence template (module-owned DbContext,
`ITenantOwned` global query filter, repository per aggregate). Architecture boundary
tests must pass when the new module references are added.

---

## Decisions (resolving #589 open questions)

| # | Question | Decision | Rationale |
|---|---|---|---|
| 1 | Body model — Markdown vs blocks | **Markdown blob (MVP)**; blocks deferred | Simplest; avoids overlap with Website `LandingSection` |
| 2 | SEO fields | **Minimal optional `SeoMetadata` VO now** (MetaTitle/MetaDescription/OgImageUrl); full SEO/GEO later | Public pages need basic SEO; cheap to add, optional |
| 3 | Versioning / draft-of-published | **Edit the live aggregate (no draft-of-published) for MVP** | Lower complexity; recorded as a known limitation, revisit if editing-while-published bites |
| 4 | Public routing / slug scope | **Decision needed — Website-owned.** Proposal: render content pages under a reserved namespace (e.g. `/pages/{slug}`), tenant resolved by host upstream, to avoid collision with `/admin`, `/me`, `/p/{slug}`, `/book`, `/classes` | Routing is a Website/Public Experience concern; confirm before wiring the public query |
| 5 | Relationship to landing-page-blueprint | **Content Hub owns secondary pages (about/policies/info); Website keeps its own `LandingSection` model for the marketing landing** | Landing is a structured section/CTA composition, not a generic authored page |
| 6 | Learning-paths placement | **Separate `LearningPaths` bounded context/module** (Part B) | Distinct aggregates, lifecycles, and authenticated progress read models from Content Hub |

These should be reflected as entries in `docs/domain/decision-log.md` when this
blueprint is accepted.

---

## Out of scope / deferred

- Block-based content model; rich-text WYSIWYG specifics (editor UI is a UI task).
- Media/file storage and CDN — Content Hub references media by URL/key only.
- Draft-of-published versioning; content scheduling (publish-at).
- Recommendations engine for learning paths.
- The public routing decision (#4) — must be settled with Website before the public
  read query is implemented (does not block the admin slice).

---

## Derived implementation tasks (not part of this blueprint)

1. **Content Hub module skeleton + `GetTenantContentPagesQuery` + `IContentAdminClient`** — wires real drafts/published into `/admin/content` (the first, highest-value slice).
2. Content Hub command side (Create/Update/Publish/…) + editor UI.
3. `GetPublishedPageBySlugQuery` + Website render integration (after routing decision #4).
4. Learning Paths module: `LearningPath` authoring + admin list.
5. Learning Paths: `Enrollment` + progress + Gamification event wiring.

---

## References

- `docs/architecture/backend-capability-architecture.md` — the capability gap this blueprint closes
- `docs/domain/bounded-contexts.md` — Website/Public Experience boundary; new Content Hub + Learning Paths entries
- `docs/domain/read-models.md` — admin/public read models
- `docs/architecture/tenant-strategy.md` — tenant isolation model
- `docs/architecture/domain/practitioner-first-blueprint.md` — blueprint structure reference (platform-scoped contrast)
- `src/Modules/Shop/` — module + persistence template
- `src/Web/FlowOS.Web/Components/Pages/Admin/Content/ContentHubPage.razor` — the shell this unblocks (#580)
