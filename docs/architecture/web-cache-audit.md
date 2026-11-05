# Web layer cache audit

Audit for #9384 (owner request, team chat 2026-11-03: the menu and the other pages open too slowly; check that the caches are used correctly and applied where they should be). **Read this before adding a cache, a `Cache-Control`, or an output-cache policy in `src/Web`.** Measured 2026-11-05; the numbers say where, and none of them is a promise about a later build (see AGENTS.md → *Evidence*).

## The rule these sites are held to

A cached value must never cross a tenant or a person (the tenancy invariant), must not outlive the write that should change it by more than its stated lifetime, and a bounded cache must be bounded by something the caller cannot choose. Every row below says which of the three it satisfies and what proves it.

## Every cache site

| Site | Keys on | Lifetime | Evicted by | Tenant / actor isolation | Verdict |
|---|---|---|---|---|---|
| Output cache `tenant-products` → `GET /products` (`Caching/TenantReadCachePolicy`) | the caller's `tenant_id` claim + the full query | 60 s | expiry only | proven: `OutputCacheTenantIsolationTests` — another tenant and an anonymous caller are not served the entry (#9553) | **fixed**; staleness: see finding 2 |
| Output cache `tenant-schedule` → `GET /schedule` | same | 30 s | expiry only | same | **fixed**; staleness: see finding 2 |
| Output cache `sitemap` → `/sitemap.xml` | the request host | 15 min | expiry only | anonymous by design; one answer per host | sound |
| `GeoSuggestionCache` (`Geo/`) | the normalised query string | 6 h, 5 000 entries (own `MemoryCache`, `CompactionPercentage` 0.2) | expiry / size | holds public geocoder suggestions, no tenant or person data | sound |
| `EmbedFrameAncestors` | `embed-frame-ancestors:<lower-case slug>` | 30 s, 2 000 entries (own `MemoryCache`) | expiry | public data about a studio's allowed sites; the key is normalised once for write and read (a refusal is cached as a sentinel) | sound |
| `SuspendedCircuitHubFilter` (shared `IMemoryCache`) | `("suspended-circuit", tenantId)` | 5 s | expiry | keyed by tenant | sound; the shared cache is unbounded but the key space is tenants, not caller strings |
| `MonobankPublicKeyCache` | a hash of the merchant token | the process, with a 1-minute re-fetch cooldown on `Invalidate` | `Invalidate` on a bad signature | one entry per merchant token, never the token itself | sound |
| `ShellSpaceNameState` | one tenant per circuit (scoped) | the circuit | `Invalidate()` — nothing calls it | the read re-runs when the tenant differs | sound; stale only after a rename, and no UI path renames a space |
| `FirstRunNudgeLedger` (#9555) | `(actor, facet)` | 6 h, 50 000 entries (own `MemoryCache`) | expiry / size | a boolean per person and facet, no tenant data | sound; a lost entry costs one idempotent attempt |
| Service worker cache `flowos-shell-v1-<assetId>` | the asset id (`AssetVersion`: FNV of the build version and the bytes of `css/ js/ icons/ fonts/` and a few top files) | until the id changes | the `activate` handler deletes every other `flowos-shell-*` cache; sign-out posts `CLEAR_CACHES` | holds a fixed, tenant-agnostic static allowlist and never a page or an API answer (`service-worker.js` header) | sound; see finding 3 |
| Static files `/embed/v1/*` | the path | `max-age=300` | expiry | public loader | sound |
| `WorkerHeartbeatRegistry` | worker name | the process | — | operational counters, not a data cache | n/a |

## Findings

1. **Fixed (#9553): the output cache sat in front of authentication.** `UseOutputCache()` ran before `UseAuthentication()`, so `ctx.User` was anonymous when the key was built (`tenant=anon` for everyone) and the cache also sat ahead of authorization — a cached `GET /products` or `/schedule` answered another tenant and an anonymous caller. Reproduced on the real pipeline, then fixed by moving the middleware after authorization and replacing the two policies with `TenantReadCachePolicy`. **The default output-cache policy never caches an authenticated request**, so a named policy built on it is dead for a signed-in user (or, as here, wrong); a policy for an authenticated read must say so explicitly.
2. **Open: a write does not evict the two output-cache entries.** `POST /products` and `POST /schedule` are on the same groups and nothing tags or evicts the cached `GET`, so a studio that creates a product or a class reads the old list for up to 60 s / 30 s. Nothing in the pages was found reading those two GETs on a hot path — the cost of the stale window is small, the benefit of the cache is unmeasured. The decision (tag the entries and evict on the write, or drop the cache) is the owner's; it is not made here.
3. **Measured on the stand, no defect reproduced.** The issue's observation (the `?v=` id unchanged across a deploy while `app.css` changed) could not be reproduced: on staging the id went `50663f42` (2026-11-03) → `087f5d9c` → `056602c2` (2026-11-05, across two deploys), the controlling worker's `v` equalled the page's, no worker was waiting, `updateViaCache` was `imports`, and the HTML is `no-cache,no-store` / `DYNAMIC`. What was measured and is a real gap:
   - the origin sets no `Cache-Control` on the two scripts linked by a plain path, and the edge gave them `max-age=14400` — `/_framework/blazor.web.js` was a `HIT` with an `age` of ~1 hour, `/service-worker.js?v=…` a `HIT`, `/service-worker.js` a `MISS` — so a runtime or worker that changed in a deploy can be served as the old one for up to four hours. **Fixed here:** `UnversionedScripts` marks both `no-cache` (revalidate against the origin's ETag; a 304 when unchanged). The versioned `?v=` assets are deliberately untouched: their URL is their version.
   - `GET /css/app.css?v=<anything>` is answered 200 and cached per query value at the edge (a `MISS` for `deadbeef`): a caller can make the edge store one entry per made-up version. Content is identical, so this is waste, not a leak.
   Not measured: whether the incident's id really stayed the same (a stale HTML response is the one explanation left, and the HTML is not cached at either layer today).
4. **Where a cache is missing, named:** a page load runs every page's data reads twice — once for the HTML and once when the circuit starts — and nothing carries state between them (`PersistentComponentState` is used only on the error page). Persisting the calendar's and the feed's items is not cheap (about 25 polymorphic `IEventFeedItem` records, some holding services), and turning prerender off would delay first paint (about 0.5 s with it, about 1.3 s without, on staging), so this is left as measured: 70 SQL commands in the HTML pass and the same 70 in the circuit for one `/calendar` load on the dev seed.

## What was changed because of this audit (each with its number)

| PR | Change | Before → after |
|---|---|---|
| #9553 | output cache after authorization, keyed by tenant | another tenant / anonymous served the entry → not served (test) |
| #9555 | `FirstRunNudgeLedger`: the first-run nudges are requested once per person and facet | ~20 notification SQL commands and a thrown `DuplicateRequest` per `/calendar` load → 10 on the first load after a restart, 0 after |
| #9558 | the calendar and the feed read the three followed legs only when a booking could use them | `follow_edges` 20 → 6, `follow_blocks` 12 → 3, non-notification SQL ~92 → 54 per full `/calendar` load |
| this change | `no-cache` on `service-worker.js` and `/_framework/blazor.web.js` | edge `max-age=14400` → revalidate on every use (measured on staging after the deploy; see the PR) |

The menu itself (tap → rows) measured 150 ms warm and about 400 ms cold on staging at 1920 px with 7 ms of network round trip; it is not slow server-side on a fast link. 390 px and a slow link were not measured.

## How to keep it true

- A new output-cache policy for an authenticated read: use `TenantReadCachePolicy` (or say in the policy why not), register `UseOutputCache()` after `UseAuthorization()`, and add the isolation case to `OutputCacheTenantIsolationTests`.
- A new in-process cache: its own bounded `MemoryCache` when any part of the key comes from a caller (`GeoSuggestionCache`, `EmbedFrameAncestors`, `FirstRunNudgeLedger`), a tenant or person in the key whenever the value is tenant or person data, and a row in the table above.
- A new script linked by a plain path (no `?v=`): add it to `UnversionedScripts`, or give it a versioned URL.
