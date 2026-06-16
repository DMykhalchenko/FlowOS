# ADR-0013: ContentHub v2 — Dual-Scope Content (Tenant + Platform) Architecture

- Status: Accepted
- Date: 2026-06-16
- Trace ID: TRC-ARCH-CONTENTHUB-V2-001
- Issue: #1213
- Related: TRC-CONTENT-HUB-001, TRC-PRACTITIONER-FIRST-001, TRC-PRACTITIONER-INFRA-001, DEC-045..049, ADR-0001 (modular monolith), ADR-0002 (shared Postgres + TenantId), ADR-0010 (Relationships platform context), Epic #1167

## Context

ContentHub v1 (blueprint TRC-CONTENT-HUB-001) defines `ContentPage` as exclusively
`ITenantOwned` — a studio authors pages scoped to its `TenantId`. ContentHub v2
(Epic #1167) introduces a second scope dimension: a **platform-scoped** teacher
content hub, attached to `PlatformActorId` and surfaced on `/p/{actor-slug}/pages/{slug}`.
This realises the HF-3 portable-brand thesis: a teacher's authored content travels
with their professional identity, independent of any studio relationship.

Five design questions cross the "high architectural impact" threshold and require
this ADR before any implementation child of Epic #1167 begins:

1. Does `ContentHub` gain a second aggregate (`PlatformContentPage`), or does a new module own platform-scoped content?
2. What is the author/owner model for each scope?
3. Which `DbContext` owns platform-scoped content?
4. Are block/section types shared across scopes or duplicated per scope?
5. What are the public routing conventions for both scopes?

## Decisions

### Q1 — Module placement: extend ContentHub, not a new module

**Decision:** The existing `ContentHub` module gains a second aggregate root
`PlatformContentPage : IPlatformOwned` alongside the existing `ContentPage : ITenantOwned`.
No new module is introduced for platform-scoped content. (DEC-045)

**Rationale:** The ContentHub bounded context owns the concept of "authored content
pages with a publish lifecycle." Both tenant-scoped and platform-scoped authored
pages are expressions of this same concept — they share the block model, slug
addressing, Draft→Published→Archived lifecycle, and SEO metadata. Introducing a new
module would duplicate the entire domain model (block entities, lifecycle invariants,
slug value objects, event names) across two modules for no boundary gain.

This contrasts with DEC-033 / ADR-0010 (new `Relationships` module), where the
concern — a directed actor graph with independently-owned edges and a new `StudentProfile`
facet — was genuinely novel and belonged to neither the Practitioner context nor any tenant.
`PlatformContentPage` introduces no new aggregate concept; it is a scope variant of
an existing one.

**Considered options:**

- A: Extend ContentHub module (selected).
- B: New `PlatformContentHub` module (rejected — duplicates the domain model; no new aggregate concept warrants a new bounded context).
- C: Move platform-scoped content into the Practitioner module (rejected — content authoring is not practitioner infrastructure; mixing them violates ADR-0004 module boundary rules).

### Q2 — Author/owner model

**Decision:** (DEC-046)

| Scope | Owner aggregate | Author identity | Authorization boundary |
|-------|----------------|-----------------|----------------------|
| **Platform-scoped** (`PlatformContentPage`) | `PlatformActorId` (value, no FK) | The authenticated platform actor only — no studio can author content on another actor's behalf | `PlatformActorId` on the command must match the authenticated actor |
| **Tenant-scoped** (`ContentPage`) | `TenantId` | Any studio staff member holding the host role within the resolved tenant | Existing `ResolveTenantAsync()` + host role check |

Platform-scoped content carries an `AuthorActorId : PlatformActorId` field (equal to
the owner; the same actor created it). This is a named field, not derived from a
session, so that audit traces survive actor profile changes. Slug uniqueness for
platform-scoped pages is per `PlatformActorId` (two practitioners may own the same
content slug). Slug uniqueness for tenant-scoped pages remains per `TenantId` (unchanged).

### Q3 — DbContext ownership for platform-scoped content

**Decision:** The ContentHub module owns **two** EF Core contexts with independent
migration histories. (DEC-047)

```
ContentHubDbContext (tenant-scoped)         ContentHubPlatformDbContext (platform-scoped)
─────────────────────────────────           ────────────────────────────────────────────
ContentPages  (TenantId + global filter)    PlatformContentPages  (PlatformActorId, no TenantId)
ContentBlocks (owned by ContentPage)        PlatformContentBlocks (owned by PlatformContentPage)
```

| Context | Scope | Ownership marker | Tenant filter |
|---------|-------|-----------------|---------------|
| `ContentHubDbContext` | Tenant (shared DB + `TenantId`) | `ITenantOwned` | Global query filter on `TenantId` |
| `ContentHubPlatformDbContext` | Platform-wide | `IPlatformOwned` (no `TenantId`) | **None** |

**Why not reuse the Practitioner module's `PlatformDbContext`?** Content pages are
not practitioner infrastructure. Placing `PlatformContentPage` rows inside the
Practitioner module's context would violate ADR-0004 module boundary rules —
the Practitioner context must not own ContentHub aggregates.

**Why not a shared "Platform" DbContext across all platform-scoped modules?** Each
module's context owns its aggregates and migrations independently (ADR-0001 §modular
monolith, `practitioner-infrastructure-spec.md` §1). A shared platform context
would re-introduce the cross-module coupling it is designed to avoid.

`IPlatformOwned` entities in `ContentHubPlatformDbContext` are verified to carry no
`TenantId` by the existing `PlatformScopeInvariantTests` in `tests/Architecture/` —
the test must include the new context when it is registered.

Migration order in CD (`cd-spec.md` §3.2): `ContentHubPlatformDbContext` is applied
after `PlatformDbContext` (Practitioner) and before `TenantDbContext`. The migration
history table is `__ContentHubPlatformMigrationsHistory`, independent from all others.

### Q4 — Block model sharing across scopes

**Decision:** Block types and payload value objects are **shared domain types** within
the ContentHub bounded context, used by both `ContentPage` and `PlatformContentPage`.
They are not duplicated per scope. (DEC-048)

```
ContentHub Domain layer (shared):
  ContentBlock entity  (BlockId, Order, BlockType, payload)
  BlockType enum       (Heading | RichText | Cta | Embed | Image | Gallery)
  HeadingPayload VO    (Level, Text)
  RichTextPayload VO   (Html)
  CtaPayload VO        (Label, Url)
  EmbedPayload VO      (EmbedUrl)
  ImagePayload VO      (MediaId, AltText, Caption?)
  GalleryItem VO       (MediaId, AltText, Caption?)
```

`ContentPage.Blocks` and `PlatformContentPage.Blocks` are both
`IReadOnlyList<ContentBlock>`. The publish guard (`content.blocks_required`) and
block ordering invariant are identical in both aggregates. Infrastructure maps the
shared `ContentBlock` entity to each context's own table via owned-entity or separate
table configurations — the domain type is shared; the persistence table is per-aggregate.

### Q5 — Public routing conventions

**Decision:** (DEC-049)

| Scope | Public route | Notes |
|-------|-------------|-------|
| **Platform-scoped** | `/p/{actor-slug}/pages/{content-slug}` | Under the practitioner public page namespace; `pages/` sub-path avoids collision with profile root. Website resolves `PlatformActorId` from `actor-slug` via `PractitionerPublicPage` query contract. |
| **Tenant-scoped** | `/pages/{content-slug}` | Resolves tenant from request host upstream (existing `Website` pattern). Settles blueprint TRC-CONTENT-HUB-001 open question #4. |

Reserved namespaces that content slugs must not collide with (enforced by
`Slug` VO validation):
- `/admin`, `/me`, `/p`, `/book`, `/classes`, `/api`, `/health` — for tenant-scoped slugs.
- `/pages`, `/admin`, `/api` — for platform-scoped slugs (the `/p/{actor-slug}/` prefix already isolates them per actor).

Website is the **downstream consumer** of both published content types; it does not
own content routing logic. The content slug and route template are resolved by Website
reading from ContentHub's published query contracts.

## Consequences

**Positive:**
- The single ContentHub bounded context owns the complete "authored content pages"
  concept for both scopes; no domain model duplication.
- `ContentHubPlatformDbContext` follows the same per-module pattern as `ContentHubDbContext`
  and `PlatformDbContext`; CD migration order is unambiguous.
- Shared block value objects means Feature #1214 (block model) ships once and is
  consumed by both aggregate paths immediately.
- `/p/{actor-slug}/pages/{content-slug}` routing is unambiguous and consistent with
  the existing `/p/{slug}` practitioner public page namespace.

**Trade-offs:**
- ContentHub module now owns two DbContexts and two migration histories. This adds
  operational surface but is consistent with the established pattern (Practitioner
  module does the same).
- `ContentHubPlatformDbContext` must be registered in `MigrationSmokeTests` and in
  `PlatformScopeInvariantTests` before those tests can pass (a known fresh-configure
  gap, identical to what ADR-0010 notes for `RelationshipsDbContext`).
- The Tenant-scoped public route `/pages/{content-slug}` (settling TRC-CONTENT-HUB-001
  open question #4) must be coordinated with Website routing before `GetPublishedPageBySlugQuery`
  is wired to a public endpoint.

## Architecture boundary tests required

Before any PR from Epic #1167 merges:
- `PlatformScopeInvariantTests` must assert `PlatformContentPage` carries no `TenantId`.
- Cross-context navigation tests must assert no EF navigation from `ContentHubPlatformDbContext`
  to `ContentHubDbContext` or to `PlatformDbContext` (Practitioner).
- `ContentHubPlatformDbContext` must be added to `MigrationSmokeTests`.

## References

- `docs/architecture/domain/content-hub-blueprint.md` (TRC-CONTENT-HUB-001) — updated in same PR to reflect v2 dual-scope model
- `docs/architecture/domain/practitioner-infrastructure-spec.md` (TRC-PRACTITIONER-INFRA-001) — two-DbContext pattern reference
- `docs/architecture/domain/practitioner-first-blueprint.md` (TRC-PRACTITIONER-FIRST-001) — `IPlatformOwned`, `PlatformActorId` contract
- `docs/adr/0010-relationships-platform-context.md` — precedent for platform-scoped module decisions; contrast to Q1 decision above
- `docs/adr/0004-define-module-boundary-and-contract-model.md` — module boundary rules
- Epic #1167 — ContentHub v2 parent epic
