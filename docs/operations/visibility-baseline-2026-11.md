# Visibility baseline — search, AI and local discovery (2026-11)

Trace ID: TRC-DISCOVERY-BASELINE-001
Related: TRC-DISCOVERY-SEO-001 (`seo-geo-discovery-guide.md`), TRC-SEO-001 / TRC-ANALYTICS-001
(`docs/architecture/seo-analytics-attribution.md`), DEC-139, epic #9970, task #9971
Status: measured 2026-11-09. Every number below names its subject, its source and its date; a number
without those three is not a result.

What this is: how `https://flowos.in.ua` (production) looks to a search engine, a map and an AI
assistant on 2026-11-09, what is missing between that and «a person who searches for a class finds a
FlowOS page», and the work that closes it. Docs only — nothing here was changed on production, in
Search Console, in GA4, in Bing Webmaster or in any business profile.

## 1. Owner decisions (2026-11-09)

| # | Question | Answer |
|---|---|---|
| Q1 | Let AI crawlers (GPTBot, ClaudeBot, PerplexityBot, Google-Extended) read public pages? | **Yes, public marketing and catalogue pages only.** Booking pages, personal links and everything behind sign-in stay closed; DEC-139 hiding holds. |
| Q2 | Geography | **All of Ukraine in the data; a catalogue page exists only where the threshold is met** (§4.2). Today that is Kyiv at most. |
| Q3 | Languages | **Ukrainian only.** No `hreflang`; English is a separate decision when an English interface exists. |
| Q4 | May the session read Search Console, Bing Webmaster and GA4 in the owner's browser? | **Yes, read only.** Done; nothing was changed or submitted. |
| Q5 | What does `llms.txt` list? | **The product and links to the catalogue.** No list of people or studios by name. |

Three more, asked after the measurement (2026-11-10):

| # | Question | Answer |
|---|---|---|
| Q6 | May a catalogue page be indexed when every class on it belongs to one space? | **Yes — the threshold of §4.3 is the whole rule.** Re-read against Search Console at 90 days. |
| Q7 | Where does a district come from? | **A fixed list per city; the space's owner picks it when entering the address.** A visible form change — it goes on the board with the catalogue (§4.6). |
| Q8 | Is `/classes` a marketing route in the sense of DEC-331 (GTM and the consent banner allowed)? | **Yes, as `/practitioners`.** The ruling extends DEC-331's route list; the decision-log entry is written with the first catalogue pull request (#9976), not here. |

## 2. Baseline

Subject of every row: production, `https://flowos.in.ua`, 2026-11-09 (UTC evening). «Crawler view»
means one `curl` with a Googlebot user agent and no JavaScript, HTML saved and parsed.

### 2.1 Search Console (Google) — read in the owner's browser

| Metric | Value | Source |
|---|---|---|
| Pages indexed | **11** | Page indexing report |
| Pages not indexed | **15**, three reasons | same |
| — blocked by robots.txt | 6 (five `/s/syntez/book/{id}`, `/account/sign-in`) | drilldown |
| — not found (404) | 1 (`/cdn-cgi/l/email-protection`, the CDN's e-mail obfuscation link) | drilldown |
| — discovered, not indexed (never crawled) | 8: `/data-deletion`, `/s/syntez`, `/s/syntez/classes`, the three `/pages/syntez/*`, `/p/…/pages/pro-zasnovnytsyu`, one more the report cut off | drilldown |
| Indexed URLs, by name | `/`, `/pricing`, `/practitioners`, `/bring-flowos`, `/feedback`, `/contacts`, `/privacy`, `/terms`, `/offer`, `/refund-policy`, `/p/marharyta-mykhalchenko` | drilldown |
| Sitemap | `/sitemap.xml`, submitted 2026-09-02, last read **2026-11-01**, status Success, **19** URLs discovered | Sitemaps report |
| Clicks / impressions / CTR / position, 28 days (11.10–07.11) | **3 / 102 / 2.9 % / 5.8** | Performance |
| Clicks / impressions / CTR / position, since data began (25.08–07.11) | **20 / 403 / 5 % / 5.9** | Performance |
| Queries, 28 days | 7 in total: `flow os` (9 impr.), `flowos` (17), `синтез` (14), `синтеза` (4), `сінтез` (2), `syntez` (1), **`йога студія київ` (2 impr., position 61)** | Performance → Queries |
| Queries, since 25.08 | 18 in total; top `синтез` (198 impr., 1 click). Non-brand ones seen: `yoga` (4, pos. 5), `йога на подолі` (2, pos. 1), `йога студія київ` | same |
| Pages, 28 days (impressions) | `/` 46, `/s/syntez` 45, `/pricing` 30, `/contacts` 10, `/terms` 7, `/bring-flowos` 3, `/practitioners` 2, `/privacy` 2, `/offer` 1, `/p/marharyta-mykhalchenko` 1 | Performance → Pages |
| Pages, since 25.08 | `/s/syntez` **334 impr., 10 clicks**; `/` 58 impr., 9 clicks; `/pricing` 30 / 1 | same |
| Core Web Vitals (field) | **no data** — «not enough usage in 90 days», phone and desktop | Core Web Vitals report |

Two things the table does not settle:

- **`/s/syntez` is listed as «discovered, not indexed» and yet has 45 impressions in 28 days.** The two
  reports disagree; the URL Inspection tool would settle it and was not reached (its deep link
  answered 404 in this session). Until it is read, «the studio page is indexed» is not established —
  only that it has been shown.
- **Non-brand demand is two impressions.** Brand = the product's or the studio's own name. Of 102
  impressions in 28 days, 100 are brand.

### 2.2 Bing Webmaster — read in the owner's browser

| Metric | Value |
|---|---|
| Clicks / impressions (default window) | **0 / 0** |
| Sitemap | `/sitemap.xml`, last read 2026-11-06, Success, 20 URLs discovered |
| Site Explorer (indexed URLs) | «No data available» |
| IndexNow | not set up — the page shows the «Get started» screen. Matches the code: no `Seo__IndexNow__Key` in any deploy configuration (#5628) |

### 2.3 GA4, production property — read in the owner's browser, 12.10–08.11

| Metric | Value |
|---|---|
| Sessions / users | 192 / 43 |
| `google / organic` sessions | **98** |
| `(direct)` 40 · `instagram / social` 37 · `ig / social` 9 · `pay.monobank.ua / referral` 5 | |
| Top pages by views | `/me/feed` 197, `/calendar` 196, `/me/notifications` 79, `/practitioners` 67, `/s/syntez` 48, `/account/sign-in` 30, `/` 25 |
| Events | `page_view` 768, `view_storefront` 94, `begin_booking` 21, `form_submit` 22 |

Read with the limits it has:

- **98 «organic» sessions against 3 Search Console clicks in the same four weeks.** GA4 credits a
  returning visitor's session to the last non-direct source, and its top pages are the signed-in app
  (`/me/feed`, `/calendar`). So GA4's organic number is mostly the same few people coming back, not
  new people arriving from search. **Search Console clicks are the acquisition number; GA4 organic
  sessions are not.**
- **The app's own routes are in GA4** (`/me/feed`, `/calendar`, `/admin/schedule/new`), and
  `view_storefront` / `begin_booking` still arrive. DEC-331 (D40, 2026-10-13) limits GTM to the public
  marketing routes. The window starts the day before that ruling, so this read cannot tell «not yet
  deployed» from «deployed and leaking» — it needs a second read on a window that starts after #7606
  reached production.
- `pay.monobank.ua` is still a referral source for 5 sessions although it is on the unwanted-referrals
  list (2026-10-03).

### 2.4 Crawler view of eight page types

All eight answer 200 with real content in the HTML — **prerender works; there is no empty Blazor
shell.** Every page has one `<title>`, a description, a self-canonical, `lang="uk"`, no `hreflang`, no
`noindex`. Response header on every page: `cache-control: no-cache, no-store`.

| Page | Text in HTML | JSON-LD in HTML | Notes |
|---|---|---|---|
| `/` | 12 073 chars, H1 present | **none** | no `Organization` / `WebSite` |
| `/practitioners` | 2 127 chars, cards with classes and prices | **none** | H1 is «Каталог»; no `og:image`; description generic |
| `/s/syntez` | 3 623 chars: address, 19 classes, prices | `LocalBusiness` (name, street, city, phone, `hasMap`), `ItemList` of 3 membership `Offer` | **two `<h1>`** (phone and desktop layouts both in the HTML); description «…заняття, викладачі, як нас знайти» — no discipline, no district |
| `/s/syntez/classes` | 1 707 chars | `LocalBusiness`, `BreadcrumbList`, `ItemList` of 5 `Service` + `Offer` | the same business described twice with a different `url` and no `@id` |
| `/p/myroslava` | 1 138 chars | `Person` (`knowsAbout`: "Hatha", "Dynamic", "Hot Yoga", "Yoga"), `BreadcrumbList` | two `<h1>`; `knowsAbout` in English on a Ukrainian page that shows «Хатха · Динамічна йога»; no image, no `worksFor`, no `sameAs`; description «незалежний практик на FlowOS» — no discipline, no city |
| `/s/syntez/book/{id}` | full | `Event` (name, start, end, status, attendance mode, organizer), `BreadcrumbList` | **the page is `Disallow`ed in robots.txt**, so this is markup Google never reads; `Event` has no `location`, `offers`, `performer`, `image` |
| `/help`, `/help/book-a-class` | 310 / 914 chars | **none** | `/help` has no `<h1>` and the description «Оберіть статтю ліворуч.» |
| `/pages/syntez/tsiny` | 446 chars | **none** | `<title>` is «Ціни» — no studio, no city |

schema.org validator (validator.schema.org, fetched the live URL): `/s/syntez` — `LocalBusiness`,
`ItemList`: 0 errors, 0 warnings; `/p/myroslava` — `Person`, `BreadcrumbList`: 0 errors, 0 warnings.
That validates the vocabulary, not eligibility: Google's `Event` rich result requires `location`,
which the page does not emit. Google's Rich Results Test was not run.

Other statuses, same method:

| Request | Answer | Reading |
|---|---|---|
| `/s/{unknown}`, `/p/{unknown}` | **404** + `noindex` | correct |
| `/classes`, `/classes/kyiv/yoga`, `/llms.txt` — any unknown route | **302 → `/error/404`, which answers 200** | soft 404 |
| `/help/{unknown}` | **200**, body «Такої статті немає», no `noindex` | soft 404 |
| `/discover` | 302 → `/practitioners` | temporary redirect for a permanent move |
| `www.flowos.in.ua` | 301 → apex | correct |
| a burst of ~25 requests in a minute | **429** | a rate limit a crawler can hit; not characterised further |

### 2.5 Page weight on a phone — PageSpeed Insights (Lighthouse, mobile, one lab run each)

| Page | Perf. | SEO | LCP | CLS | Total transfer | Flagged |
|---|---|---|---|---|---|---|
| `/` | 65 | 100 | 5.7 s | 0 | — | render-blocking requests, cache lifetimes, unminified CSS/JS |
| `/practitioners` | 59 | 100 | **49.2 s** | 0 | **12.5 MB** | image delivery (2.8 MB saving), cache lifetimes |
| `/s/syntez` | **34** | 100 | **65.1 s** | **2** | **25.1 MB** | image delivery (5.1 MB saving), layout shift, touch targets, contrast |

Second measurement, different instrument (`curl`, same day): the studio's hero image is **3 213 664
bytes** of JPEG, a teacher's card photo **2 834 145 bytes**; both are served as uploaded, with no
`Cache-Control` and `cf-cache-status: DYNAMIC` (the CDN stores neither). The hero `<img>` carries no
`loading`, `width`/`height`, `srcset`; it appears twice in the HTML (phone and desktop). So the lab
number has a cause that does not depend on the lab.

Lighthouse also reports «`llms.txt` does not follow recommendations» on all three — it is now an audited
item; `/llms.txt` answers the soft 404 above. Field data: none (too little traffic), so real users'
LCP is unknown.

### 2.6 Sitemap

`/sitemap.xml`: 200, **32 URLs** — 12 static (`/`, `/practitioners`, `/pricing`, `/bring-flowos`,
`/feedback`, `/contacts`, `/help`, `/data-deletion`, four legal), 10 help articles, 3 studio
(`/s/syntez`, `/classes`, `/shop`), 3 studio content pages, 3 teacher profiles, 1 teacher content
page. `lastmod` on 18 of 32 (content pages, help, legal); none on studio and profile URLs.

- Against the catalogue: `/practitioners` shows 1 space and 4 teacher cards; the sitemap has 3
  teachers. The fourth has a **phone-number-shaped slug**: #6937 keeps it out of the sitemap and
  IndexNow, but the catalogue still links to it, the page answers 200 with a self-canonical and no
  `noindex`, so a crawler reaches it by following links.
- Google last read the sitemap on 2026-11-01 and knows 19 URLs; the 10 help articles (added
  2026-11-09) and whatever else changed since are not yet known to it.
- All 32 URLs were fetched one by one: each answers **200**, carries a canonical that contains its own
  URL and no robots meta. No redirect, `noindex` or 404 is advertised.

### 2.7 robots.txt — what production really serves

The application writes one group (`Allow: /`, `Disallow` for `/admin/`, `/api/`, `/account/`,
`/s/*/book/`, `/s/*/buy/`, `/events/*/book/`, `/b/`, and the sitemap line). **Production serves that
after a block the CDN prepends** («Cloudflare Managed content»): a `Content-Signal:
search=yes,ai-train=no,use=reference` line and `Disallow: /` for 30-odd agents, among them
**GPTBot, ClaudeBot, anthropic-ai, Claude-Web, Google-Extended, CCBot, Applebot-Extended, Amazonbot,
Bytespider, meta-externalagent, GoogleOther**. PerplexityBot, OAI-SearchBot and ChatGPT-User are not
in the list.

So the guide's «OPEN: AI crawler policy» was not open in practice: it was answered «no» by a CDN
setting nobody recorded, and nothing in the repository shows it — `RobotsTxtEndpointTests` passes
against the application's own output.

### 2.8 Presence in results (A5) and local (A6)

- **Search, as far as it could be measured.** Search Console is the measurement (§2.1): position 61
  for `йога студія київ`, position 1 for `йога на подолі` on two impressions, nothing else non-brand.
  A web-search tool was also asked «йога Київ записатися на заняття», «пілатес Поділ записатися»,
  «Синтез простір йога Юрківська 28 Київ» and «FlowOS платформа для викладачів…»: FlowOS appeared in
  none; the results were directories (top20.ua, list.in.ua), studios' own apps and chains
  (smartass.club with per-district class pages). **Limit:** that tool is not Google and is not
  Ukraine-located, so it shows who occupies the answers, not FlowOS's rank.
- **AI answers.** The same tool's synthesised answers named no FlowOS page. With §2.7 in force two of
  the three big assistants' crawlers are refused at the door, so absence is the expected result
  rather than a ranking problem.
- **Local.** One public studio. Its address, phone and Google Maps link are filled and rendered, and
  are identical on the page and in `LocalBusiness`. 1 of 1 — a count too small to be a rate. The
  stored maps link carries a tracking parameter (`?g_st=ic`) that `hasMap` repeats verbatim. Whether
  the studio's Google Business Profile links back to `/s/syntez?utm_source=maps` (DEC-343) was not
  checked — that profile is the studio's, and reading it is outside this session.

### 2.9 Not measured, and why

| Item | Reason |
|---|---|
| URL Inspection of `/s/syntez` | the tool's deep link answered 404; not retried through the UI |
| Google Rich Results Test | not run; the schema.org validator and Google's documented required properties were used instead |
| Lighthouse on `/p/{slug}`, help, booking page | three pages run; the keyless API quota was exhausted, the rest was done in the browser one by one |
| Field Core Web Vitals | Google has no field data for the origin |
| Real Google / Maps rank from a Kyiv location | no instrument here that searches as a Kyiv user |
| AI assistants asked directly (ChatGPT, Gemini, Perplexity) | not asked; one web-search tool stood in |
| Bing indexed-URL count | Site Explorer shows «No data available» |
| GA4 after DEC-331 took effect | the 28-day window straddles the ruling |

## 3. Gaps (technical) — each with its evidence

Evidence column points into §2. «Issue» is the work item in §10.

| # | What is wrong | Evidence | Fix | Issue |
|---|---|---|---|---|
| G1 | Public photos are served as uploaded: 2.8–3.2 MB JPEG each, no cache header, not stored by the CDN, no dimensions, hero duplicated in the HTML. A phone downloads 12–25 MB; lab LCP 49–65 s, CLS 2 on `/s/syntez` | §2.5, two instruments | resized variants with `srcset`/`sizes`, a modern format, `width`/`height`, `fetchpriority` on the one hero, lazy below the fold, a long-lived cache header on immutable media | #9972 |
| G2 | Unknown routes answer 302 → a page that answers 200; `/help/{unknown}` answers 200 without `noindex`; `/discover` moves with 302 | §2.4 statuses | 404 in place with the `noindex` body; 301 for the permanent move | #9973 |
| G3 | **A hide recorded by DEC-139 is not in force on any public surface.** `SubjectHidingChanged` has a producer and no consumer; sitemap, catalogue and search read only `Status == Active` | code, `origin/main` 2026-11-09: the event is referenced by the Platform module and the operator page only | the consumers DEC-139 §3/§6–§8 describe, before any new public surface | #9975 |
| G4 | A teacher profile with a phone-number-shaped slug is linked from `/practitioners`, answers 200, is indexable. #6937 removed it from the sitemap and IndexNow only | §2.6 | the same predicate on the catalogue card link and `noindex` on the page until the slug is changed | #9974 |
| G5 | `Event` is emitted only on a page robots.txt forbids, and lacks `location` (required by Google), `offers`, `performer`; online classes are labelled offline | §2.4; `JsonLdSchemas.Event` hard-codes `OfflineEventAttendanceMode` | §5 | #9977 |
| G6 | No structured data on `/`, `/practitioners`, help, content pages; `Person.knowsAbout` in English on a Ukrainian page; one business described on two URLs without `@id`; `hasMap` repeats a tracking parameter | §2.4 | §5 | #9977 |
| G7 | AI crawlers are refused by a CDN-managed robots block that no document or test records | §2.7 | owner switches the managed block off; the application states the policy itself; a check reads the *served* file | #9978 |
| G8 | Descriptions and titles are generic, not built from data: «незалежний практик на FlowOS», «заняття, викладачі, як нас знайти», content page `<title>` «Ціни», help index «Оберіть статтю ліворуч.»; `/practitioners` has no `og:image`; no `og:site_name`/`og:locale` anywhere; two `<h1>` on `/s` and `/p` | §2.4 | §6.3 templates | #9979 |
| G9 | IndexNow is off in production, and no schedule or storefront change would trigger it if it were on | §2.2; `SEO/IndexNow/*` has three triggers: profile activated, two kinds of content page published | key on production (owner, #5628); triggers for catalogue pages (#9976) | #5628 |
| G10 | Public HTML is `no-store`; ~25 requests a minute from one address draw 429. Whether a search crawler is exempt is unknown | §2.4 | characterise the limiter (which layer, which key), exempt verified search crawlers or raise the anonymous-GET budget; do not cache per-tenant HTML without reading #9553 first | #9980 |
| G11 | GA4 «organic» is not an acquisition number; the app's routes are still in GA4 | §2.3 | §8 | #9981 |
| G12 | The CDN rewrites e-mail addresses into `/cdn-cgi/l/email-protection`, which Google crawls as a 404 | §2.1 | owner: switch e-mail obfuscation off, or accept — one URL | #9978 (owner list) |

Not a gap: prerender. The risk the task named first — an empty shell without JavaScript — was measured
and is absent on all eight page types.

Out of this document's scope but seen by Lighthouse on `/s/syntez`: insufficient contrast, small touch
targets, a list with non-`<li>` children. They belong to the public-surface redesign (D52-K14,
`public-surfaces-audit-2026-11-09.md`), not here.

## 4. The class catalogue

The one page type FlowOS does not have and every leader has: a page that answers «йога у Києві» with
classes, times and prices. `/practitioners` lists people and spaces; nothing lists classes across
spaces. Search Console shows the demand exists and where FlowOS stands without such a page: position
61 for «йога студія київ», answered by the home page.

### 4.1 Routes

| Route | Shows |
|---|---|
| `/classes` | the cities and discipline groups that have a page |
| `/classes/{city}` | upcoming public classes in the city, grouped by discipline group |
| `/classes/{city}/{group}` | upcoming public classes of one discipline group in the city |
| `/classes/online/{group}` | online classes of the group (`online` is a reserved city slug) |
| `/classes/{city}/{group}/{district}` | the classes of one group in one district — built in #10317 (boards `ClassCatalogueDistrict`, `DeskClassCatalogueDistrict`, §4.6); a district of the city's list only, never online |

- **`{group}`** is the taxonomy's `family` key where the direction has families (`yoga`,
  `pilates-barre`, `dance`, `martial-arts`, `mobility-stretching`, `qigong-taichi`, `fitness`, …) and the
  `direction` key where it has none (`music`, `languages`, `arts-crafts`, `mind-breath`, `skills`).
  Both are already URL-safe keys in `config/disciplines/taxonomy.json`. A single discipline (`Hatha`)
  is a filter, not a page.
- **`{city}`** needs a reference list that does not exist: `Tenant.AddressLocality` is free text from
  the geocoder. Add a small system reference (ADR-0027 shape): `slug` (`kyiv`), `nameUk` («Київ»),
  `locativeUk` («у Києві»), `aliases` (what the geocoder returns). A locality with no entry has no
  catalogue page and is logged — never transliterated on the fly.
- The discipline group needs one more form for Ukrainian sentences: `classesOfUk` («з йоги»). Stored
  in the taxonomy, not derived.

  **Delivered (#9976, layer 1).** `ICityReference` (contract in `BuildingBlocks`, `JsonCityReference` and
  `config/catalogues/cities.json` in Platform) lists twelve cities with their locative and the spellings a
  geocoder returns; a locality is matched whole, after dropping «м.» and anything after a comma, never by
  prefix (`Київська область` is not Київ). `classesOfUk` is in `taxonomy.json` for the thirteen page groups
  that hold a discipline today (`ClassCatalogueGroups` lists them and maps a discipline to its group); the
  phrases are proposals for the owner to ratify, listed in `_ownerReview`. A group with no form has no page.

  **Delivered (#9976, layer 2).** `IClassCatalogueClient` composes the single listability rule (`IPublicStudioDirectoryClient.GetAllListablePlacesAsync`, the
  same `SelectListableAsync` the sitemap uses) with `GetPublicOpenSlotsHandler` over the next 14 days, **hiding read at the Catalogue level**
  (`GetPublicOpenSlotsQuery.HideLevel`; the public schedules keep dropping only the hidden-everywhere). `ClassCatalogueSupplyBuilder` puts each class on a
  page or says why not — no discipline · confidential discipline · no page group · tenant not listable · locality not in the city list · in-person with no
  venue — and `ClassCatalogueThresholds` holds the line in one type (10 classes and 3 teachers; kept down to 5 and 2). An operator reads the result,
  counts only, at `GET /api/platform/class-catalogue/supply` (platform admin): **the owner reads it on a stand with real supply before layer 3 fixes the constants** (§4.3).
  There are no routes yet.

  **Delivered (#9976, layer 3 — the part with no pixels).** The release flag `Release.Classes.Catalogue` is declared (default off; on at staging, off in production and
  demo — the flowos-ops list and the three stand composes carry it, flowos-ops#2710). `ClassCatalogueTarget.TryParse` is the one definition of which URL is a catalogue
  page — a city of the list or `online`, a group that has a page, nothing else; `/classes/online` alone and a single discipline are not pages — with the lower-case canonical
  path. `IClassCatalogueResolver` is the one decision about a page, for the page, the sitemap and the index alike: **Absent** (404) · **Thin** (`noindex, follow`, in no
  sitemap) · **Indexable**, the keep-line (5 classes and 2 teachers) remembered per page in memory (a restart forgets it and costs at worst a Thin page until it climbs back),
  `/classes` existing when any page does and indexable when a child is. While the flag is off every page is Absent and nothing is listed. What is NOT here: the page bodies, the
  filters, the sitemap entries and the links — they wait for the boards of §4.8 (D52-C13/C13a).

  **Delivered (#9976, layer 4 — the pages, in six layers).** The four routes render by the ratified boards (D52-C13, #10028; the link boards #10052) behind `Release.Classes.Catalogue`: `ClassCatalogueText` builds
  the title, the h1 and the opening from data (§4.5) — the opening is also the meta description; the rows are the classes the counts were made from (`ClassCatalogueSupplyBuilder.Place`), with free seats, the
  first-class price of the space, the teacher's link to an Active profile and — for a teacher's own online class — the slug-less booking door; the filters (`?d`, `?day`, `?free`, `?trial`, `?teacher`) are query
  strings, the canonical stays the unfiltered path, and there is **no level filter** (a class carries no level in the data). `PublicSurfaceExistenceMiddleware` answers a catalogue address with the resolver's
  state ahead of Blazor — a 404 for Absent or an address that names no page, `X-Robots-Tag: noindex, follow` for Thin, a 301 to the canonical for a capital or a trailing slash — and the sitemap lists the
  Indexable pages only, with no `lastmod`. `BreadcrumbList` is on every page and an `ItemList` of `Event` on an Indexable one (no performer, no booker). The links into the catalogue (`IClassCatalogueLinks`): a
  space's and a teacher's «Ще {група} {місто} ›» under the schedule on `/s/{slug}`, `/s/{slug}/classes` and `/p/{slug}`; the directory's first tab «Заняття»; a landing chip of a direction that has exactly one group
  page leads to that page in the city with the most classes of it (a direction with several groups or none keeps «Знайти →» in the directory); and a line in the help article «Як записатися на заняття» —
  each drawn only while its target is not Absent. The guards of §4.7 are `ClassCatalogueHidingGuardTests`, `ClassCatalogueListabilityTests`, `ClassCatalogueNoStudentDataTests`, with the threshold and the
  answers pinned in `ClassCatalogueResolverTests`, `ClassCatalogueStateAnswerTests` and `SitemapEndpointTests`. **What is left is the owner's:** read `GET /api/platform/class-catalogue/supply` on a stand with
  real supply, ratify the constants and the `classesOfUk` phrases (`_ownerReview` in the taxonomy), and turn the flag on.

### 4.2 What a page is made of

Source: `ScheduleSlot` (public shape `PublicClassSlot`), across tenants, through one Web-layer client
that resolves a fresh scope per operation (ADR-0014), composing two module queries — listable tenants
by locality (Platform) and their upcoming public slots by discipline keys (Scheduling). No module
references another.

A slot is on a catalogue page only if **all** hold:

1. it starts within the next **14 days** and its status is open for booking;
2. it is not `ByInvitation`, and its discipline is not flagged confidential;
3. its tenant passes the existing listability rule (`PublicStudioDirectoryClient.SelectListableAsync`
   — the single definition; the catalogue must call it, not restate it);
4. its teacher's effective hiding level (DEC-139) is `None`, and the hidden-actors projection is ready
   — not ready means the page shows nothing (DEC-139 §8, fail closed);
5. its city resolves through the reference list (in-person) or its format is online.

A venue-less slot of an independent teacher (no tenant, free-text location) is not on a city page in
the first delivery: its city cannot be resolved without guessing. It can be on `/classes/online/…`.

The row: day and time, title, level, teacher (link to `/p/{slug}` only when the profile is Active),
space (link to `/s/{slug}`), street, price, free places, the booking key. Nothing about who has
booked — a count of free places is the only thing derived from students, and it is already public on
the studio page.

### 4.3 The threshold — when a page exists, and when it may be indexed

One definition, constants in one type:

| State | Rule | Answer |
|---|---|---|
| **Absent** | 0 qualifying classes | **404** |
| **Thin** | at least 1 class, below the line | 200, `noindex, follow`, not in the sitemap, not in `llms.txt` |
| **Indexable** | **≥ 10 classes in the next 14 days and ≥ 3 teachers** on the page | 200, indexable, in the sitemap |

- `/classes/{city}` uses the same rule on the city's total. `/classes` is indexable when at least one
  child is.
- A page that was Indexable stays so until it falls below **half** the line (5 classes or 2 teachers),
  so a quiet week does not flip it in and out of the index.
- **Why 10 and 3.** The page must offer a real choice for the fortnight; ten classes is under one a
  day, three teachers is the smallest number that is a choice rather than one person's timetable.
  Measured supply on 2026-11-09: one space, 19 classes in the coming week, four teachers, all in Kyiv
  — so `/classes/kyiv` passes, `…/kyiv/yoga` very likely passes, pilates and stretching are likely
  Thin. The exact counts per group were not taken; the first layer of the work prints them before the
  constants are fixed.
- **What the line does not ask for** is a second space (owner, Q6: deliberately). With one space the yoga page repeats that
  space's timetable under a city heading — acceptable as the entry page for a city query, but it is the
  thinnest state the rule allows. Re-read the constants against Search Console at 90 days.

**A teacher's and a space's own pages (#10314, owner SEO notes 13.11).** `/p/{slug}` and `/s/{slug}` (with
`/classes` and `/shop`) have no Absent state of their own — a published profile or a listable space always
answers 200 — but they do have a Thin one, decided by `PublicPageIndexing` in one place:

| Page | Indexable when | Thin answer |
|---|---|---|
| `/p/{slug}` | the bio has **≥ 100 characters** (trimmed) **and** the teacher has a public class (instructor or owner) in the **30 days either side of now** | 200, `noindex, follow` as `X-Robots-Tag` and in the head, not in the sitemap, not sent to IndexNow |
| `/s/{slug}`, `/s/{slug}/classes`, `/s/{slug}/shop` | the space hosts a public class in the same window | the same |

The window read is the public open-slot read over −30…+30 days (a held class stays `BookingOpen`), cached for five
minutes. The decision is made once per request in `PublicSurfaceExistenceMiddleware`; `App.razor` writes the meta from
the request item, so no page carries a copy of the rule. A stricter answer set earlier (a phone-shaped slug's
`noindex, nofollow`, the owner's preview) is kept. IndexNow is not told about a thin profile when it is activated; it
reaches search through the sitemap once it qualifies. **Legal pages** (`/terms`, `/privacy`, `/offer`, `/refund-policy`,
`/feedback`) stay indexed — owner, 13.11, against the notes' proposal.

### 4.4 Canonical, filters, pagination, sitemap

- Canonical: the page's own path, lower case, no trailing slash, no query.
- Filters (`?d=` a single discipline, `?day=`, `?level=`, `?teacher=`, `?free=1`) are query strings
  only, stay in the circuit, and every filtered state carries the canonical of the unfiltered page.
  They are never in the sitemap.
- No pagination URLs: the list is the 14-day window, capped (60 rows), with «показати ще» loading
  further days in place. A second URL per page of results is the duplicate this spec avoids.
- Sitemap: Indexable pages only. `lastmod` is the latest modification among the slots listed; if a
  slot carries no modification time, omit `lastmod` — never the current time. `SitemapPolicy` takes
  the three route templates; `SitemapCoverageGuardTests` already fails until it does.
- IndexNow (once #5628 turns it on): submit a catalogue URL when it becomes Indexable and at most
  once a day when its content changes.
- `robots.txt`: nothing to add — `/classes/` is public.

### 4.5 Title, heading, opening — from data, never from adjectives

| Element | Template | Example |
|---|---|---|
| `<title>` | `{Group} {cityLocative}: {N} {занять} на два тижні — FlowOS` | «Йога у Києві: 23 заняття на два тижні — FlowOS» |
| `<h1>` | `{Group} {cityLocative}` | «Йога у Києві» |
| Opening sentence = meta description | `{N} {занять} {classesOf} {cityLocative} на найближчі 14 днів: {T} {викладачів}, {S} {просторів}, від {min} ₴. Найближче — {day}, {time}, {space}.` | «23 заняття з йоги у Києві на найближчі 14 днів: 4 викладачі, 1 простір, від 300 ₴. Найближче — вівторок, 10:30, Синтез.» |

**The space's and the teacher's own titles (#10315, owner SEO notes 13.11).** Same rule — a part with no data is dropped —
and the product name after the em dash (page-canon §1), with ` · ` between the parts so no Ukrainian case has to be derived:

| Page | `<title>`, `og:title` | Example |
|---|---|---|
| `/s/{slug}` | `{Name} · {up to two disciplines} · {district}, {city} — FlowOS`; with neither, the earlier `{Name} — простір[ на Подолі]` | «Синтез Йога • Поділ · Хатха-йога, Пілатес · Поділ, Київ — FlowOS» |
| `/s/{slug}/classes` | `Розклад занять: {Name} · {district}, {city} — FlowOS` | «Розклад занять: Синтез Йога • Поділ · Поділ, Київ — FlowOS» |
| `/p/{slug}` | `{Name} · викладач · {up to two disciplines} · {city} — FlowOS`; with neither, `{Name} — FlowOS` | «Ольга Русіна · викладач · Медитація, Йога · Київ — FlowOS» |

English pages say «Class schedule» and «instructor». A space's disciplines are the ones its published classes carry, in
slug order (`StudioBusinessFacts.Disciplines`); a teacher's are the profile's, in its own order. The catalogue title above
stays without a price — owner, 13.11, against the notes' «ціни від» (the price is in the description, and a longer title is
cut on a phone).

A clause whose number is zero or unknown is dropped, not filled. Plural forms go through the
existing Ukrainian pluraliser. There is no free-text introduction to write or to keep fresh.

Internal links, all conditional on the target page being Thin or Indexable (never to a 404):

- `/s/{slug}` and `/s/{slug}/classes` → «Ще {group} {cityLocative}»; `/p/{slug}` → the same for the
  teacher's main group;
- catalogue row → `/s/{slug}`, `/p/{slug}`, the booking page;
- `/practitioners` ↔ `/classes`; the landing's «Напрями» section (#7685) → the group pages that exist;
- help article «Як записатися на заняття» → `/classes`;
- breadcrumbs «Головна › Заняття › Київ › Йога», mirrored in `BreadcrumbList`.

### 4.6 District — why it waits

«пілатес Поділ» is exactly the query worth a page, and it cannot be built honestly today: there is no
district field; the geocoder's `locality` is a micro-district («Плоське» for a Podil address,
`PhotonResponseMapper`), not the name people search by. The source is decided (owner, Q7):
a fixed per-city list the space's owner picks from when entering the address. That is a visible form
change, so it goes to the design chat with the catalogue board, and the district route is built only
after the field exists and spaces have filled it. Until
then the street is on the row and in `Event.location`, which is what a district query can still
match.

  **Delivered (#10213, layer 1 of 3 — no pixels).** `config/catalogues/cities.json` carries a `districts` list per city
  (`slug`, `nameUk`, `locativeUk` — «на Подолі», written not derived); Kyiv has the ten neighbourhoods of the ratified board `SpaceEditAddressDistrict`
  (the locatives are a proposal for the owner, `_ownerReview`), and a city with no list has no picker. `City.Districts` /
  `TryGetDistrict` read it; the slug is stored and is the route segment, so it never changes once a space holds it.
  `Tenant.AddressDistrict` (nullable, `address_district`) is set by `ChangeDistrict`, which checks the shape only;
  `ChangeStudioDistrictHandler` checks that the slug is on the list of the city the space's own `AddressLocality`
  resolves to (`tenant.district_not_in_city`), so a space that moves city cannot keep a stale district on a public page.
  **Layer 2 (#10218, merged)** is the «Район ›» row and picker of the address sheet, from the ratified boards
  `SpaceEditAddress` / `SpaceEditAddressDistrict` (D52-C13). **Layer 3** reads the field: the `/s/{slug}` title
  («… — простір на Подолі»), the address line and meta description of `/s/{slug}` and `/s/{slug}/classes`, and
  `areaServed` of the `LocalBusiness`, only while the slug is on the list of the city the address names now.
  **District pages (#10317, boards ratified via PR #10326).** `/classes/{city}/{group}/{district}` is the group page of one
  district: a class lands on it when its space's `AddressDistrict` is on the list of the city its address resolves to (the
  `StudioBusinessFacts.DistrictOf` rule), and on the city's group page as before. The same resolver, thresholds and keep-line
  decide it (Absent 404 · Thin `noindex, follow` · Indexable, in the sitemap). Its h1, title and opening take the district's
  locative («Йога на Подолі»), the crumbs are «Каталог › Київ › Йога › Поділ» (visible and `BreadcrumbList`). The group page
  names its district pages under the list («Йога за районами: Поділ · Оболонь», most classes first); a district page names
  the group's city page, its sibling districts and the group's online page («Ще в каталозі: …»). Link labels are the pages' own
  headings («Йога у Києві»), not the board's «Уся йога у Києві» — «уся / увесь» depends on the group's gender, which no
  data carries. Whether the pages have anything to show depends on how many spaces chose a district — not measured on
  production at build time.

### 4.7 Guard tests — entry conditions, not follow-ups

| Guard | Asserts |
|---|---|
| `ClassCatalogueHidingGuardTests` | a teacher at `Catalogue` or `Everywhere` has no row, is in no count, no JSON-LD and no sitemap entry of the catalogue; a projection that is not ready yields an empty catalogue |
| `ClassCatalogueListabilityTests` | a slot of a non-listable tenant, a `ByInvitation` slot, a confidential discipline and a past slot never appear |
| `ClassCatalogueThresholdTests` | Absent → 404; Thin → `noindex` and not in the sitemap; Indexable → in the sitemap; the half-line keeps an Indexable page |
| `ClassCatalogueNoStudentDataTests` | the rendered HTML and JSON-LD of a page with bookings contain no booker's name, phone or e-mail |
| existing `SitemapCoverageGuardTests`, `SitemapDocCoverageGuardTests` | the three templates are enumerated and are in `docs/ui/sitemap.md` |

Delivery: one issue, a stack of pull requests, behind a default-off release flag until the board is
approved and the guards are green (#9976).

### 4.8 What is visible — request to the design chat (states, not layout)

The catalogue has no board. Before any `src/Web/**` code, a board (390 and 1440) for:

1. `/classes/{city}/{group}` — Indexable: heading, the fact sentence, the filter row (discipline,
   day, level, free places), the list grouped by day, a row.
2. The same page Thin — few rows; whether it says so and where it sends the visitor.
3. `/classes/{city}` — groups with their counts, then the list.
4. `/classes` — cities and groups that exist.
5. `/classes/online/{group}`.
6. Empty after a filter («нічого на цей день») — distinct from Absent (404).
7. The row with a discounted first class («Перше заняття — 300 ₴»), a full class, an online class,
   a class whose teacher has no public profile.
8. Where the links into the catalogue sit on `/s`, `/p`, `/practitioners` and in the landing's
   «Напрями».
9. Whether `/classes` joins the top navigation, and its relation to `/practitioners` (people and
   spaces) so a visitor does not meet two catalogues.

Also for the board: the district picker in the address form (§4.6, Q7). Whether a page fed by one
space may be indexed is settled — yes (Q6).

## 5. Structured data — is / add / not doing

`JsonLdSchemas` keeps its rule: a property with no data is omitted, never emitted empty.

| Type | Today | Decision | Why |
|---|---|---|---|
| `LocalBusiness` on `/s`, `/s/…/classes` | name, address, phone, `hasMap` | **Add:** `@id` (`{/s/{slug}}#business`, the same on both pages), `image`, `geo` (`Tenant.Coordinates`), `addressCountry`, `sameAs` (public social links), a subtype by the rule below; strip tracking parameters from `hasMap` | one entity, not two; coordinates and image are what a map result uses |
| — subtype | plain `LocalBusiness` | **`SportsActivityLocation`** when every discipline of the space's public classes is in the `movement-body` direction; plain `LocalBusiness` otherwise | schema.org: `SportsActivityLocation` is «a sports location, such as a playing field»; its child `ExerciseGym` is «a gym» — a yoga or dance space is the first and not the second. `HealthClub` claims a club. A space that teaches music or first aid is none of these, so it keeps the parent type rather than a wrong child |
| `openingHours` | — | **Not doing** | no such data; a class timetable is not opening hours, and inventing them breaks NAP consistency |
| `Event` | booking page only (robots-blocked); no `location`, `offers`, `performer` | **Add** as an `ItemList` of `Event` on `/s/{slug}/classes` and on catalogue pages, for classes in the next 14 days (cap 30): `name`, `startDate`/`endDate` with the Kyiv offset, `eventStatus` (incl. cancelled), `eventAttendanceMode` from `Format`, `location` — `Place` with the space's `PostalAddress`, or `VirtualLocation` whose `url` is the booking page (**never the meeting link**), `offers` (`price`, `UAH`, `availability` from free places, `url`), `organizer` (the business `@id`), `performer` (`Person`, with `url` only for an Active, non-hidden profile), `image`, `description`. Keep it on the booking page too, corrected | the markup must be where a crawler is allowed. Whether Google grants an event rich result to list-page markup is **not guaranteed** — check in the Rich Results Test and in Search Console → Enhancements after 30 days; the markup is still what an AI answer and the entity graph read |
| first-class price | shown on the page («Перше заняття — 300 ₴»), in no markup | **Add** as a second `Offer` named as on the page, when `TenantTrialPolicy` is enabled | it is the fact a newcomer searches for; it is already public |
| `Person` on `/p` | name, url, `knowsAbout` (English keys) | **Add:** `@id`, `image`, `description` (first sentence of the bio), `knowsAbout` in Ukrainian display names, `affiliation` → the spaces with an active collaboration that are listable, `sameAs`; wrap in `ProfilePage` with `mainEntity` | language of the page; the teacher–space link is the practitioner-first model stated in data |
| `BreadcrumbList` | `/s/…/classes`, `/p`, booking | **Add** on catalogue pages, help articles, content pages | |
| `Organization` + `WebSite` on `/` | — | **Add:** name «FlowOS», `alternateName` «Flow OS», logo, `sameAs`; no `SearchAction` | people search «flow os» (§2.1); one entity name everywhere |
| `ItemList` on `/practitioners` | — | **Add:** URLs of the listed profiles and spaces, after #9975 | must obey hiding — guard test |
| `ItemList` of `Service` on `/s/…/classes`, of `Offer` on `/s` | present | **Keep**, point `provider`/`offeredBy` at the business `@id` | |
| `Article` on content pages | — | **Add:** headline, `dateModified`, author (the space or the person), `image` | |
| `FAQPage` on help | — | **Add only where an article has real question–answer pairs.** Today's ten are step lists, so: none yet | Google shows FAQ rich results only for a narrow set of sites; the value is machine-readable answers, and a step list is not a FAQ |
| `HowTo` on help | — | **Add, last:** the catalogue already stores steps (`at` / `do`) | no rich result (retired by Google), cheap, valid vocabulary |
| `AggregateRating`, `Review` | — | **Not doing** | no real reviews; Довіра is not a rating |
| `Product` on `/s/…/shop` | — | **Not doing in this epic** | out of the «find a class» chain |

**Second pass (#10316, owner SEO notes 13.11).** Measured on production first: `Event` already had `image`,
`description`, the `https://schema.org/…` enumerations and `addressCountry: "UA"`, so of the notes' audit only three
things were still open, and they are now built:

- **The first-class price inside each `Event`.** While a space's trial policy is on, a priced `Event` carries two
  `Offer`s — the class's own price and the first-class one, named as the page names it («Перше заняття — 150 ₴»,
  free = 0), with the same `url`, `availability` and `validFrom` — on `/s/{slug}/classes`, on catalogue pages and
  on `/p/{slug}`. The page-level first-class `Offer` list stays.
- **`Event`s on `/p/{slug}`.** The classes the teacher's page lists, in the next 14 days (cap 30), each in its
  own space's context and named as performer (it is their own page). A class without a space is left out — no
  business to organise it. The session read carries no room or seat count, so the place is the space (name and address)
  and the offer reads as available, as on catalogue rows.
- **The `/p` breadcrumb** is `Головна › Викладачі (/practitioners) › {name}` in the markup; the page draws no visible
  breadcrumb, so nothing visible changes.

An `Event`'s `description` is the class's own text (`ScheduleSlot.Description`, #5446) — what reads like a teacher's
bio on `/s/syntez/classes` is what that space wrote for the class, not a fallback.

Validation, per builder: a unit test for the properties Google documents as required and for the
omission rule; one integration test that parses the JSON-LD out of the prerendered page; a Rich
Results Test run on the pull request, its result written into the PR body.

Guard: `PublicJsonLdHidingGuardTests` — no JSON-LD on any public page names a person at `Catalogue`
or `Everywhere`.

## 6. AI search

### 6.1 Crawler policy (Q1)

1. **Owner, in the CDN:** switch off the managed robots block (and the «block AI bots» rule if it is
   on — a block at the edge answers the crawler before robots.txt matters). Not an agent's action.
2. **Application:** state the policy in `RobotsTxtEndpoints` instead of leaving it implicit. Named
   groups for `GPTBot`, `OAI-SearchBot`, `ChatGPT-User`, `ClaudeBot`, `Claude-SearchBot`,
   `Claude-User`, `PerplexityBot`, `Perplexity-User`, `Google-Extended`. **Each named group repeats the
   full `Disallow` list** — a crawler obeys only its most specific group, so a group that says just
   `Allow: /` would open `/s/*/book/`, `/account/` and `/b/` to exactly these agents.
3. **A check that reads what production serves**, because the application's test cannot see what the
   CDN adds: it fails when the served file contains a `Disallow: /` for a named agent or differs from
   the application's output above the first application line.
4. Non-production keeps `Disallow: /` for everyone.

Hiding needs nothing extra here: a hidden person is absent from the pages, which is the only thing a
crawler can read.

### 6.2 `llms.txt` (Q5)

`GET /llms.txt`, production only, `text/markdown`, Ukrainian, generated from the sources the sitemap
uses: the product (`/`, `/pricing`, `/bring-flowos`, `/contacts`), help (the ten articles, with their
one-line descriptions), the catalogue (`/practitioners`, `/classes` and the Indexable catalogue pages),
legal. **No `/p/…`, no `/s/…`, no person's or space's name.**

Guard `LlmsTxtGuardTests`: the body contains no `/p/` or `/s/` URL; every URL in it is also in the
sitemap. Lighthouse audits the file (§2.5), so its «follows recommendations» result is the acceptance
check.

### 6.3 Fact first

The meta description is invisible and is the agent's to change (#9979); the first visible sentence is
not, and goes to the design chat with these as the content:

| Page | Description from data |
|---|---|
| `/s/{slug}` | `{Name} — {groups} {cityLocative}, {street}. {N} {занять} цього тижня, від {min} ₴. Перше заняття — {trial} ₴.` |
| `/s/{slug}/classes` | `Розклад {Name}: {N} {занять} на 14 днів — {groups}. {street}, {city}. Запис онлайн.` |
| `/p/{slug}` | `{Name} — {disciplinesUk}, {city}. Найближче заняття: {day}, {time}, {space}, {price} ₴.` |
| content page `<title>` | `{Page title} — {Space}, {city}` |
| `/help` | `Довідка FlowOS: як записатися, оплатити, створити заняття, здати зал — {N} статей.` and an `<h1>` |

Every page also gets `og:site_name` «FlowOS» and `og:locale` `uk_UA`; `/practitioners` gets an
`og:image`.

## 7. Booking from Google — research note, nothing connected

- **Reserve with Google (Actions Center, end-to-end reservations).** Google's supported-countries
  table (developers.google.com, read 2026-11-10) has no row for Ukraine; from T to V it lists Taiwan,
  Thailand, Turkey, UAE, the United Kingdom, the United States, Uruguay, Vietnam. The policy also
  excludes «membership or subscription services». So a «Book» button fed by FlowOS is **not available
  for a Ukrainian studio today**, and FlowOS could not become a partner for them. Re-read the table
  before repeating this.
- **What works now:** the business's own booking link in its Google Business Profile. Whether the
  profile offers the field depends on its primary category (third-party guides, not checked against a
  live profile here). The link to put there is the one DEC-343 already defines:
  `/s/{slug}?utm_source=maps&utm_medium=flowos`. The instruction for the owner of a space is #7637.
- **Automatic placement** would need the studio to grant FlowOS access to its profile through Google's
  Business Profile APIs (a place-action link of the appointment kind — from memory of the API, **to be
  verified** before anyone plans on it) and Google's approval of that API access. That is an
  integration with its own consent and review, not a setting — it stays research under #7231.

## 8. The studio's and the teacher's own visibility

- **Completeness checklist** — does not exist (no completeness markup or logic in the settings).
  Request to the design chat: a block in the space's and the teacher's settings listing what a search
  engine and a map need, each item a done/not-done fact with a link to where it is fixed:
  photo; description; address with a point on the map; phone; disciplines; **classes on the schedule
  for the next 14 days** (the line the catalogue reads, §4.3); the Google Maps link; a human slug
  (not a phone number). Next to it, what the page has earned: views of the public page in the last 28
  days by entry point. That number must come from the product's own first-touch data, not from Search
  Console (which cannot be split per space without an API integration) — and whether the product
  already aggregates it per page is not established; the work item starts by finding out.
- **Share kit** — partly built, the rest already planned; nothing new to file:
  UTM links for five networks exist (`ProfileLinks`, settings → integrations, spaces only); the
  embeddable widget exists behind a flag (#7258); a QR exists for payments and invitations, not for
  the public page. Planned and open: the «Поділитися й вбудувати» page with link, QR, poster and
  button (#7634), the entry-point marks `qr|button|widget|maps|tg|link` (#7635, DEC-340…343 — not in
  code yet), the maps note (#7637). Teachers have no share block at all — to be covered by #7634 or
  said out loud there.
- **A first class as its own offer** — idea only. A newcomer searches «пробне заняття йога київ»; the
  discounted first class already exists as a policy (`TenantTrialPolicy`) and is shown on the page. A
  catalogue filter «перше заняття зі знижкою» and the second `Offer` in markup (§5) would make it
  findable without a deals marketplace. To the design chat as a question, not as work.

## 9. Measurement and targets

**What is counted, and where:**

| Measure | Source | How |
|---|---|---|
| Indexed pages, by type | Search Console → Page indexing | read monthly, recorded in this file's table |
| Non-brand impressions and clicks | Search Console → Performance, queries without «flowos», «flow os» and the names of spaces | the acquisition number (§2.3 explains why GA4's is not) |
| Rich-result items (`Event`, breadcrumbs, profile) | Search Console → Enhancements | after #9977 |
| Lab LCP and transfer size, phone | PageSpeed Insights on `/`, `/practitioners`, one `/s`, one catalogue page | after #9972 |
| Bookings whose first touch is organic | the product: `Booking.Attribution` (first-touch referring host) | **missing:** a classifier «referring host is a search engine → organic» and a weekly aggregate. Organic visits carry no UTM, so the referring host is the only signal. Today the value is visible per booking row only |
| AI citations | asked by hand in three assistants, monthly, same five questions | directional |

Not available as numbers today: the share of bookings from organic (no aggregate, and the production
database is not read by agents) and field Core Web Vitals (no data).

`/classes` is a marketing route in the sense of DEC-331 (owner, Q8): GTM and the consent banner run
there as on `/practitioners`, with the same rule of no personal data in the dataLayer. Its events
reuse the catalogue set (`catalog_filter`, `catalog_card_open`).

**Targets, from the 2026-11-09 baseline.** One space is live; supply bounds every number below.

| Measure | Baseline | 30 days after #9972, #9973, #9977, #9979 ship | 90 days, catalogue live |
|---|---|---|---|
| Sitemap URLs indexed | 11 of 32 | ≥ 28 of 32, `/s/syntez` confirmed by URL Inspection | every Indexable catalogue page indexed |
| Non-brand impressions, 28 days | 2 | ≥ 50 | ≥ 500 |
| Non-brand clicks, 28 days | 0 | ≥ 3 | ≥ 20 |
| Lab LCP, phone, `/s/{slug}` | 65 s, 25 MB | ≤ 4 s, ≤ 2 MB | held |
| `Event` items valid in Search Console | 0 | > 0 | all upcoming classes of listable spaces |
| Position for «йога студія київ» | 61 | — | ≤ 20, by a catalogue page |
| Bookings with an organic first touch | not measurable | measurable (#9981) | ≥ 5 % of new bookers |
| Named in an AI answer to «де записатися на йогу на Подолі» | no (crawlers refused) | crawlers admitted (#9978) | in at least one of three assistants |

## 10. Work

All under epic #9970. A large item is one issue delivered as a stack of pull requests.

| Issue | What | Type | Needs a board | Order |
|---|---|---|---|---|
| #9972 | public photos: variants, dimensions, cache | Bug, P1 | no visible change intended | first |
| #9973 | soft 404 and the `/discover` redirect | Bug, P2 | no | first |
| #9975 | DEC-139 hiding in force on the catalogue, search and sitemap | Task, P1 | no | first — entry condition for #9976, #9977 (`ItemList`), #9978 (`llms.txt`) |
| #9974 | phone-shaped slug: out of the catalogue, `noindex` | Bug, P1 | no | first |
| #9976 | the class catalogue | Feature, P2 | **yes** — §4.8 | after #9975 and the board |
| #9977 | structured data | Task, P2 | no | `Event`/`LocalBusiness`/`Person` now; catalogue part with #9976 |
| #9978 | AI crawlers, `llms.txt`, the served-robots check | Task, P2 | no | application part now; owner's CDN step alongside |
| #9979 | descriptions and titles from data | Task, P2 | the visible first sentence — **yes**; meta — no | now |
| #9980 | crawl budget: the rate limit and public cache headers | Task, P3 | no | after #9972 |
| #9981 | measurement: organic first touch, the DEC-331 second read, KPI readings | Task, P2 | no | now; readings at 30 and 90 days |
| #9982 | visibility checklist in settings | Task, P3 | **yes** — §8 | after the board |

Existing issues that carry part of this and are not duplicated: #5628 (IndexNow key and Bing
re-check), #7231 (booking from maps — §7 is posted there), #7634 / #7635 / #7637 (share kit, entry
marks, maps note), #7685 (landing «Напрями», which links into the catalogue), #7258 (widget flag).

Owner's own actions, none of them an agent's: the CDN's managed robots block and e-mail obfuscation
(G7, G12); the IndexNow key on production (#5628); re-submitting the sitemap in Search Console if the
1 November read is not refreshed; URL Inspection of `/s/syntez`.
