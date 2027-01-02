# Content Hub & Learning-Path Backend Blueprint

Trace ID: TRC-CONTENT-HUB-001
Parent epic: #370 (Backend Capability Architecture)
Related: TRC-BACKEND-CAPABILITY-001, TRC-ARCH-CONTENTHUB-V2-001
Issue: #589
v2 ADR: `docs/adr/0013-contenthub-v2-platform-scope.md` (Epic #1167)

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
| **Content Hub** | `src/Modules/ContentHub/` | Authored content pages + publish lifecycle — **both tenant-scoped (`ContentPage`) and platform-scoped (`PlatformContentPage`) variants** (see Part C, ADR-0013) | `ITenantOwned` / `IPlatformOwned` |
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
  `content.title_required` if title empty; throws `content.blocks_required` (v2: replaces `content.body_required` once Feature #1214 ships) if no blocks; raises `ContentPagePublished`.
- `Unpublish()` → `Published → Draft`; raises `ContentPageUnpublished`.
- `Archive()` → any → `Archived`; raises `ContentPageArchived`.

### State machine

```mermaid
stateDiagram-v2
    [*] --> Draft : Create
    Draft --> Published : Publish (title + blocks required)
    Published --> Draft : Unpublish
    Draft --> Archived : Archive
    Published --> Archived : Archive
    Archived --> Published : Publish
    Archived --> [*]
```

Any transition not shown throws `content.invalid_status_transition`.

## A3. Value objects

- `ContentPageId(Guid Value)` — `New()` factory (mirrors `ProductId`). Shared with `PlatformContentPage`.
- `Slug(string Value)` — normalized lowercase `[a-z0-9-]`; invalid → `content.slug_invalid`. Reserved word validation per DEC-049 / Part C §C10.
- `ContentBody(string Value, ContentFormat Format)` — **superseded by `ContentBlock` entity in v2 (Feature #1214).** Removed once the block model ships; existing rows migrated per Part C §C9.
- `SeoMetadata(string? MetaTitle, string? MetaDescription, string? OgImageUrl)` —
  all optional; present only what the author sets. Shared with `PlatformContentPage`.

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
| `content.body_required` | Cannot publish without a body — **superseded by `content.blocks_required` once Feature #1214 ships** |
| `content.blocks_required` | Cannot publish without at least one block (v2 publish guard; replaces `content.body_required`) |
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
| `Steps` | ordered `IReadOnlyList<PathStep>` | each: `StepId, Order, Title, ContentPageId?, IsRequired, DisciplineKey?, SeriesId?` (`ClassTypeId` removed, #10469) |

Behaviours: `Create`, `AddStep`, `ReorderSteps`, `RemoveStep`, `Publish` (throws
`learning_path.requires_step` if no steps), `Unpublish`, `Archive`.

`PathStep` references a `ContentPageId` (a lesson, Content Hub), a discipline key and/or a
series id (Scheduling) **by value** — no cross-context FK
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
| `GetOwnedLearningPathsQuery` | Admin | Authoring list (drafts/published) |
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
| 1 | Body model — Markdown vs blocks | **v2: block/section model** (Feature #1214 replaces Markdown blob; see Part C §C3) | Block model enables rich composition; MVP blob migrated per §C9 |
| 2 | SEO fields | **Minimal optional `SeoMetadata` VO now** (MetaTitle/MetaDescription/OgImageUrl); full SEO/GEO later | Public pages need basic SEO; cheap to add, optional |
| 3 | Versioning / draft-of-published | **Edit the live aggregate (no draft-of-published) for MVP** | Lower complexity; recorded as a known limitation, revisit if editing-while-published bites |
| 4 | Public routing / slug scope | **Decided (DEC-049, ADR-0013 §Q5):** tenant-scoped pages at `/pages/{slug}` (tenant resolved from host upstream); platform-scoped pages at `/p/{actor-slug}/pages/{slug}`. Reserved slug list enforced by `Slug` VO (Part C §C10). | Routing is Website-owned render concern; slug-to-actor resolution via `PractitionerPublicPage` query contract |
| 5 | Relationship to landing-page-blueprint | **Content Hub owns secondary pages (about/policies/info); Website keeps its own `LandingSection` model for the marketing landing** | Landing is a structured section/CTA composition, not a generic authored page |
| 6 | Learning-paths placement | **Separate `LearningPaths` bounded context/module** (Part B) | Distinct aggregates, lifecycles, and authenticated progress read models from Content Hub |

These should be reflected as entries in `docs/domain/decision-log.md` when this
blueprint is accepted.

---

## Out of scope / deferred

- Rich-text WYSIWYG specifics (editor UI is a UI task — Feature #1218).
- Media/file storage and CDN — ContentHub references media via `MediaRef` from the Media capability (epic #1166).
- Draft-of-published versioning; content scheduling (publish-at).
- Recommendations engine for learning paths.
- ~~The public routing decision (#4) — must be settled with Website before the public read query is implemented (does not block the admin slice).~~ **Settled: DEC-049 / ADR-0013 §Q5.**

---

## Derived implementation tasks (not part of this blueprint)

1. **Content Hub module skeleton + `GetTenantContentPagesQuery` + `IContentAdminClient`** — wires real drafts/published into `/admin/content` (the first, highest-value slice).
2. Content Hub command side (Create/Update/Publish/…) + editor UI.
3. `GetPublishedPageBySlugQuery` + Website render integration at `/pages/{slug}` (routing settled — DEC-049).
4. Learning Paths module: `LearningPath` authoring + admin list.
5. Learning Paths: `Enrollment` + progress + Gamification event wiring.

---

---

# Part C — ContentHub v2: Dual-Scope Model

> Governed by ADR-0013. Decisions DEC-045..049. Epic #1167, issues #1213–#1219.
> Read Part A first — Part C extends it; it does not replace Part A's invariants or state machine.

## C1. Scope overview

ContentHub v2 extends the module with a second aggregate, `PlatformContentPage`, enabling
**portable teacher content** — authored pages that travel with the practitioner's platform
identity, not a studio's tenant.

| Scope | Aggregate | Tenancy | DbContext | Public route |
|-------|-----------|---------|-----------|-------------|
| Tenant | `ContentPage` (Part A) | `ITenantOwned` (`TenantId`) | `ContentHubDbContext` | `/pages/{slug}` (DEC-049) |
| Platform | `PlatformContentPage` (Part C) | `IPlatformOwned` (no `TenantId`) | `ContentHubPlatformDbContext` | `/p/{actor-slug}/pages/{slug}` |

## C2. Ubiquitous language additions

| Term | Definition |
|---|---|
| **PlatformContentPage** | Platform-owned authored page (aggregate root), keyed by `PlatformActorId + ContentPageId`. Portable: not scoped to any studio. |
| **PlatformActorId** | The practitioner's platform identity (value, not an EF FK). The owner and sole author of a `PlatformContentPage`. |
| **ContentBlock** | An ordered typed block within any content page (shared domain type, Part C §C3). Replaces the single `ContentBody` blob in both scopes. |
| **BlockType** | Enum: `Heading \| RichText \| Cta \| Embed \| Image \| Gallery`. `Image`/`Gallery` depend on Media epic #1166. |
| **ContentHubPlatformDbContext** | Module-owned EF Core context for `PlatformContentPage`; no `TenantId` global filter; independent migration history. |

## C3. Block/section content model (shared across both scopes)

Replaces `ContentBody` (single blob) in both `ContentPage` and `PlatformContentPage` (Feature #1214).

Shared domain types within the ContentHub Domain layer:

| Type | Kind | Fields |
|------|------|--------|
| `ContentBlock` | Entity | `BlockId (Guid)`, `Order (int)`, `BlockType`, typed payload |
| `HeadingPayload` | VO | `Level (int 1–6)`, `Text` |
| `RichTextPayload` | VO | `Html (string)` |
| `CtaPayload` | VO | `Label`, `Url` |
| `EmbedPayload` | VO | `EmbedUrl`, `Caption` — a video of YouTube or Vimeo, checked by `VideoAddress`; an address saved before the rule (#14085) is read back as it is and drawn as a link |
| `ImagePayload` | VO | `MediaId (Guid)`, `AltText`, `Caption?` — requires Media epic #1166 |
| `GalleryItem` | VO | `MediaId (Guid)`, `AltText`, `Caption?` — requires Media epic #1166 |

Invariants (identical in both aggregates):
- `content.blocks_required` — at least one block required to publish (replaces `content.body_required`).
- Block `Order` values must be unique and non-negative within a page.
- `Image`/`Gallery` blocks require a non-empty `MediaId` (`content.media_ref_required`).

## C4. Aggregate: PlatformContentPage (IPlatformOwned)

| Member | Type | Notes |
|---|---|---|
| `Id` | `ContentPageId` (VO) | Shared VO with tenant scope |
| `PlatformActorId` | `PlatformActorId` | Owner — no FK to any tenant table |
| `AuthorActorId` | `PlatformActorId` | Named for audit; equals `PlatformActorId` at creation |
| `Slug` | `Slug` (VO) | Unique **per `PlatformActorId`**; not globally unique |
| `Title` | `string` | Non-empty to publish |
| `Blocks` | `IReadOnlyList<ContentBlock>` | Ordered block model |
| `Seo` | `SeoMetadata?` (VO) | Same VO as Part A |
| `Status` | `ContentPageStatus` | Draft / Published / Archived |
| `PublishedAt` | `DateTimeOffset?` | Set on publish |
| `CreatedAt` / `UpdatedAt` | `DateTimeOffset` | Audit |

Behaviours mirror Part A §A2 exactly, with these differences:
- `Create(PlatformActorId, Slug, title)` → `Draft` with an empty `Blocks` collection; raises `PlatformContentPageCreated`. Blocks are added via `UpdateContent` before `Publish` can succeed.
- `UpdateContent(title, IReadOnlyList<ContentBlock>, SeoMetadata?)` → raises `PlatformContentPageContentUpdated`. Must be called at least once with a non-empty block list before `Publish`.
- `Publish()` → throws `content.blocks_required` if `Blocks` is empty; raises `PlatformContentPagePublished`.
- `Unpublish()` → raises `PlatformContentPageUnpublished`.
- `Archive()` → raises `PlatformContentPageArchived`.

No `TenantId` field anywhere. `PlatformScopeInvariantTests` must assert this.

## C5. Commands and queries (platform scope)

| Command | Actor | Description |
|---|---|---|
| `CreatePlatformContentPage` | Authenticated platform actor | New page in Draft under actor's hub |
| `UpdatePlatformContentPage` | Authenticated platform actor (owner only) | Edit title/blocks/SEO |
| `ChangePlatformContentPageSlug` | Authenticated platform actor (owner only) | Re-slug (per-actor uniqueness re-checked) |
| `PublishPlatformContentPage` | Authenticated platform actor (owner only) | Draft/Archived → Published |
| `UnpublishPlatformContentPage` | Authenticated platform actor (owner only) | Published → Draft |
| `ArchivePlatformContentPage` | Authenticated platform actor (owner only) | → Archived |

| Query | Consumer | Description |
|---|---|---|
| `GetPlatformContentPagesQuery(PlatformActorId)` | Admin (practitioner's own hub) | All statuses for the owner; returns `PagedResult<ContentPageListItemDto>` |
| `GetPlatformContentPageQuery(PlatformActorId, ContentPageId)` | Admin editor | Load one page for editing |
| `GetPublishedPlatformPageBySlugQuery(PlatformActorId, Slug)` | Website (public render at `/p/{slug}/pages/{slug}`) | Published only; returns `PublicContentPageDto?` (null → 404) |

Authorization: all write commands and the owner list query check that the authenticated actor's
`PlatformActorId` matches the `PlatformActorId` on the page. Public read is unauthenticated.

## C6. Domain events (platform scope)

`PlatformContentPageCreated`, `PlatformContentPageContentUpdated`, `PlatformContentPageSlugChanged`,
`PlatformContentPagePublished`, `PlatformContentPageUnpublished`, `PlatformContentPageArchived`.

`PlatformContentPagePublished` / `PlatformContentPageUnpublished` are the integration facts
that Website (public render) and the practitioner public page projection consume.

**No Довіра/trust signal is ever raised by any content event.** DEC-035/036/037 negative contract.

## C7. Error codes (platform scope additions)

| Code | Meaning |
|---|---|
| `content.platform_page_not_found` | No page for `(PlatformActorId, Id)` / slug |
| `content.platform_actor_mismatch` | Authenticated actor is not the page owner |
| `content.media_ref_required` | Image/Gallery block has an empty `MediaId` |
| `content.slug_invalid` | (shared with Part A) |
| `content.blocks_required` | (replaces `content.body_required` in both scopes) |
| `content.invalid_status_transition` | (shared with Part A) |

## C8. Read models (platform scope)

- `PlatformContentPageListItemDto` (owner admin list): `ContentPageId, PlatformActorId, Slug, Title, Status, PublishedAt, UpdatedAt`. Note: a separate DTO from the tenant `ContentPageListItemDto` — it carries `PlatformActorId` as the owner key.
- `PublicPlatformContentPageDto` (public render): `Slug, PlatformActorId, Title, IReadOnlyList<ContentBlockDto>, Seo, PublishedAt`. Mirrors `PublicContentPageDto` from §A7 with blocks instead of body.

Both read through from the `PlatformContentPage` aggregate table (repository pattern, same as §A7 MVP approach). No separate projection store.

## C9. Persistence and migration scope


`ContentHubPlatformDbContext` (module-owned, no `TenantId` filter):

| Table | Notes |
|-------|-------|
| `PlatformContentPages` | PK: `Id` (Guid, globally unique via `New()`); plain index on `PlatformActorId`; unique index on `(PlatformActorId, Slug)` |
| `PlatformContentBlocks` | Owned by `PlatformContentPage` (FK to `PlatformContentPages.Id`); `BlockType` discriminator column |

CD migration order (cd-spec.md §3.2):
1. `PlatformDbContext` (Practitioner)
2. `ContentHubPlatformDbContext` ← new, after Practitioner platform context
3. `TenantDbContext` (all tenant modules, including `ContentHubDbContext`)

`__ContentHubPlatformMigrationsHistory` is the EF history table (independent from all others).

Architecture boundary tests required before any PR from Epic #1167 merges:
- `PlatformScopeInvariantTests`: assert `PlatformContentPage` carries no `TenantId`.
- Cross-context boundary test: no EF navigation from `ContentHubPlatformDbContext` to `ContentHubDbContext` or `PlatformDbContext`.
- `MigrationSmokeTests`: `ContentHubPlatformDbContext` registered and fresh-migrate verified.

## C10. v2 Migration path for existing single-blob ContentPage records

**Stance (DEC-051):** existing `ContentPage` rows with a `ContentBody` blob are auto-converted
on migration to a single `RichText` block preserving the full blob text verbatim. No silent
data loss. The EF schema migration `ReplaceContentBodyWithBlocks` runs once (tracked in
`__MigrationsHistory`). The embedded data migration SQL uses an idempotency guard
(`INSERT ... WHERE NOT EXISTS (SELECT 1 FROM content_hub.content_blocks cb WHERE cb.content_page_id = ...)`)
so that re-seeded test environments or interrupted migrations cannot produce duplicate blocks.
Pages with an empty body receive no block and remain in `Draft` status.

Rollback plan: the `Down()` migration restores `body`/`body_format` columns and back-fills
from the first `RichText` block per page (best-effort — multi-block structure is not recoverable
on rollback; a pre-migration backup is the authoritative rollback path for production data).

The migration stance must be tested before Feature #1217 PR merges:
- Seed a `ContentPage` with a legacy `ContentBody` → run migration → assert `GetContentPageQuery`
  returns `Blocks` with the converted `RichText` block and no `ContentBody` column.

## C11. Routing reservation

`Slug` VO must reject reserved words:
- Tenant-scoped: `admin`, `me`, `p`, `book`, `classes`, `api`, `health`, `pages`.
- Platform-scoped (within `/p/{actor-slug}/pages/`): `admin`, `api`.

---

## References

- `docs/architecture/backend-capability-architecture.md` — the capability gap this blueprint closes
- `docs/domain/bounded-contexts.md` — Website/Public Experience boundary; new Content Hub + Learning Paths entries
- `docs/domain/read-models.md` — admin/public read models
- `docs/architecture/tenant-strategy.md` — tenant isolation model
- `docs/architecture/domain/practitioner-first-blueprint.md` — blueprint structure reference (platform-scoped contrast)
- `docs/architecture/domain/practitioner-infrastructure-spec.md` — two-DbContext pattern (`PlatformDbContext` reference)
- `docs/adr/0013-contenthub-v2-platform-scope.md` — governing ADR for Part C (DEC-045..049)
- `src/Modules/Shop/` — module + persistence template
- `src/Web/FlowOS.Web/Components/Pages/Admin/Content/ContentHubPage.razor` — the shell this unblocks (#580)
