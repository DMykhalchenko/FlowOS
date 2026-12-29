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
- **`MediaVariant`** (bounded enum — `BuildingBlocks.Domain.Media`): `Original` plus the resized `Thumbnail` (320 px), `Small` (480), `Medium` (960) and `Large` (1600). Persisted by ordinal: append only.
  A rendition is addressed by pairing a `MediaRef` with a variant at the store boundary.
- **`FlowOS.Media`** (infra library, `src/Media/FlowOS.Media` — **not** a `src/Modules/*`
  module):
  - `IMediaStore` — the port: put/get a rendition, delete an asset, by opaque key.
  - `FilesystemMediaStore` — dev/interim adapter (not the durable production path).
  - `R2MediaStore` — durable target: a **private** Cloudflare R2 bucket (S3-compatible,
    AWSSDK.S3), served through-app (no public/CDN origin, CSP unchanged). Behind the same
    `IMediaStore` port — selecting it is a one-line config change.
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

- **Shop `Product` image** (public key of the space, `ForPublicTenant`; #1183, #13784) — the first real consumer. `Product` holds a
  nullable `MediaRef` inline (EF value-converted to an `image_ref` string column; no nav/FK).
  `POST /products/{id}/image` uploads via `MediaUploadService` and sets the
  ref; `GET /media/{ref}` serves it to anyone, because `/s/{slug}/shop` is public. Platform avatars/profiles are
  deferred to the Facet Identity track (#1175) to avoid overlap.

- **Photo of a teacher without an account** (`StudioInstructor.AvatarUrl`) — the same public key: the space's page shows it.
- **Photos uploaded under the private key before #13784** — `PublicPagePhotoRepublishWorker` copies the file under the
  public key, then points the row at the copy. The store addresses a file by its full key, so changing the prefix in the
  row alone would lose the file. The private copy is left in the store.
- **A face or a logo that does not load** — `js/photo-fallback.js` draws the initials given in `data-initials`; every
  `<img>` that shows a person or a space carries the attribute (empty when the initials already stand under the photo).

## Storage configuration

The adapter is chosen by `Media:Store` (`AddMediaCapability`):

- `filesystem` (default) — `Media:Filesystem:RootPath`. Dev/interim only.
- `r2` — durable. Requires `Media:R2:ServiceUrl`, `Media:R2:BucketName`,
  `Media:R2:AccessKeyId`, `Media:R2:SecretAccessKey`. **Credentials come from the
  environment / secret store, never the repo.** The bucket must be **private**.

**Gated follow-up (#1182):** the `R2MediaStore` adapter and wiring exist, but the private
R2 bucket is **not yet provisioned** (Cloudflare token scope pending — see deploy-infra
state). Until then `Media:Store` stays `filesystem`; flipping to `r2` and a deployed
put/get/delete smoke test are the remaining steps once the bucket exists. The adapter is
unit-tested (request/response mapping) but has no end-to-end test until provisioning.

## MVP limitations (recorded)

- **Renditions are real WebP downscales (#9972).** `SkiaMediaVariantGenerator` (SkiaSharp, MIT)
  renders each width in `MediaRenditions` at upload and never upscales; an undecodable file keeps
  only its original. A photo uploaded before this existed has only its original, so
  `MediaVariantResolver` renders a missing variant once on first read, stores it, and serves the
  original when no rendition applies. `GET /media/{ref}` sends `Cache-Control` by scope: public
  assets `public, max-age=31536000, immutable` (a key is never reused), tenant assets `private`.
  A public asset erased from the store can stay in a CDN for up to a year.
- **No `MediaAsset` record / lifecycle** (ADR-0011): no orphan GC, no dedup, no
  erasure of residual bytes. Accepted for the low-volume single-studio MVP.

## Boundaries (guarded)

- `FlowOS.Media` must **not** back-reference any `src/Modules/*` and must hold **no business
  invariants** — enforced by `tests/Architecture` (`MediaCapabilityBoundaryTests`).
- Storage location stays out of the domain: aggregates hold `MediaRef`, never a URL.
