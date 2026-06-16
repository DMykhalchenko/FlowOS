# Media Capability

- Trace ID: TRC-MEDIA-001
- Status: Active (MVP)
- Related: ADR-0011 (storage & serving), DEC-038, DEC-032 (owner-scoped), ADR-0008 (R2)

## What this is

Media is a **cross-cutting infrastructure capability, not a bounded context** (ADR-0011 §6).
It stores and serves bytes plus technical validation; it holds **no business invariants**.
Avatars, product images, content images, and (downstream) the aura all reuse it.

## Shape

- **`MediaRef`** (value object — `BuildingBlocks.Domain.Media`): an opaque, non-enumerable
  key with no storage-location coupling. A pure addressing primitive, held **inline on the
  owning aggregate**, so the asset's scope is inherited from its owner (platform-scoped for
  avatars, tenant-scoped for product images — DEC-032).
- **`MediaVariant`** (bounded enum — `BuildingBlocks.Domain.Media`): `Original` + `Thumbnail`.
  A rendition is addressed by pairing a `MediaRef` with a variant at the store boundary.
- **`FlowOS.Media`** (infra library, `src/Media/FlowOS.Media` — **not** a `src/Modules/*`
  module):
  - `IMediaStore` — the port: put/get a rendition, delete an asset, by opaque key.
  - `FilesystemMediaStore` — dev/interim adapter (not the durable production path).
    `R2MediaStore` (private R2) is the durable target, added behind the same port later.
  - `MediaUploadPolicy` — upload validation (max size + allowed content types).
  - `IMediaVariantGenerator` — the on-upload variant-generation port.
  - `MediaUploadService` — validate → generate variants → store, returning a `MediaRef`.
  - `MediaScope` — the owner scope (tenant/platform) tagged into the opaque key
    (`{t|p}.{ownerId:N}.{random:N}`), so serving can derive scope without a
    `MediaAsset` index. The random component keeps the key non-enumerable.
  - `MediaAccessPolicy` — the serving isolation contract: tenant media is readable only
    within its tenant; platform media (avatars) is platform-global and readable by any
    authenticated caller. A mismatch denies; the endpoint maps a denial to 404.
- **Serving** (`src/Web/FlowOS.Web/Media`): `GET /media/{ref}` (auth-required) parses the
  scope from the key, enforces `MediaAccessPolicy`, then streams the rendition from
  `IMediaStore`. It returns **raw** status codes (404/403/401) — excluded from the app's
  HTML error-page redirect — so an `<img>` fails cleanly. **CSP stays `img-src 'self'`**
  (guarded by `MediaCspImgSrcGuardTests`); serving is through-app, no public origin.

## Consumers

- **Shop `Product` image** (tenant-scoped, #1183) — the first real consumer. `Product` holds a
  nullable `MediaRef` inline (EF value-converted to an `image_ref` string column; no nav/FK).
  `POST /products/{id}/image` uploads via `MediaUploadService` (tenant-scoped key) and sets the
  ref; `GET /media/{ref}` serves it; a foreign tenant gets 404. Platform avatars/profiles are
  deferred to the Facet Identity track (#1175) to avoid overlap.

## MVP limitations (recorded)

- **No real thumbnail resizing yet.** `PassthroughMediaVariantGenerator` produces the
  `Thumbnail` rendition by reusing the original bytes — the variant is **addressable** but
  not actually downscaled. Real pixel-resizing drops in behind `IMediaVariantGenerator`
  with the R2/serving work; no caller change.
- **No `MediaAsset` record / lifecycle** (ADR-0011): no orphan GC, no dedup, no
  erasure of residual bytes. Accepted for the low-volume single-studio MVP.

## Boundaries (guarded)

- `FlowOS.Media` must **not** back-reference any `src/Modules/*` and must hold **no business
  invariants** — enforced by `tests/Architecture` (`MediaCapabilityBoundaryTests`).
- Storage location stays out of the domain: aggregates hold `MediaRef`, never a URL.
