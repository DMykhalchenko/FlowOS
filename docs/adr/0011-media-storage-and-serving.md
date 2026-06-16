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

**2. Storage target — Cloudflare R2, private bucket, free-tier (cheap + safe).**
- Durable, off-site, free-tier; **private** (not public, no CDN exposure) because
  serving is through-app (below). The Filesystem adapter is interim/dev only and is
  explicitly **not** the durable production path.

**3. Serving — through-app, `GET /media/{ref}` (cheap + safe).**
- The app streams from the store and **enforces owner/tenant scope** on every read.
- **CSP stays `img-src 'self'`** — no public bucket, no signed-URL/CDN origin to
  allow. This keeps media non-extractable (Article II — no data-as-asset).
- A future move to direct-CDN/signed-URL serving (for performance) is a localized
  change behind the same port (adapter + one CSP origin), not a redesign — deferred
  until performance demands it.

**4. Variants — generated on upload (cheap + predictable).**
- A small fixed set (e.g. original + thumbnail) produced at upload time and
  addressed by `MediaRef` variant; no on-demand transform infra.

**5. Ownership scope mirrors the owner (DEC-032).**
- Platform-scoped media (avatars on PractitionerProfile/StudentProfile) vs
  tenant-scoped media (Shop product images); enforced at the reference + repository
  layer and at the serving endpoint.

## Considered Options

- Direct public-bucket / CDN serving (rejected for MVP — public exposure + CSP
  loosening; not "safe"; revisit for performance behind the port).
- Filesystem as the durable target (rejected — no off-site durability; R2 backups
  themselves pending; acceptable only as a dev/interim adapter).
- Storing URLs on aggregates (rejected — couples the domain to storage location,
  not reversible).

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

## Follow-ups (epic #1166)
- Gating task: resolve Cloudflare token scope + provision the private R2 bucket.
- `IMediaStore` + `MediaRef`; `FilesystemMediaStore` (dev) and `R2MediaStore`.
- Through-app `GET /media/{ref}` with owner/tenant scope enforcement; CSP guard test.
- On-upload variant generation (original + thumbnail).
