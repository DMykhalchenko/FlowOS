# ADR-0011: Media Storage and Serving (port + adapters, through-app, R2)

- Status: Accepted
- Date: 2026-06-16
- Trace ID: TRC-ADR-0011
- Related: TRC-MEDIA-001 (epic #1166), ADR-0008 (Cloudflare edge / R2), ADR-0001 (modular monolith), DEC-032 (owner-scoped), Constitution Article II (no data-as-asset)

## Context

FlowOS has no media capability (no `MediaAsset`, no store; `Product` has no image,
profiles no avatar; CSP `img-src 'self' data:`). Epic #1166 needs storage for
avatars, product images, content images, and (downstream) the aura. R2 is the
ADR-0008 target but is not yet provisioned (Cloudflare token scope pending). The
decision must be **cheap and safe** and must not lock the domain to a storage choice.

## Decision

**1. Storage abstraction — port + adapters (reversible).**
- `IMediaStore` port in the application layer. Aggregates hold a **`MediaRef`**
  (opaque key + owner-scope + variant), **never a URL** — storage location stays out
  of the domain.
- Adapters in infrastructure: `R2MediaStore` (target) and `FilesystemMediaStore`
  (dev/interim only, until R2 is provisioned). Swapping adapters is a one-line infra
  change, zero domain churn (same pattern as `IPresenceProof`).
- *Addendum (#12136):* the port also lists assets by key prefix (`ListAsync`, one entry per asset with its last
  write; a directory walk for the filesystem adapter, `ListObjectsV2` for R2). It exists only for the operator's
  sweep of person-scoped files no row names (`data-retention.md`); no product path may depend on listing the store,
  so the no-`MediaAsset`-index decision below is unchanged.

**2. Storage target — Cloudflare R2, private bucket, free-tier (cheap + safe).**
- Durable, off-site, free-tier; **private** (not public, no CDN exposure) because
  serving is through-app (below). The Filesystem adapter is interim/dev only and is
  explicitly **not** the durable production path.

**3. Serving — through-app, `GET /media/{ref}` (cheap + safe).**
- The app streams from the store and **enforces owner/tenant scope** on every read.
  **Isolation contract (load-bearing):** `GET /media/{ref}` derives the asset's owner
  scope (`TenantId` for tenant-owned, `ActorId` for platform-owned) and enforces it
  before streaming — a cross-tenant request, or a non-tenant request reaching
  tenant-owned media, returns 404, never bytes just because the object exists.
  Platform-owned media (avatars/profiles) is platform-global and readable by any
  authenticated caller. **Media keys are non-enumerable** (unguessable); opacity here
  is a security property, not only an abstraction.
- **Scope source (#1181 reconciliation):** because there is **no `MediaAsset` index**
  for MVP (§6), there is no key→owner table to resolve the owning aggregate from the
  ref. Scope is instead **tagged into the opaque key at upload** —
  `{t|p}.{ownerId:N}.{random:N}` — and recovered by the serving endpoint
  (`MediaScope` + `MediaAccessPolicy`); the random component keeps the full key
  non-enumerable. The store stays scope-agnostic. When a tracked `Media` module is
  later promoted, scope can move to the index without changing the port or callers.
- **`PublicTenant` scope (#4109 addendum).** A third `MediaOwnerKind`, key prefix
  `u`: a tenant-owned asset the tenant has intentionally published for anonymous
  viewing — e.g. the studio's public logo, rendered on `[AllowAnonymous]` pages like
  `/s/{slug}`. Ownership (billing, cascade-delete-on-tenant-offboarding) stays
  tenant-scoped exactly like `Tenant`; only *readability* differs — `PublicTenant` is
  never denied for lacking a matching tenant claim, same as `Platform`. Found because
  the original two-kind model conflated "who owns this" with "who may view it": every
  tenant-scoped asset, including ones a studio deliberately shows the public, 404'd
  for anonymous visitors under the strict §3 isolation contract. Use `PublicTenant`
  only for asset kinds confirmed to be rendered on an anonymous surface — everything
  else (private admin uploads, non-public business media) stays `Tenant`, and the
  isolation contract for `Tenant` scope is unchanged. **#4113** confirmed two more
  such kinds — the slot cover image (`/s/{slug}/classes`, `ScheduleAdminClient`) and
  the hall photo (booking page + `VenuesPage`, `HostCalendarClient`) — and moved both
  to `PublicTenant`; `PublicContentPage`/`PlatformContentPublicPage` content-block
  images remain unconfirmed and are out of this fix's scope.
- **CSP stays `img-src 'self'`** — no public bucket, no signed-URL/CDN origin to
  allow. This keeps media non-extractable (Article II — no data-as-asset).
- A future move to direct-CDN/signed-URL serving (for performance) is a localized
  change behind the same port (adapter + one CSP origin), not a redesign — deferred
  until performance demands it.

**4. Variants — generated on upload (cheap + predictable).**
- A small fixed set (e.g. original + thumbnail) produced at upload time and
  addressed by `MediaRef` variant; no on-demand transform infra.
- **Amendment (#9972):** the set is original + four WebP widths (see `MediaRenditions`). One
  narrow exception to "no on-demand transform": a variant missing for an asset uploaded before
  real resizing is rendered once from the original on first read and stored (`MediaVariantResolver`),
  so existing photos need no backfill job. Still bounded — only the fixed widths, only for an
  existing asset, only once.

**5. Ownership scope mirrors the owner (DEC-032).**
- Platform-scoped media (avatars on PractitionerProfile/StudentProfile) vs
  tenant-scoped media (Shop product images); enforced at the reference + repository
  layer and at the serving endpoint.

**6. Placement — cross-cutting capability, not a bounded-context module.**
- Media is **not** a DDD bounded context (no business invariants of its own; it
  stores/serves bytes + technical validation, used by avatars/products/content).
- `MediaRef` (value object: opaque key + variants) lives in **BuildingBlocks.Domain**
  (a pure primitive — no logic, keeping the "no business logic in BuildingBlocks"
  rule intact).
- `IMediaStore`, the R2/Filesystem adapters, and the upload/validation/variant
  service live in a dedicated infrastructure capability project **`FlowOS.Media`**
  (a library, not a `src/Modules/*` bounded context) — a clear home without
  bounded-context overhead.
- **Owning aggregates hold `MediaRef` inline** (PractitionerProfile/StudentProfile —
  platform; Shop.Product — tenant; ContentHub blocks). **Scope is inherited from the
  owner**; the store keeps bytes under an opaque key and is itself scope-agnostic.
  This **dissolves the dual-scope problem**: no separate platform-vs-tenant media
  tables, no PlatformDbContext/TenantDbContext split inside Media.
- **No `MediaAsset` record / lifecycle for MVP** (orphan cleanup, dedup, re-variant
  deferred). Promote to a `Media` module only if asset lifecycle later demands it —
  the `IMediaStore` port makes that non-disruptive.

## Considered Options

- Direct public-bucket / CDN serving (rejected for MVP — public exposure + CSP
  loosening; not "safe"; revisit for performance behind the port).
- Filesystem as the durable target (rejected — no off-site durability; R2 backups
  themselves pending; acceptable only as a dev/interim adapter).
- Storing URLs on aggregates (rejected — couples the domain to storage location,
  not reversible).
- A dedicated `Media` bounded-context module with `MediaAsset` aggregate(s) (rejected
  for MVP — dual-scope would force duplicated platform/tenant aggregates or a dirty
  scope-discriminator with nullable TenantId, against the strict platform/tenant
  split; Media has no business invariants justifying a context; revisit only if asset
  lifecycle grows).

## Consequences

Positive:
- Cheap (free-tier R2 / free FS dev; no CDN cost) and safe (private, scope-enforced,
  CSP unchanged, Article II honoured).
- Domain is storage-agnostic; R2-vs-FS and through-app-vs-CDN are reversible.
- Unblocks #1166 design without waiting on R2 provisioning (FS adapter for dev).

Trade-offs:
- Through-app serving uses app bandwidth (no CDN) — accepted until performance needs
  it; mitigated by the port.
- Provisioning R2 (Cloudflare token scope) becomes the gating task for the durable
  path; FS interim data is **not** durable and must not hold production media.
- `img-src` must NOT be broadened while serving is through-app — guard test.
- **No `MediaAsset` record (MVP) — recorded limitations:** without a tracked asset
  index there is (a) no orphan GC — deleting/replacing an owner's `MediaRef` leaves
  residual bytes in the store; (b) no dedup/re-variant path; (c) right-to-erasure
  residue — deleting an owner does not delete its bytes (privacy-and-compliance /
  Article II). Accepted for the low-volume single-studio MVP. **Revisit trigger:**
  the first of — meaningful media volume, or the first deletion/GDPR-erasure
  requirement on media — promotes a tracked `Media` module (non-disruptive behind
  `IMediaStore`).

Follow-ups (epic #1166) — added after architecture review:
- Make the §3 isolation contract real: owner-resolution + `TenantScopeGuard` at
  `GET /media/{ref}`; non-enumerable keys.
- Cross-tenant **and** tenant↔platform media-isolation integration tests
  (persistence-strategy "verify tenant isolation in code and tests").
- `tests/Architecture` guard: `FlowOS.Media` must not back-reference any
  `src/Modules/*` and must hold no business invariants (mirrors `PlatformScopeInvariantTests`).
- `MediaRef` variant addressing as a bounded enum/constant set (not free-form strings).
- Reconcile complete: `persistence-strategy.md` §Media Storage aligned (port name,
  adapters, no-MediaAsset-MVP).

## Follow-ups (epic #1166)
- Gating task: resolve Cloudflare token scope + provision the private R2 bucket.
- `IMediaStore` + `MediaRef`; `FilesystemMediaStore` (dev) and `R2MediaStore`.
- Through-app `GET /media/{ref}` with owner/tenant scope enforcement; CSP guard test.
- On-upload variant generation (original + thumbnail).
