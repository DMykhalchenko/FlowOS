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
