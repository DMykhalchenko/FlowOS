# SEO, Analytics, and Attribution

Trace IDs: TRC-SEO-001, TRC-ANALYTICS-001
Related: #340

## Purpose

Define the growth architecture for FlowOS public properties and tenant public pages: search indexing (SEO), web analytics, attribution, and conversion measurement. This is **growth/marketing** analytics — distinct from the in-product **business** reporting owned by `reporting-and-analytics.md` (studio dashboards/metrics). The public-page SEO *UX* is owned by `docs/ui/blueprints/public-storefront-discovery-ux.md`; this document owns the strategy and the platform plumbing.

## Boundaries

- Growth analytics (visitors, funnels, attribution) is separate from studio business reporting (`reporting-and-analytics.md`) and from platform billing/revenue reporting (`docs/ui/blueprints/billing-subscription-ux.md`).
- Tenant data isolation holds: cross-tenant visitor data is never combined; per-tenant public properties are measured within their own scope where applicable.
- All third-party tags load **only after** the matching cookie consent is granted (consent owned by `docs/ui/blueprints/privacy-consent-legal-ux.md`); no analytics/marketing script runs pre-consent.

## SEO Architecture

- **Indexing model:** public pages (platform marketing + tenant storefronts/content) are indexable; authenticated app routes are excluded. Canonical URLs follow the tenant public-namespace slug structure (`content-hub-ux-blueprint.md`).
- **Sitemap:** `/sitemap.xml` is generated **per request** from the live public surface — one flat
  `urlset`, no per-tenant sections and no regeneration step, so there is nothing to invalidate on a
  content change. What it advertises, and the predicate behind each enumeration, is ratified in
  `docs/ui/page-canon.md` §6 (#3726). A studio appears only if the public catalog would also list it:
  the listability rule lives in one place and both surfaces read it, because an opt-in honoured by one
  public surface of two is not an opt-in.
- **Robots:** a robots policy allows public pages and disallows app/admin/auth paths
  (`/admin/`, `/api/`, `/account/`, `/s/*/book/`) and points crawlers at the sitemap. **Per-tenant
  indexing opt-out is NOT implemented** — `RobotsTxtEndpoints` reads no tenant setting; the sitemap's
  listability predicate is the only thing that currently keeps a studio out of search.
  **What production serves is not only this file** (measured 2026-11-09,
  `docs/operations/visibility-baseline-2026-11.md` §2.7): the CDN prepends a managed block that
  disallows the AI crawlers wholesale, and `RobotsTxtEndpointTests` cannot see it.
- **Structured data:** offerings expose schema.org markup (Organization/LocalBusiness, Service, Event) so they are eligible for rich results.
- **Social previews:** public/shareable URLs carry Open Graph + Twitter card metadata for branded link previews (shareable-link UX in `public-storefront-discovery-ux.md`).
- **Webmaster tools:** Google Search Console and Bing Webmaster Tools both hold a verified `flowos.in.ua` resource with the sitemap submitted (state in *Implementation Status* below).

## Analytics Architecture

- **Tagging:** a single tag layer (Google Tag Manager) loads GA4 and any marketing tags, gated behind consent. GTM/GA4 IDs are configuration, not hard-coded.
- **Consent-aware:** tags initialize in a denied-by-default consent state and upgrade only for the categories the visitor accepted (Consent Mode pattern); essential measurement never carries personal identifiers without consent.
- **Tenant context:** public-page analytics tag the active tenant so a studio can see its own public-property metrics without seeing others'.
- **No PII leakage:** never send emails, tokens, tenant secrets, or raw identifiers to analytics; follow data minimization (`privacy-and-compliance.md`).

## Conversion Events

### The plan of events (DEC-332 / D40-A4, #7608)

**One plan, checked against the code both ways:** `EventPlanFidelityGuardTests` (`tests/Architecture`) reads the table
between the two markers below and every emitter under `src/Web/FlowOS.Web` (`data-track-event`, `data-track-click`,
`data-track-view`, `?fos_evt=`, `track('…')`), and fails when an event is emitted but not planned or planned but not
emitted, or when a parameter is not named in the table or looks like personal data. **Consent:** every row is the
`analytics` category — GTM, and with it everything below, loads only after the analytics consent (*Consent gate*); no
row is a marketing (advertising) tag. **Personal data:** no parameter carries a name, phone, e-mail, person id or
`TraceId` (DEC-332 item 1); a public slug is allowed. `bring_flowos_submit` carries the role and **not the city**: the
city is free text a visitor types, so it may carry anything, and the no-personal-data rule wins over D40-A4's
«роль, город».

<!-- event-plan:start -->
| Event | Where | Parameters | Trigger | GA4 key event |
|---|---|---|---|---|
| `landing_cta` | `/`: the hero keys «Почати безкоштовно» and «Знайти заняття»; the key of each role screen | `cta` (`start`, `find`), `place` (`hero`, `teacher`, `space`, `student`) | click | no |
| `role_section_view` | `/`: a role screen reaching the middle band of the screen, once per page load | `role` (`teacher`, `space`, `student`) | view | no |
| `pricing_view` | `/pricing`, once per page load | — | state | no |
| `catalog_filter` | `/practitioners`: the city chips (phone), «Онлайн», «Є місця сьогодні», «Зали погодинно», the conditions pills, the clear keys | `filter` (`city`, `online`, `today`, `rental`, `conditions`, `clear`) | click | no |
| `catalog_card_open` | `/practitioners`: a card's cover or its page link | `kind` (`practitioner`, `space`), `slug` (the public `/p` or `/s` slug) | click | no |
| `bring_flowos_submit` | `/bring-flowos`: the address after an application was saved | `role` (`owner`, `teacher`, `student`) | `?fos_evt=` | yes |
| `sign_in_start` | the sign-in keys of the public header, its menu and footer (`LandingLayout`), the sign-in keys of the `/pricing` tiers, the two keys under the `/practitioners` feed | `place` (`header`, `menu`, `footer`, `pricing`, `catalog`), `intent` (`teach`, `host`) where the key carries one, `tier` (`student`, `free`, `pro`) on `/pricing` | click | yes |
| `generate_lead` | `/bring-flowos?done=1`, unless the server already counted it (#11962) | `source` (`conversion_form`) | state; server-side for a consented visitor | yes |
| `signup_complete` | the first screen after an account is created (#11954) | `intent` (`teach`, `host`, `learn`) | `?fos_evt=`; server-side for a consented visitor | yes |
| `cta_click` | `/guides`, `/guides/{slug}` (*Guide events*) | `guide`, `cta` (`find_class`, `start_free`, `add_space`) | click | no |
| `video_start` | `/guides/{slug}`, the first play of a clip | `guide`, `clip` | `track('…')` | no |
| `video_complete` | `/guides/{slug}`, the first end of a clip | `guide`, `clip` | `track('…')` | no |
| `workspace_tile_open` | «Меню» of the app, `route_kind = app` (the exception below) | `facet`, `tile` | click | no |
<!-- event-plan:end -->

**Triggers:** *state* is `[data-track-event]`, *click* is `[data-track-click]`, *view* is `[data-track-view]` (#7608: an
`IntersectionObserver` over the middle band of the screen, once per state and page load — a render is not a view, the
three role screens are all rendered at once), `?fos_evt=` is a server redirect (*Emission mechanism*). **The GTM side lives
outside the repository:** a GA4 event tag per row and, for `bring_flowos_submit` and `sign_in_start`, a key event
(DEC-332 item 6). A new row without its tag reaches the dataLayer and stops there (*GA4 event tags* below).

**Not in the plan, on purpose:** `view_storefront`, `begin_booking` and `complete_booking` left the tag layer (DEC-331 K2,
#7607; `GtmTagLayerGuardTests` keeps them out). `start_trial` / `subscribe`, the plan funnel this section used to list,
have no surface that emits them (*Coverage audit*, `PricingPage`): they enter the plan with the surface that sends them.

### Guide events (#12020, #12036)

The guide pages (`/guides/*`) and the `/guides` hub are marketing routes, so they carry the container.
They push three events. All three are funnel signals, not conversions, and none is a key event:

| Event | Params | Fired by |
|---|---|---|
| `cta_click` | `guide` (a slug, or `guides` on the hub), `cta` (`find_class`, `start_free`, `add_space`) | a key marked `data-track-click="cta_click"`: the role card of a guide, the shelf keys of the hub |
| `video_start` | `guide`, `clip` | `guide-video.js`, the first time a clip plays |
| `video_complete` | `guide`, `clip` | `guide-video.js`, the first time a clip reaches its end |

`guide`, `clip` and `cta` are registered as event-scoped custom dimensions on both properties (see
*GA4 / GTM Topology*).

### Emission mechanism (#2636)

Events are pushed to `window.dataLayer` via `window.flowosAnalytics.track(name, params)` (`wwwroot/js/gtm-loader.js`). Two declarative triggers, both structural (never keyed on localized text), so a surface emits without inline script (CSP):

- **`[data-track-event="<name>"]`** on a rendered element — fired once when it appears (initial scan + a `MutationObserver`, so it works for both static-SSR pages and interactive Blazor states that render after a circuit update). Optional `data-track-*` attributes become event params. Since #11958 it is once per STATE, not per element: the key is the event, its params and the address (`pathname` + `search`), once per page load, so the prerendered node and the node the circuit draws in its place count once; and on a load whose navigation type is `reload` or `back_forward` the markers already in the document are recorded and not sent (a return to a success page is not a second conversion).
- **`?fos_evt=<name>`** on a URL — for server-side redirects that can't render a marker on the landing page (registration → the disciplines gate). Fired once, then stripped from the URL so a refresh can't re-fire. Event parameters ride beside it as `fos_ep_<param>=<value>` and are stripped with it. The first is `signup_complete`'s `intent` (`teach`/`host`/`learn`, #6673), which replaced the never-read `source=practitioner-directory` marker.

Current emitters (after DEC-331 K2, #7607): `generate_lead` (`Public/ConversionFormPage` success), `signup_complete` (the first redirect of every door that creates an account — the phone code, Google/Facebook with their phone step, Telegram, a guest booking a studio-less class — through `Account/SignupCompleteEvent`, with `intent` since #6673; #11954. A first screen under `/s`, `/p`, `/pages` (a studio's content pages, #12645), `/help`, `/embed`, `/gift` or `/b` loads no tag, so the marker is left off there, and a guest who registers on a studio's own booking page is not counted by the tag layer) and `workspace_tile_open` (the owner's documented exception, below). `view_storefront`, `begin_booking` and `complete_booking` are **no longer emitted** by any surface (`/s`, `/p`, the booking, the shop, the classes): their markers were removed, and `GtmTagLayerGuardTests.TheAppEvents_AreNotEmittedByAnySurface` fails the build if one comes back.

- **`[data-track-click="<name>"]` (#6275)** — a third trigger, for a repeatable INTERACTION rather than a one-time state marker. `[data-track-event]` fires once per element by design (a rendered state — "booking succeeded" does not happen twice for the same booking); a tile the operator opens five times in one visit must count five times, which the once-per-element dedup would silently collapse to one. Delegated on `document` (capture phase), so a Blazor-rendered element needs only the attribute — no `MutationObserver` wiring, since delegation sees the click regardless of when the node arrived. Never calls `preventDefault`; the element's own `href`/`onclick` is untouched. Optional `data-track-click-*` attributes become event params, same convention as `data-track-*` above.

### In-product measurement, not a growth conversion (#6275, epic #6263 — boundary exception)

**`workspace_tile_open`** (params: `facet`, `tile`) is the one deliberate exception to this document's own boundary statement above ("growth/marketing analytics… distinct from in-product business reporting"): the launcher grid (the `/me/workspace` page until #6368, the dock's «Меню» sheet since) is an authenticated app surface, not a public property, and this event measures internal usage, not a funnel conversion. It reuses this document's mechanism (dataLayer, consent-gated, no PII) because that pipe already exists and stands up a before/after GA4 comparison faster than a second measurement stack would — epic #6263's own DoD asks specifically for this comparison. It is **not** part of the Conversion Events taxonomy table above and carries no expectation of staying stable indefinitely: revisit removing it once #6263's baseline/comparison window has closed, the same way a feature flag gets retired after its rollout.

**Where the baseline is actually measured: PRODUCTION, not staging (owner ruling, 2026-09-25/26).** Staging auto-deploys on every merge to `main`; production is promoted manually, on a separate schedule the owner controls. So a merge here does **not** put this event in front of real GA4 traffic — only a **prod promotion** does, and epic #6263's folds (#6267–#6269) reach prod on their own promotion schedule, independent of this PR's merge. **The before/after comparison is only valid if this event's prod promotion happens in the SAME promotion as the folds, or an earlier one** — a promotion that ships the folds without this event first would burn the "before" window with no way to recover it (there is no re-running the past). Whoever promotes #6263's folds to prod must confirm this event already shipped, or ships it in the same promotion.

### Coverage audit (#5627, 2026-09-14)

Every public studio/practitioner surface (`src/Web/FlowOS.Web/Components/Pages/Public/`), the event(s) it emits today, and the one the taxonomy above says it should:

| Surface | Route | Emits today | Should emit |
|---|---|---|---|
| `StudioPublicHomePage` | `/s/{Slug}` | nothing — `view_storefront` removed (DEC-331 K2, #7607) | none: no GTM on `/s` ✅ |
| `StudioClassesPage` | `/s/{Slug}/classes` | nothing — `view_storefront` removed (DEC-331 K2, #7607) | none: no GTM on `/s` ✅ |
| `StudioShopPage` | `/s/{Slug}/shop` | nothing — `view_storefront` removed (DEC-331 K2, #7607) | none: no GTM on `/s` ✅ |
| `PractitionerPublicProfilePage` | `/p/{Slug}` | nothing — `view_storefront` removed (DEC-331 K2, #7607) | none: no GTM on `/p` ✅ |
| `BookingPage` | `/s/{Slug}/book/{SlotId}` | nothing — `begin_booking` and `complete_booking` removed (DEC-331 K2, #7607) | none: the funnel is counted by the server (`EventRollup`, `PaymentFunnelRollup`) ✅ |
| `MembershipPurchasePage` | `/s/{Slug}/buy/{PlanId}` | nothing | **gap** — a membership purchase completing is a conversion with no taxonomy event to name it. `complete_booking` is the wrong name (this is not a booking) and inventing an ad-hoc one violates this task's own DoD item 3. Needs a taxonomy decision (new event, e.g. `complete_purchase` with a `kind` param) before it can be wired — not done in this pass. |
| `ConversionFormPage` | `/bring-flowos` | `generate_lead` | unchanged ✅ |
| `PricingPage` | `/pricing` | nothing | `start_trial` / `subscribe` per the taxonomy, but the CTA leaves the page (free tier → `/account/sign-in`, paid tier → `/bring-flowos`, neither carrying a plan reference) before anything completes — the funnel's landing side isn't wired anywhere yet. Out of scope for a studio-pages task; tracked as a taxonomy/platform-funnel gap, not fixed here. |
| `PractitionerDirectoryPage` | `/practitioners` | nothing | arguably `view_storefront` (a directory listing, not an offering page) — taxonomy doesn't clearly cover a list surface; left unwired rather than guessing. |
| `ContactsPage`, `FeedbackPage`, `LegalDocumentPage`, `DataDeletionPage`, `PublicContentPage`, `PlatformContentPublicPage` | various | nothing | none of these are conversion surfaces per the taxonomy — no gap. |

**Emission defect — fixed (2026-09-14, [FlowOS#5661](https://github.com/DMykhalchenko/FlowOS/issues/5661)); the markers it describes are gone since DEC-331 K2 (#7607), kept here as the reason a marker must never render in prerendered HTML.** Measured live on a local dev
server: `blazor.web.js` prerenders every page (a full server round-trip whose response already
contains any `[data-track-event]` a surface renders synchronously — `view_storefront` on page load
included, not just interaction-triggered markers), then reconnects the interactive circuit as a
separate component instance and swaps in its own render — replacing the prerendered element with one
that carries no `data-tracked` marker, so `gtm-loader.js`'s per-element dedup fires the SAME visit's
event twice. Confirmed for `view_storefront`, the pre-existing `begin_booking`
(`Public/BookingPage`), and — found live while verifying the fix, not named in the original report —
`complete_booking`'s two OTHER render paths: the `Returned` state (a return-from-checkout redirect)
and the `Success` state when `TryResumeOwedPaymentAsync` resolves it from `OnParametersSetAsync` on
page load (an already-held seat whose payment was refused, e.g. a demo tenant's LiqPay credential) —
both page-load renders, not the click-driven `ConfirmAsync` success path, which was never affected.
Two JS-side fixes were attempted first and both failed under direct testing: a wall-clock recency
window silently drops a genuine repeat of the same event name landing inside the window (e.g. two
different slots' `begin_booking` opened in quick succession via Blazor's in-place route
reparameterization — same script instance, no reload); an occurrence-position counter ("suppress the
2nd-ever occurrence of a key") was then shown, by directly forcing a third/fourth synthetic occurrence
in the same browser session, to ALSO misfire — the prerender/reconnect duplicate does not happen on
every page load, so "the 2nd occurrence" is not a reliable proxy for "the reconnect echo" either.
Shipping either as verified would have been the exact failure mode this repo's own Evidence section
warns about.

**The actual fix is Razor-side, as anticipated here**: every affected marker now renders conditionally
on a private `_interactive` field, set `true` (with a `StateHasChanged()`) only from
`OnAfterRender(firstRender: true)` — which never runs during prerender — so the marker is absent from
the prerendered HTML entirely rather than present-then-swapped. `gtm-loader.js`'s `MutationObserver`
was widened (`attributes: true`, `attributeFilter: ['data-track-event']`) alongside the existing
`childList` watch, because the marker's *second* appearance is now a plain attribute addition on the
SAME DOM node (the interactive circuit's own first render, then a follow-up render once
`_interactive` flips), not a node swap. Verified live against a local dev server (`FLOWOS_SEED_PROFILE=demo`,
`/s/demo-stand/classes` and `/s/demo-stand/book/{slotId}`): `window.dataLayer` carries exactly one
entry per event across `view_storefront`, `begin_booking`, and `complete_booking`, including on a hard
reload (full prerender+reconnect cycle) and on the `TryResumeOwedPaymentAsync` page-load path.

**The same echo came back on `/bring-flowos?done=1` (#11958, measured on staging 2026-12-02):** `ConversionFormPage` renders its `generate_lead` marker in the prerender, so `window.dataLayer` held two `generate_lead` per success page and a reload added a third. Fixed in `gtm-loader.js` rather than per page, and deliberately unlike the two rejected attempts above: the key is not a time window and not an occurrence position but the STATE — event, params and address — within one page load. Two different slots opened in place differ by address, so they still count twice; only the same state drawn twice is one. `GtmLoaderMarkerTests` (ClientScripts) runs the shipped file: prerender + circuit redraw → 1, reload and back/forward → 0, a different state later → counted (the control); against the previous loader the first three are red.

**Server-side conversions for visitors who consented (#11962, layer 1).** `signup_complete` and `generate_lead` are counted from the server through the GA4 Measurement Protocol when three things hold: the stand has `Analytics:Ga4:MeasurementId` (public, in `appsettings.<Stand>.json`) and `Analytics:Ga4:ApiSecret` (the stand's secret store only), the `flowos-consent` cookie grants analytics, and the browser carries a `_ga` cookie. The request only queues the event (`IServerConversions.TryCount` → `Ga4ConversionQueue`); `Ga4ConversionWorker` posts it with `client_id` from `_ga`, `session_id` from `_ga_<stream>` (both `GS1` and `GS2` formats) so it joins the session that brought the visitor, and `consent.ad_user_data` / `ad_personalization` from the marketing choice. When the server counted, the browser marker is left off (`SignupCompleteEvent.ForNewAccount` returns the address clean; `/bring-flowos?done=1&counted=1` renders no `data-track-event`), so a conversion counts once. Without the secret, without consent or without `_ga`, nothing about the visitor leaves the server and the browser path counts as before. Payments are not counted: the server-side `purchase` of a completed online payment (#11962 layer 2) was removed on 12.12.2026 (#12752, owner decision, D40) — a payment made to a space or a teacher is theirs and does not go to FlowOS GA4. FlowOS's own subscription sales are counted (#12756): a paid hosted checkout of a buyer who accepted analytics raises `SubscriptionCheckoutPaid`, sent as `purchase` with the order's random part as `transaction_id`; the visitor is kept on the subscription only until the checkout is paid. A renewal charge and an invoice settled by hand are not counted. Guest booking `/events/{id}/book` and `/invite/{token}` carry no container.

**Payment conversion (DoD item 3, not implemented in this pass).** Owner ruling (2026-09-14, issue #5627): server-side, via Measurement Protocol — a client-side hit on the success page loses every visitor who closed the tab after paying at the bank, which is a meaningful share of the LiqPay/Monobank redirect flow. That mechanism decision is settled; the attribution design it needs is not, and both open pieces are genuinely blocking, not busywork:

- **No GA4 Measurement ID / API Secret exist in config yet** (`appsettings.*.json` only carries `Analytics:Gtm:ContainerId`, no `Analytics:Ga4:*`). The measurement ids themselves now exist — see *GA4 / GTM Topology* below — but no API secret has been created. Measurement Protocol calls need both, per environment, before anything can be verified — this task's own DoD item 4 (GA4 DebugView on staging) is unreachable without them.
- **Client-session attribution has no carrier today.** GA4 MP needs the visitor's `client_id` (confirmed live on staging: consent → GTM load → a working `_ga` cookie, 2026-09-14) to attribute the conversion to the session that actually converted, rather than opening a phantom new one. Nothing currently threads a value from the browser through to where `PaymentCompleted`/`MonobankPaymentCompleted` drain from the outbox (`src/Web/FlowOS.Web/Payments/*OnPaymentCompletedHandler.cs` — see `MembershipGrantOnSettlementHandler` for the established outbox-consumer shape this would follow). The candidate carrier is the `Order` aggregate (every checkout rail creates one via `Order.Create`) picking up a `GaClientId` alongside `ClientId`, read from the `_ga` cookie at checkout time — but that is a Payments-domain change (new field, migration, three call sites) that deserves its own review rather than landing inside an instrumentation task's diff.

Recorded here rather than silently built or silently skipped, per this doc's own contract for the row below.

**Consent gate.** `dataLayer.push` is always safe — it is a plain array append. GTM is loaded (and therefore any event delivered to GA4) **only after** the visitor grants analytics consent (`flowos:consent-changed`, from the consent banner #3340); before that, events queue in `dataLayer` and are never sent. Default is denied (Consent Mode).

## Crawl budget and the cache headers of public HTML (#9980)

Subject: the application at this commit; production was **not** touched (read-only rule). The production observation this answers — «about 25 anonymous GETs in a minute from one address drew 429; every public page answers `no-cache, no-store`» — is
`docs/operations/visibility-baseline-2026-11.md` §2.4, G10.

### Which layer limits

| Question | Answer | How known |
|---|---|---|
| Does the **application** limit public HTML? | **No.** Its limits are *named* policies attached to endpoint groups: `anonymous` (60 / minute / address) on the `/public/{tenantSlug}` API groups and `/studios`; tight per-address caps on forms, OTP and sign-in doors (`conversion`, `feedback`, `booking-phone-otp-*`, `booking-guest-register`, `geo-*`, `account-*`, `telegram-signin`). No page, no `/sitemap.xml`, no `/robots.txt` carries one, and no `GlobalLimiter` is set. The key everywhere is the client address, read from `CF-Connecting-IP` first (the tunnel hides the real one). | `Security/SecurityExtensions.cs` (`AddFlowOsRateLimiting`), `NoGlobalRateLimiterGuardTests` |
| What does a crawler-shaped request get from the application? | 200. 150 GETs in a row with a Googlebot `User-Agent` over `/`, `/practitioners`, `/p/{slug}` all answered 200 (local dev server, and as an integration test through the whole pipeline). | `PublicSurfaceExistenceMiddlewareTests.APublicPageBurstThatIsCrawlerShaped_IsNeverRateLimitedByTheApplication` |
| So who answered **429 at ~25 a minute**? | **Not the application** — its only per-address browsing budget is 60 / minute and it is not on pages. By elimination it is the edge (Cloudflare: a rate-limiting rule, or a bot rule). The edge's key and budget are a dashboard setting nobody in this repository can read. | inference, stated as one |
| Is a verified search crawler exempt at the edge? | **Unknown from here.** | owner list below |

**Owner, in the Cloudflare dashboard (the application cannot do this):** (1) Security → WAF → Rate limiting rules: is there a rule matching all paths, and what are its expression, characteristics (IP?) and threshold; if so, scope it to exclude the known-bot
category (`cf.client.bot`) or the sitemap's paths. (2) Security → Bots: Bot Fight Mode / Super Bot Fight Mode — «verified bots» must be *allowed*, not challenged. (3) Re-run the 25-requests-a-minute probe against `/s/syntez` after the change, with a
Googlebot `User-Agent` (an exemption keyed on verified bot status will *not* apply to a spoofed one, so a 429 there is expected and is not a failure). The sitemap is 32 URLs today.

### Caching public HTML — decision: **deliberately none, for now**

Measured on the local dev server: every public page (`/`, `/practitioners`, `/p/{slug}`) answers `Cache-Control: no-cache, no-store, max-age=0` + `Pragma: no-cache` **and sets the `.AspNetCore.Antiforgery.*` cookie**; `/sitemap.xml` and `/robots.txt`
carry no cache header. The pair (the header and an antiforgery cookie on an anonymous GET) is what ASP.NET Core does when a response renders an antiforgery token, so the no-store is a consequence of the token, not a chosen policy.

Why it stays: (1) a response that sets a cookie must not be shared by an intermediary, so a public cache needs the token off anonymous renders first; (2) the same URL renders differently for a signed-in viewer (the owner of a page sees the draft
banner), so a shared cache would also need a `Vary`/bypass on the session cookie — exactly the cross-viewer leak #9553 found and fixed on the output cache; (3) a search crawler does not need it: Google revalidates with its own schedule and the page is fast (HTML
generated in tens of milliseconds locally). What would reopen it: measured crawl stats showing the server, not the 429, is the bottleneck. Then the order is: no antiforgery token on an anonymous render of a public page, a `Vary`-safe short public cache
(`s-maxage` of minutes) on anonymous requests only, and a test that a signed-in request is never served from it.

## GA4 second read after DEC-331 (#9981 c, 2026-11-10)

**What was read.** The production GA4 property, **read-only**, in the owner's browser (Danylo, with the owner). Nothing was changed in GA4, GTM or Cloudflare. The question (baseline §2.3): are app routes still arriving in GA4 after DEC-331 limited the tag layer to the public marketing and legal routes?

| Window | `page_view` | App routes that still arrive | Events |
|---|---|---|---|
| **2026-10-21 – 11-09** (starts after #7606 closed on 14.10) | 211 | `/calendar` 34, `/me/feed` 32, `/admin/schedule/new` 9, `/me/notifications` 5 | `workspace_tile_open` 1 (an app event); `view_storefront` 23 and `begin_booking` 5 arrive, **from the public `/s` pages, so legitimate** |
| **2026-11-02 – 11-09** (second window, to exclude «not yet deployed») | — | `/me/feed` 4, `/calendar` 2 | — |

**Reading.** App routes keep arriving **after** the ruling reached production, so this is a real leak, not a deployment lag. `view_storefront` and `begin_booking` still arrive and are correct (they come from `/s`).

**Hypothesis — not verified.** The server does not render the GTM loader on app routes (`App.razor`: `ShowAnalytics`, `AnalyticsRoutes`). But `gtm-loader.js` loads GTM once after consent and **nothing unloads it**: it has no route filter and no teardown. A visitor who reaches the app from a public page by Blazor
*enhanced navigation* (for example `/practitioners` → `/me/feed`) keeps GTM on the page, and GA4's enhanced measurement («page changes based on browser history events») counts the history change as a `page_view` of the app route. This reading of the loader is from the code; the GA4 side of it is the hypothesis.

**How to verify (staging).** Click from `/practitioners` to `/me/feed` and watch the network for `collect`; then open `/me/feed` directly and compare. If the first sends `collect` and the second does not, the cause is confirmed and the fix is in the loader (stop GA4 from counting history changes on non-marketing routes — a `send_page_view: false` config with an explicit page_view only on public routes, or unload on leaving a public route).

**The audit of GA4 and GTM that followed (Danylo, owner's browser, read-only).**
- **The app routes come from the `prod` stream.** One GA4 property holds two streams, `staging` and `prod`; Pages split by Stream name puts `/calendar` 34, `/me/feed` 32 and `/admin/schedule/new` 9 entirely in `prod` — staging is not mixed into the figures.
- **The mechanism is stronger than a guess.** Enhanced measurement → Page views is **on** for the `prod` stream, and by default it counts browser-history changes. So after a Blazor enhanced navigation from a public page, GTM stays in the DOM and sends a `page_view` for `/me/feed`. (Still to be confirmed by the staging click test above.)
- **`workspace_tile_open` is not a leak but a documented exception (#6275) — and the owner has decided it stays.** It lives on «Меню», in the app, as an **explicit exception to DEC-331**. The rest of DEC-331 stands: no GTM on `/s`, `/p`, the booking and the widget.
- **The prod container did not «diverge» from staging — it was changed on purpose.** Versions 4–5 of 05.11 («D40: remove app event tags») removed `view_storefront`, `begin_booking`, `complete_booking` and `workspace_tile_open` from the prod container, per DEC-331. GA4 saw those events up to 05.11. On prod `/s/syntez`, `/s/syntez/classes`, `/p/…` and `/help` are served **without** `flowos-gtm-container`, and `/`, `/practitioners`, `/pricing`, `/contacts`, `/bring-flowos` **with** it (checked by fetching the HTML on prod). So the storefront events staying at zero in GA4 is correct: the source of bookings is counted by the server (#10026), not by the browser.

**What the fix does (bug FlowOS#10029).** App routes must not send `page_view`, and `workspace_tile_open` must reach GA4 from «Меню». The path: GTM loads on app routes too, after consent; before `gtm.js` the page puts `route_kind: 'marketing' | 'app'` into the dataLayer (and again on each navigation); the Google tag sends `page_view` only when `route_kind` is `marketing`, and `workspace_tile_open` is the only tag that fires on `app`.
The list of marketing routes stays **one list, in code** (`AnalyticsRoutes`), with no copy in GTM. Acceptance: opening `/me/feed` directly and reaching it by a click from `/practitioners` both give no `collect` with `en=page_view`; `/s`, `/p`, the booking and the widget still carry no container. The GTM part (the tag, the page_view condition) is done in the owner's browser once the code is on staging.

**Filed:** FlowOS#10029 (bug). The two KPI readings (30 and 90 days, 2026-12-09 and 2027-02-07) are layers of #9981 and are written into the baseline file, the last one carrying `Closes #9981`.

## Attribution Model

- **First-touch + last-touch** captured via UTM parameters and referrer on entry, persisted for the session and through to conversion (signup/booking/subscribe).
- Attribution data is stored with the converting record where it has business value (e.g. which campaign drove a signup) within consent limits.
- **One shape for every entry point (#7256, owner ruling 2026-10-10): `AttributionInfo`** — the five `utm_*` values and the referring host, nothing else. A link from a map listing or a social profile (#7231) reaches a public page and is captured first-touch by `attribution.js`; the booking page reads it over JS interop and its scriptless guest door reads the same value from the `flowos-attribution` cookie; the embeddable booking widget (ADR-0024) has no first-party storage, so it takes the `utm_*` its loader copied from the studio's page and names the studio's declared site as the referring host. All three end in `Booking.Attribution`.
- **A widget hand-off is a touch (#7263).** When the widget sends the visitor to the full booking page (required prepayment, a phone it cannot tie to one account), its link carries the frame's `utm_*` and `fos_ref=<the studio's declared site>`, and `attribution.js` captures them like any other landing — `fos_ref` stands in for the referring host, because FlowOS pages answer `Referrer-Policy: no-referrer` and the frame can never be one. A real cross-site referrer wins over it; an earlier first touch wins over both.
- **Two carriers, kept in step (#7265).** The first touch lives in `localStorage` and in the `flowos-attribution` cookie; a circuit reads the first over JS interop, a scriptless door reads the second. `attribution.js` restores the cookie on any page load where the stored value has none — cookies are cleared, and expire, independently of storage, and a door that reads only the cookie would otherwise record nothing.
- **Every value is bounded where it is captured**: `AttributionInfo.Capture` trims, drops control characters and cuts each field to 120 characters, for every caller. The input is a URL or a cookie a visitor controls.
- **Who sees it.** The class's host and teacher, on the booking's own row in the sign-up list (`EventDetail` → *The row*): the source and the campaign, or the referring host. **The aggregate (#9981, layer 1):** `GetFirstTouchBookingCountsQuery` returns new bookings per week (the Monday, UTC) by first-touch channel — counts only, no booking, person, tenant or slot in the answer. `Tenant` null is the platform-wide read an operator gets; a tenant id narrows it to that studio's own bookings. The operator's view of it (a block on `/platform/metrics`) waits for its board.
- **The channel (#9981).** `AttributionChannelClassifier` reads the stored first touch as `Direct · Organic · Maps · Social · Widget · Qr · Campaign · Referral`, computed on read and never persisted. A tag the owner wrote (`utm_*`) speaks for itself and is read first; only a link with **no tag** is judged by its referring host, and that is the rule behind the baseline's number: *a search-engine host and no campaign tag → Organic* (visibility baseline §2.3 — GA4's «organic» credits a returning signed-in visitor to the last non-direct source and is not an acquisition count; this is one per booking row, first touch). A google link that carries a newsletter tag is the newsletter. The host lists are the definition and each is pinned by a test.
- Funnel measurement chains the conversion events above (storefront → begin_booking → complete_booking; landing → signup → subscribe) for drop-off analysis.

## Tenant Discovery Considerations

- Tenant storefronts are individually indexable and shareable so a studio can be found directly; the platform aggregates discovery without forcing tenants into a marketplace (scope guard: no full marketplace per project constraints).

## Implementation Status

| Task | Status |
|---|---|
| Sitemap + robots generation | ✅ Done (#739) |
| Structured data (JSON-LD) and Open Graph on public pages | ✅ Done (#739, #740) |
| NAP consistency and GBP deep-link integration | ✅ Done (#741) |
| Consent-gated GTM/GA4 tag layer with Consent Mode | 🔧 Code shipped (#2636) — cookie-consent banner (#3340) + `gtm-loader.js` (loads GTM only post-consent, Consent Mode default-denied), container id per-env config. **Live GA4 DebugView / GTM Preview verification pending** (needs the published GTM container + GA4 property; staging carries `GTM-PD358J4X`). |
| Shared conversion-event taxonomy and funnel emission | 🔧 Code shipped (#2636, #5627) — taxonomy above emitted from booking (begin/complete), conversion-form (`generate_lead`), signup (`signup_complete`), and the four public storefront/profile surfaces (`view_storefront`, #5627). `start_trial`/`subscribe` still to wire (blocked on the platform funnel itself, not on tagging — see coverage audit). Payment conversion (server-side, per #5627's owner ruling) blocked on GA4 MP credentials + a client_id attribution carrier — see coverage audit. Live verification pending with the row above. |
| UTM/referrer attribution persisted to converting records | ✅ Done (#2634) — first-touch only; last-touch and the GTM/GA4 tag layer remain pending (#1314 siblings) |
| Search Console verification + sitemap submission | ✅ Done — `https://flowos.in.ua/` is a verified URL-prefix resource under the product's administrative Google account; sitemap submitted 2026-09-02. Linked to the GA4 prod stream on 2026-10-03 (#6935), which is what puts search queries into the GA4 reports. |
| Bing Webmaster verification + sitemap submission | 🔧 Verified 2026-09-14 by import from Search Console, sitemap submitted (#5628). **Re-check recorded 2026-12-30** (#13859): Bing had last read the sitemap on 2026-11-10 (33 URLs), had never crawled the home page and had received one IndexNow address in all (2026-11-13). The sitemap was submitted again and is now read as 93 URLs, the 93 addresses were submitted by hand, and the home page stands as "Discovered but not crawled"; **nothing is indexed yet**. Next look: about 2027-01-10. |
| IndexNow | ✅ A content page and a practitioner profile are announced when they are published (#5692). Everything else in the sitemap is announced by `IndexNowSitemapWorker` (#13859): hourly, an address (with its English version) goes out when it first appears and again when its `lastmod` moves, at most once a day; an address without a `lastmod` goes out once. What was accepted is kept in `platform.search_announcements`, so a refused submission is sent again on the next sweep. Off without `Seo__IndexNow__Key`. The key is public by design (the site serves it as a file); the owner reported it set on prod on 2026-11-11 (#10080), and it was not read back here. |

## GA4 / GTM Topology

What exists in the Google admin consoles, as configured on 2026-10-03 (#6935). None of these ids is a
secret — each is served to every visitor in the page source or in `gtm.js`.

| Stand | GTM container | GA4 property | Measurement ID |
|---|---|---|---|
| prod (`flowos.in.ua`) | `GTM-TG6KJGSG` | `flowos` | `G-K3JNS2C7KC` |
| staging | `GTM-PD358J4X` | `flowos-staging` | `G-SC3HPLQF37` |

- **Staging has its own property.** Until 2026-10-03 both stands were streams of the one `flowos`
  property, so staging clicks sat in the same reports as real visitors. The staging container (version
  4) now points every tag at `flowos-staging`. The old staging stream (`G-ZF8QT6F7GN`) is still present
  in the prod property and receives nothing; deleting a stream is permanent and is the owner's call.
- **Key events** on the prod property: `complete_booking`, `signup_complete`, `generate_lead`. They
  were registered by name, ahead of data — on that date prod had not yet received a single one of the
  taxonomy's custom events, so there was no row to star.
- **Unwanted referrals** on every stream: `pay.monobank.ua`, `liqpay.ua`. Without them a visitor
  returning from the bank's page opens a new session attributed to the bank, and the conversion is
  credited to the payment provider instead of the channel that brought the visitor.
- **Internal traffic:** one rule on the prod stream (`traffic_type=internal`, a single address — the
  value lives in the GA admin, not here) and the property's `Internal Traffic` exclude filter left in
  **Testing**. Testing labels the traffic without dropping it; switching the filter to Active is
  irreversible for the data it then excludes, so it waits until the label has been seen to match.
- **Consent settings:** both stands report all four consent signals active.
- **No Google Ads link** exists.
- **Guide events (2026-12-03):** both containers carry `DLV - guide`, `DLV - clip`, `DLV - cta`, a
  `CE - <event>` trigger and a `GA4 Event - <event>` tag for `cta_click`, `video_start` and
  `video_complete`, shaped like the existing event tags (staging version 9, prod version 7). The custom
  dimensions are `guide`/`clip`/`cta` on `flowos-staging` and `Guide`/`Clip`/`CTA` on `flowos`. On
  staging all three events reached Realtime with their parameters; prod was checked only for the
  published container version, with no hit sent, so that no test traffic enters its data.
- A third container (`GTM-MNPX794C`, in a duplicate GTM account) was never referenced by either stand
  and was moved to the trash on 2026-10-03.

**The Google tag diagnostic reads "Urgent — your website's security settings are blocking
measurement", and that is an accepted state, not a defect.** It names one directive: the image
directive lacks `https://www.googletagmanager.com`. What is blocked is GTM's own telemetry pixel
(`gtm.js` issues one `new Image` request to its `/a?` endpoint) — not GA4 collection, which goes over
fetch/beacon and is allowed by the fetch directive; prod recorded 4442 `page_view` events in the 28
days before 2026-10-03 with the pixel blocked throughout. The image directive is closed on purpose
(ADR-0011 — media non-extractability) and `MediaCspImgSrcGuardTests` holds it there, so widening it for
a diagnostic would be an ADR amendment, not a tagging fix.

**Open, with what blocks each:**

- *Explore funnel* (`view_storefront` → `begin_booking` → `complete_booking`): the step editor only
  offers events the property has received, and prod has received none of the three.
- *Measurement Protocol API secret*: not created — it is a secret that must go straight into the
  stand's secret store, and it is useless before the `client_id` carrier described under *Payment
  conversion* above exists.
- *Old staging stream* — see the bullets above.

See `docs/architecture/seo-geo-local-discovery-guide.md` for the SEO/structured-data implementation details.

## References

- `docs/architecture/reporting-and-analytics.md` (business reporting — distinct)
- `docs/architecture/privacy-and-compliance.md`
- `docs/architecture/search-strategy.md`
- `docs/ui/blueprints/public-storefront-discovery-ux.md`
- `docs/ui/blueprints/privacy-consent-legal-ux.md`
- `docs/ui/blueprints/settings-ux.md`
- `docs/ui/blueprints/packaging-pricing-entitlement-ux.md`

## D40 delta (DEC-331, DEC-332, owner 2026-10-13, #7604)

- **Routes.** GTM, `gtm-loader.js` and the cookie banner run **only on the public marketing routes** (`/`, `/pricing`, `/practitioners`, `/bring-flowos`, the legal pages, and — since #11359 — the public SEO families `/classes[/…]` and `/guides[/…]`, whose `/en` twin is the same root path) and only after the consent to analytics. They do **not** run in the app, on `/s`, `/p`, in the booking of a guest or in the widget; **`/embed/*` is excluded explicitly** (a framed page on a foreign site). A navigation inside the Blazor circuit that crosses the boundary (marketing ↔ everything else) is turned into a full document load by `AnalyticsBoundary` (#7606): a loaded GTM cannot be unloaded and its History Change trigger fires on `pushState`, so the only way to leave it is a new document. For the same reason a move between two marketing pages is a document load as well (#9582): Blazor pushes the new URL while `document.title` is still the previous page's, and the History Change `page_view` was recorded under that title. A change of `#anchor` or `?query` on the same path stays in the circuit.
- **Events.** `view_storefront`, `begin_booking`, `complete_booking` and `workspace_tile_open` leave the GTM layer; the product measurement stays in `EventRollup`/`PaymentFunnelRollup`. The start set of marketing events: `landing_cta`, `role_section_view`, `pricing_view`, `catalog_filter`, `catalog_card_open`, `bring_flowos_submit`, `sign_in_start`; conversions: `bring_flowos_submit`, `sign_in_start`.
- **No personal data** in the dataLayer (no name, phone, e-mail, person id, `TraceId`); the slug of a public space or teacher is allowed.
- **Attribution.** No GA identifier is passed into the app; the first-touch UTM attribution without personal data (`attribution.js`, `FlowOSUser.Attribution`, `BookingSource`, `WidgetAttribution`, `ConversionLead.Attribution`) stays.
- **The audit of the tags in the GTM container** is the owner's operational action.

## #10029 delta — the app carries the container, but not `page_view` (owner 2026-11-10)

- **Why.** GA4 still received `/calendar`, `/me/feed` and `/admin/schedule/new` from the `prod` stream (Enhanced measurement «Page views based on browser history» counts a History Change), and `workspace_tile_open` — the owner's explicit exception to DEC-331, kept on «Меню» — had no way to reach GA4 from the app.
- **What.** `AnalyticsRoutes.KindOf` gives every route one of three kinds: `marketing` (the list above), `app` (everything else), `none` (`/s`, `/p`, `/help`, the guest booking, `/embed/*`). `App.razor` renders `flowos-gtm-container` and `flowos-route-kind` on `marketing` and `app` — never on `none` — and the cookie notice on `marketing` only. `gtm-loader.js` pushes `{route_kind}` into the dataLayer **before** `gtm.js`. The list of marketing routes stays one list, in code; GTM holds no copy.
- **The kind holds for the document's life.** `AnalyticsBoundary` makes a change of kind (any pair of the three) a full document load, so inside one document `route_kind` cannot go stale, and an enhanced navigation within the app reaches GTM with `app` still set.
- **GTM side (the owner's, in the owner's browser, on staging first).** The Google tag's `page_view` fires only when `route_kind = marketing` (the History Change trigger included); `workspace_tile_open` is the only tag that fires on `app`. A visitor who never consented loads nothing: the notice is not shown in the app, the container loads only on a consent already stored.
- **GTM side — done 2026-11-10 (Danylo, owner's browser), staging `GTM-PD358J4X` v8 and prod `GTM-TG6KJGSG` v6, same settings in both.**
  - *Why a navigation inside the app sent `page_view`:* automatic events are set not by the GA4 stream (Enhanced measurement) but by the Google tag itself — «Configure tag settings → Manage automatic event detection» — and that setting overrides the stream. On both tags only «Page views» on page load is left; History change, scroll, outbound, form, video and download are off (owner's decision, 2026-11-10). Check: `gtag/js?id=G-…` returns `vtp_enableHistoryEvents:false`.
  - *Container contents:* `DLV - route_kind`; `LT - send_page_view` (`marketing` → true, the rest → false) as `send_page_view` of the Google tag; `History Change - marketing` → GA4 `page_view`; on prod `CE - workspace_tile_open` is back → GA4 `workspace_tile_open` with `facet` and `tile`.
  - *Measured on staging (network, `collect`):* a direct visit to `/me/feed` — 0 `collect`; `/me/feed` → `/calendar` by click — 0 `collect` (`gtm.historyChange` is in the dataLayer, so the navigation did happen); control: `/pricing` directly — 1 `page_view`, `/pricing` → `/offer` by click — 1 `page_view` on `/offer`, no duplicates.
  - *Measured on prod:* only the marketing page — `/practitioners` gives 1 `page_view`. The app cases were **not** checked on prod: the owner's browser has no sign-in there and none was made.
  - *Not done:* `workspace_tile_open` from «Меню» on desktop does not fire — the attribute is set only in the phone branch of `LauncherSheet`. The tag in GTM is ready, so the event flows once the code is fixed.

## GA4 event tags and the history `page_view` (2026-12-18)

- **Seven planned events had no tag.** `landing_cta`, `role_section_view`, `pricing_view`, `catalog_filter`,
  `catalog_card_open`, `bring_flowos_submit` and `sign_in_start` were emitted by the code and dropped by both
  containers. Each now has a `CE - <event>` trigger and a `GA4 Event - <event>` tag with the parameters of the table
  (`DLV - <param>`). Published as staging `GTM-PD358J4X` v10 and prod `GTM-TG6KJGSG` v8.
- **`GA4 Event - page_view (history, marketing)` is paused in both.** A move between two marketing pages is a document
  load (#9582), so the Google tag already counts it; the History Change trigger fired on the old document first and
  added views. Measured on staging before the pause: `/practitioners` → a `/p` page (no GTM there) sent two
  `page_view` for that address. After: none for a page without GTM, one for `/pricing`. **Consequence:** a `?query` or
  `#anchor` change on the same page (a catalog filter) is no longer a `page_view`; the filter is `catalog_filter`.
  Do not un-pause the tag while `AnalyticsBoundary` loads a new document for these moves.
- **GA4, both properties:** event-scoped dimensions `place`, `role`, `filter`, `kind`, `slug`, `tier` (on staging
  also `intent`); key events `sign_in_start` and `bring_flowos_submit`, without a default value.
- **Not verified:** `bring_flowos_submit` was not fired (it needs a submitted application), and on prod only the
  served `gtm.js` was read (version 8, all seven event names), no event was sent.

## D43 delta (DEC-340…DEC-343, owner 2026-10-13, #7630)

- **The mark of the entry point.** Every entry point the product produces appends `utm_source=<qr|button|widget|maps|tg|link|story>` and `utm_medium=flowos` (`story` — the sticker of a story, channel `Social`, #14115); there is no separate `src` field and `AttributionInfo` is not changed. A UTM the owner put into a link himself is the first touch and wins; the mark fills only the empty fields. No GA and no personal data (DEC-332).
- **Maps.** The link for the business card is `/s/{slug}?utm_source=maps`; `LocalBusiness` is added to the home `/s`; booking inside the maps is later (#7231).
- **The button on a site.** `/embed/*` has neither GTM nor the banner (DEC-331 item 4) — turning the widget on (#7258) follows #7606.
- **QR.** `Net.Codecrete.QrCodeGenerator` through `QrCodeSvg.Encode`; the QR of the link carries the mark `qr`.

## #12748 delta — the last non-direct touch, and attribution on a membership purchase (2026-12-12)

- **Two touches.** `Booking` and `MembershipPurchase` keep `Attribution` (first touch, unchanged meaning, what every channel count reads) and `LastTouch`.
- **What replaces the last touch:** a page load with any `utm_*`, or with a referrer from another site. A direct or in-app visit does not; neither does a return from a payment or sign-in host, or a referrer-only landing on `/account/*`. There is no expiry beyond the cookie's own 180 days.
- **Storage:** the same `flowos-attribution` cookie (`last` inside it) and a `flowos-last-touch` key in localStorage. No new cookie.
- **Widget:** the frame has no storage, so its own address is both touches. A move's replacement booking has no last touch; the counts skip it.
- **A direct link to a membership (#13717):** `/s/{slug}/buy/{planId}` sends a signed-out visitor to sign in before `attribution.js` runs, so it puts the visit's `utm_*` on the sign-in address, where the script stores them. `returnUrl` stays the plain address.
- **Counts for a studio's test:** `docs/operations/queries/paid-traffic-weekly-counts.sql`.

