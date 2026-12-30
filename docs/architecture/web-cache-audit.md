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
| Linked scripts, styles and icons `?v=<token of the file>` (`AssetVersion.Of`, `Caching/VersionedAssetCacheControl`, #13884) | the path and the version in the query | a year, `immutable`, only when the version is that of the file this process serves; any other version of a known file is `no-cache` | a new version is a new address | public files | sound |
| Static files `/embed/v1/*` | the path | `max-age=300` | expiry | public loader | sound |
| `WorkerHeartbeatRegistry` | worker name | the process | — | operational counters, not a data cache | n/a |

## Findings

1. **Fixed (#9553): the output cache sat in front of authentication.** `UseOutputCache()` ran before `UseAuthentication()`, so `ctx.User` was anonymous when the key was built (`tenant=anon` for everyone) and the cache also sat ahead of authorization — a cached `GET /products` or `/schedule` answered another tenant and an anonymous caller. Reproduced on the real pipeline, then fixed by moving the middleware after authorization and replacing the two policies with `TenantReadCachePolicy`. **The default output-cache policy never caches an authenticated request**, so a named policy built on it is dead for a signed-in user (or, as here, wrong); a policy for an authenticated read must say so explicitly.
2. **Open: a write does not evict the two output-cache entries.** `POST /products` and `POST /schedule` are on the same groups and nothing tags or evicts the cached `GET`, so a studio that creates a product or a class reads the old list for up to 60 s / 30 s. Nothing in the pages was found reading those two GETs on a hot path — the cost of the stale window is small, the benefit of the cache is unmeasured. The decision (tag the entries and evict on the write, or drop the cache) is the owner's; it is not made here.
3. **Measured on the stand, no defect reproduced.** The issue's observation (the `?v=` id unchanged across a deploy while `app.css` changed) could not be reproduced: on staging the id went `50663f42` (2026-11-03) → `087f5d9c` → `056602c2` (2026-11-05, across two deploys), the controlling worker's `v` equalled the page's, no worker was waiting, `updateViaCache` was `imports`, and the HTML is `no-cache,no-store` / `DYNAMIC`. What was measured and is a real gap:
   - the origin sets no `Cache-Control` on the two scripts linked by a plain path, and the edge gave them `max-age=14400` — `/_framework/blazor.web.js` was a `HIT` with an `age` of ~1 hour, `/service-worker.js?v=…` a `HIT`, `/service-worker.js` a `MISS` — so a runtime or worker that changed in a deploy can be served as the old one for up to four hours. **Fixed here:** `UnversionedScripts` marks both `no-cache` (revalidate against the origin's ETag; a 304 when unchanged). The versioned `?v=` assets were left untouched then; #13884 gave them a rule of their own (the table above).
   - `GET /css/app.css?v=<anything>` is answered 200 and cached per query value at the edge (a `MISS` for `deadbeef`): a caller can make the edge store one entry per made-up version. Content is identical, so this is waste, not a leak. **Since #13884** such an answer is `no-cache`, so the edge revalidates it instead of keeping it for four hours.
   **After the fix was deployed (#9561, measured on staging 2026-11-05):** the edge now revalidates both scripts against the origin's ETag (`cf-cache-status: REVALIDATED`, no `age`; before, a `HIT` with `age` 3878–5667 s). **But the `Cache-Control` the browser receives is still `max-age=14400`**: Cloudflare's *Browser Cache TTL* setting rewrites the header of a cacheable response on its way out, whatever the origin said — so a browser can still keep `blazor.web.js` for four hours after a runtime change. `/service-worker.js` is not affected in practice (a browser fetches the worker script itself past its HTTP cache: `updateViaCache` is `imports`, measured). **The remaining step is a Cloudflare setting, not code: set Browser Cache TTL to «Respect Existing Headers», or add a Cache Rule for `/_framework/*` and `/service-worker.js`.** It is the owner's call; nothing in this repository can change it. The asset id also moved on the next deploy (`994e620d` → `c8806e3d`) with the worker, its cache name and the page agreeing.
   Not measured: whether the incident's id really stayed the same (a stale HTML response is the one explanation left, and the HTML is not cached at either layer today).
4. **Where a cache is missing, named:** a page load runs every page's data reads twice — once for the HTML and once when the circuit starts — and nothing carries state between them (`PersistentComponentState` is used only on the error page). Persisting the calendar's and the feed's items is not cheap (about 25 polymorphic `IEventFeedItem` records, some holding services), and turning prerender off would delay first paint (about 0.5 s with it, about 1.3 s without, on staging), so this is left as measured: 70 SQL commands in the HTML pass and the same 70 in the circuit for one `/calendar` load on the dev seed.

## What was changed because of this audit (each with its number)

| PR | Change | Before → after |
|---|---|---|
| #9553 | output cache after authorization, keyed by tenant | another tenant / anonymous served the entry → not served (test) |
| #9555 | `FirstRunNudgeLedger`: the first-run nudges are requested once per person and facet | ~20 notification SQL commands and a thrown `DuplicateRequest` per `/calendar` load → 10 on the first load after a restart, 0 after |
| #9558 | the calendar and the feed read the three followed legs only when a booking could use them | `follow_edges` 20 → 6, `follow_blocks` 12 → 3, non-notification SQL ~92 → 54 per full `/calendar` load |
| #9561 | `no-cache` on `service-worker.js` and `/_framework/blazor.web.js` | edge: a `HIT` with `age` 3878–5667 s → `REVALIDATED` with no `age` (staging, 2026-11-05, before and after the deploy). Browser-facing `Cache-Control` unchanged at `max-age=14400` — see finding 3 |
| #9571 | one log line per menu open: every awaited step of the load timed, the slowest named | the slowest step was a guess → named: `facts`, 21–37 of 27–49 ms (above) |

## Baseline on staging

Host `staging.mykhalchenko.org`, the owner's signed-in account (a Host with a demo studio), read in the in-app browser with a real viewport at 390 × 844 (DPR 2) and 1440 × 900, 2026-11-05, after layers 1–3 and #9561 were deployed. Every page figure is the browser's own Navigation Timing for one **full page load** (a new HTML request and a new circuit), milliseconds from the start of the navigation: `ttfb` is the first byte of the HTML, `dcl` is DOMContentLoaded, `load` is the load event. Two consecutive loads per route, run 1 then run 2 (the second reuses the HTTP cache; neither has a warm circuit). Paint timings were not readable in the pane (FCP/LCP came back 0) and are not claimed.

| route | 390 px: ttfb · dcl · load (run 1 / run 2) | 1440 px: ttfb · dcl · load (run 1 / run 2) |
|---|---|---|
| `/me/feed` | 197·275·501 / 229·258·546 | — / 283·312·520 |
| `/calendar` | 391·426·682 / 274·313·508 | 300·332·567 / 353·381·615 |
| `/practitioner/students` | 444·588·696 / 200·233·457 | 187·261·455 / 257·283·454 |
| `/settings` | 193·228·417 / 131·161·421 | 259·283·477 / 134·164·356 |
| halls — `/me/feed?group=host-leases` | 162·197·443 / 161·200·398 | 135·159·378 / 143·168·398 |

**The menu** (tap on «Меню» → the dialog drawn → the rows settled, a mutation observer, the last change quiet for 400 ms):
- 390 px, the bottom sheet (390 px wide): cold 105 ms drawn, 332 ms settled; three warm taps 78–82 ms drawn, 123–138 ms settled.
- 1440 px, the panel (840 px wide): 72–80 ms drawn, 104–114 ms settled over three taps.
- Earlier, 1920 px, desktop Chrome: 76–130 ms drawn, 149–407 ms settled (first tap slowest).

So the menu is not slow on a fast link at any of the three widths: about a tenth of a second warm, a third of a second on the first open, and a page is usable (`load`) in about 0.4–0.7 s. The slow-feeling part is the full page load: the HTML (first byte 130–440 ms) is followed by the circuit starting (about 130 ms for the connection handshake at 1920 px) and the page's own script, and every page's data reads run twice (finding 4).

**The menu load, step by step (what the server spent).** From layer 6 (#9571): one log line per committed open (`Launcher sheet load took … slowest …: …` and `Menu facts read took …`), read on staging with `ssh flowos podman logs flowos_web_1` after seven consecutive taps on «Меню» in one live circuit, 2026-11-05 (the owner's account, a Host with a demo studio, 977 px wide). Whole milliseconds, range over the seven opens:

| step of `LauncherSheet.LoadAsync` | ms |
|---|---|
| roles · facet · holds · space-name | 0 (the authorization answers and the space's name are memoised per circuit) |
| groups | 3–7 |
| profile | 1–2 |
| counts | 2–4 |
| **facts** (`MenuFactsReader`) | **21–37, the slowest step in all seven (median 32 of a median 41)** |
| **the whole server-side load** | **27–49 (median 41)** |

Inside `facts`, seven reads run one after another, none dominating: `teacher-classes` 5–8, `space-today` 4–9, `space-leases` 2–6, `enrollments` 2–6, `teacher-rent` 2–5, `space-halls` 1–5, `teacher-leases` 3–4 — each a single indexed read of 1–9 ms, 21–37 in all.

**What that says.** The slowest step is named: `facts`, about three quarters of a server-side load that takes about 40 ms. It is made of seven small sequential reads, so the one knob is to run them together (each reader opens its own DI scope, ADR-0014, so they can) — that would bring `facts` down from about 30 ms to about the slowest single read, about 9 ms: a saving of roughly 20 ms. Against the ~125 ms the tap takes to settle at 390 px on the same stand (above), the server load is about a third; the other ~85 ms is the round trip, the render of the sheet and its script, which this log does not see. That is a modest gain for a change in the menu's read path, so **it is not made here — it is the owner's call whether 20 ms warrants it.** The two sets of numbers were read in the same session but not on the same taps.

**The load is also a trace** (layer 7, #9572): a root span and one child per step, named by its lap, so the Npgsql spans of the reads nest under the step that ran them in the Aspire dashboard (staging, gated by Cloudflare Access and a browser token) and in Tempo (production). Whether the nesting shows in a real backend was not seen — only a unit test with a stand-in source proves it.

**Corrections to what was reported earlier in this work.**
- The first server-render timings quoted for «halls» and «students» (`/halls`, `/students`, 19 kB each) were of the not-found page: neither is a route. The real ones are `/practitioner/students` and the «Зали» key's `/me/feed?group=host-leases`, measured above.
- Staging latency before and after each fix is **not** claimed: the three code layers are counted exactly in SQL commands on the dev server (see the table above), and one signed-in account on a fast link is too noisy to resolve a saving of 20–40 commands of about 1 ms each.
- Not measured: a slow or mobile network (the round trip here was about 7 ms), a cold server, any other account or studio.

## How to keep it true

- A new output-cache policy for an authenticated read: use `TenantReadCachePolicy` (or say in the policy why not), register `UseOutputCache()` after `UseAuthorization()`, and add the isolation case to `OutputCacheTenantIsolationTests`.
- A new in-process cache: its own bounded `MemoryCache` when any part of the key comes from a caller (`GeoSuggestionCache`, `EmbedFrameAncestors`, `FirstRunNudgeLedger`), a tenant or person in the key whenever the value is tenant or person data, and a row in the table above.
- A new script linked by a plain path (no `?v=`): add it to `UnversionedScripts`, or give it a versioned URL.
- A versioned link takes `AssetVersion.Of("<path>")` or `AssetVersion.OfScript("<name>")` of the file it names, never `AssetVersion.Current`: that is the version of the whole build, kept for the service worker (`sw-register.js`), and it makes the address change on every release. A file outside `css/ js/ icons/ fonts/` also needs a line in `AssetVersionStamp`; `EveryVersionedLinkOfThePage_IsPinnedForAYear` fails without it.
