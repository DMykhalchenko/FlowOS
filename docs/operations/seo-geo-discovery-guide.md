# Search, Generative & Local Discovery (SEO / GEO / Local) — FlowOS Guide

Trace ID: TRC-DISCOVERY-SEO-001
Related: landing-page-blueprint.md, practitioner-public-page-spec.md,
information-architecture.md, personas, Platform/Practitioner modules
Status: Reference + actionable. Grounded in current sources (2026-06). Search,
AI, and local-ranking behaviour shift fast — re-verify specifics before acting.

---

## A note on the terms (resolving "SEO / GEO / JEO")

These names overlap and "GEO" is genuinely ambiguous, so this guide fixes the
vocabulary up front:

- **SEO — Search Engine Optimization.** Ranking in classic search results (the blue
  links) on Google/Bing.
- **GEO — Generative Engine Optimization** (a.k.a. AEO/answer-engine, LLMO, AI SEO).
  Being **cited/recommended inside AI answers** — ChatGPT, Gemini, Perplexity,
  Google AI Overviews. No consensus term existed in the literature as of early
  2026; AEO/LLMO/AIO are used interchangeably.
- **"GEO/гео/джео" — Geographic / Local SEO.** Ranking for a **physical location** —
  the Google Maps "Local Pack", "near me" queries, Google Business Profile.
  "Джео" is just the phonetic spelling of the same "geo".

So there are **three** disciplines here, and the word "GEO" unfortunately names two
of them. This guide treats them as: **SEO** (search), **GEO-AI** (generative), and
**Local/Geo** (geographic). All three matter to FlowOS, and Local/Geo is arguably
the most important because the product is built around studios with physical
addresses and teachers in specific cities.

> If by "JEO" you meant a distinct fourth concept, flag it and it'll be added.

---

## Why this matters for FlowOS specifically

FlowOS is practitioner-first and place-based: a student looking for "vinyasa near
me" or asking an AI "who's a good pilates teacher in Lviv" is the top of the
funnel. The surfaces that must be discoverable are the **practitioner public pages
(`/p/{slug}`)**, **discovery (`/classes`)**, **studio pages**, and the **landing**.
Discovery splits across three channels now:

- Classic search (SEO) — still the largest by volume.
- AI answers (GEO-AI) — fast-growing; ~30% projected drop in traditional search
  volume by end of 2026 per Gartner estimates cited in trade press, and AI
  Overviews materially cut click-through on even top-ranked results.
- Local/Maps (Local-Geo) — ~46% of Google searches have local intent; ~76% of
  "near me" searchers visit a business within 24h. Highest purchase intent of the
  three.

A practitioner-first platform wins discovery by making each practitioner/studio a
strong **entity** that all three channels can find, trust, and cite.

---

## 1. SEO — classic search

Goal: practitioner/studio/class pages rank for relevant queries.

**Technical foundations (build once, in the platform):**
- Server-rendered, crawlable HTML for public pages (`/p/{slug}`, `/classes`,
  studio pages, landing). Blazor: ensure these are server-rendered/prerendered, not
  client-only — AI and search crawlers need real HTML, not a JS shell.
- Clean, stable, semantic URLs (`/p/{slug}`, `/classes/{city}/{discipline}` if you
  add faceted discovery later).
- One canonical URL per page (`rel=canonical`); avoid duplicate tenant content.
- `sitemap.xml` (auto-generated, listing all public practitioner/studio/class
  pages) + sensible `robots.txt`.
- Fast, mobile-first pages (students are on phones — matches the design mandate).
  Core Web Vitals: good LCP/CLS/INP. The washi static-by-default design helps here.
- Per-page `<title>` + meta description, one `<h1>`, sensible heading hierarchy.
- Open Graph / Twitter cards for shareable previews of practitioner/class pages.

**Content:**
- Each practitioner page is a real entity page: name, disciplines, bio, location(s),
  schedule, credentials/Довіра signals. Unique per practitioner — never templated
  thin pages.
- Discovery/landing content targets intent ("vinyasa classes in <city>",
  "beginner pilates <city>").
- Avoid thin/duplicate pages across tenants; each must carry unique, substantive
  content or it dilutes authority.

**Structured data (critical — feeds all three channels):** see §4.

---

## 2. GEO-AI — Generative Engine Optimization (getting cited by AI)

Goal: when someone asks an AI assistant "best yoga studio in <city>" or "who
teaches Ashtanga in <city>", FlowOS-hosted pages are a source it cites.

How LLM/answer engines pick sources (synthesised from current practice):
- They **synthesise** an answer from multiple sources rather than returning links,
  and prefer content that is **easy to parse, factual, and authoritative**.
- **Structure wins**: clear headings, direct question→answer phrasing, definitions,
  lists, tables, FAQs. Content that "answers the question in the first sentence"
  is more quotable.
- **Authority/trust signals**: consistent facts across the web, citations,
  named expertise, real reviews, entity consistency (same name/location everywhere).
- **Brand/entity presence across platforms** raises citation likelihood — mentions
  beyond your own site (directories, reputable local sites, structured profiles).

FlowOS tactics:
- Write practitioner/studio/class pages with **clear, factual, well-structured**
  content: who, what discipline, where, when, level, price — stated plainly and
  early, not buried in marketing prose.
- Add **FAQ sections** to discovery/landing/studio pages ("Is this good for
  beginners?", "Where is the studio?", "How much is a class?") — directly
  AI-quotable, and eligible for FAQ structured data.
- Keep facts **consistent** across the site and external profiles (name, address,
  disciplines) — entity consistency is what lets an AI trust and cite you.
- **Google's own guidance** ("Optimizing your website for generative AI features on
  Google Search", 2026) overlaps heavily with good SEO + structured data — there's
  no separate secret; structured, trustworthy, well-marked-up content is the path.
- Don't block reputable AI crawlers from public pages if citation visibility is the
  goal (a product/policy decision — weigh against the constitution's stance on data;
  this is about *public* marketing pages, not user data).

Measurement differs from SEO: track **mentions/citations in AI answers** and
branded-search lift, not just rankings/clicks (tooling for this is immature in
2026 — treat metrics as directional).

---

## 3. Local / Geographic SEO (the Map Pack, "near me")

**This is likely the highest-ROI channel for FlowOS** — studios have physical
addresses; teachers operate in specific cities; intent is high and converts fast.

How Google ranks local (its three signals): **relevance** (does the profile match
the query), **distance** (proximity to the searcher), **prominence** (reviews,
citations, links, profile completeness). Reported weightings in the 2026 Whitespark
survey (directional, vary by industry): proximity is dominant, **Google Business
Profile signals ~32%**, reviews ~16–20%, on-page ~19%.

**Google Business Profile (GBP) — the single biggest lever (~32%).**
- Each **studio** (physical venue) should have a complete, verified GBP: correct
  **primary category** (e.g. "Yoga studio", "Pilates studio"), address, hours,
  phone, photos, services, description.
- Category choice and profile completeness are top drivers; keep it accurate.
- This is a **per-studio** asset owned by the studio, not something FlowOS hosts —
  but FlowOS should *guide studios* to set it up and keep NAP consistent with their
  FlowOS page.
- **The booking link in the profile** is the one thing that turns a map visit into a
  FlowOS booking: the studio puts `/s/{slug}?utm_source=maps&utm_medium=flowos` in the
  profile's appointment-link field (one link per location; a practitioner with no venue
  uses the link-in-bio of their social profile, leading to `/p/{slug}`). «Reserve with
  Google» is not offered in Ukraine and excludes memberships; an API route exists only
  for Google and is not built. Matrix, constraints and follow-ups:
  [`booking-button-on-maps-research-2026-11.md`](booking-button-on-maps-research-2026-11.md) (#7231).

**NAP consistency (Name, Address, Phone)** must be **identical** across the studio's
GBP, its FlowOS page, and any directories. Even minor discrepancies suppress
rankings — so FlowOS studio pages should render the canonical NAP that matches GBP.

**Reviews** — second biggest factor *and* a conversion driver (71% of consumers
avoid sub-3-star businesses). Volume, recency, rating, and responses all matter.
(Note: FlowOS has its own Довіра/reputation system — that's internal trust;
Google reviews are a separate external signal. Don't conflate them, but a studio
benefits from both.)

**On-page local signals (what FlowOS can build into the product):**
- **`LocalBusiness` structured data** on studio pages (and per practitioner where
  they have a fixed location) — name, address, geo coordinates, hours, etc. See §4.
- City/area-specific landing or discovery pages (`/classes/{city}`), each with
  unique local content, not templated duplicates.
- Embed an accurate map + address on studio pages.
- AI Overviews increasingly pull **local** business info into generated answers —
  so good Local-Geo + structured data also feeds GEO-AI for local queries. The
  three channels reinforce each other here.

**Practitioner-first nuance:** a teacher works across several studios. Model this
honestly — the practitioner page lists the studios/locations they teach at (each
with its own address), rather than faking a single address. Multi-location entity
data, not one fabricated location.

Debunked / don't bother: geotagging photo EXIF, keyword-stuffing Google Posts —
controlled studies (Sterling Sky, ex-Google confirmation) found no ranking effect.
Don't waste effort there.

---

## 4. Structured data (schema.org) — the shared foundation for all three

This is the highest-leverage technical investment because it feeds SEO, GEO-AI, and
Local-Geo simultaneously. Build it into the page templates:

- **`LocalBusiness`** (or a subtype like a fitness/sports business) on studio pages:
  name, address (`PostalAddress`), `geo` (lat/long), `openingHours`, telephone, url.
- **`Person`** for practitioners (name, jobTitle/discipline, sameAs links to their
  socials, location served).
- **`Event`** for classes/sessions (name, startDate, location, offers/price) — makes
  classes eligible for rich results and AI/event surfaces.
- **`Offer` / price** for memberships/classes (display UAH; the page shows price).
- **`FAQPage`** for the FAQ blocks (feeds both rich results and AI citation).
- **`BreadcrumbList`** for discovery hierarchy.
- **`AggregateRating`/`Review`** only if you surface genuine reviews (don't fake).

Emit valid JSON-LD in the server-rendered HTML of each public page, generated from
the same domain data the page already has. Keep it accurate and consistent with
visible content (mismatches are penalised).

---

## 5. What FlowOS builds vs what studios/practitioners do

| Responsibility | FlowOS (platform/product) | Studio / Practitioner (the tenant) |
|---|---|---|
| Crawlable server-rendered public pages | ✅ build | — |
| Per-page titles/meta/OG, sitemap, canonical | ✅ build | — |
| JSON-LD structured data (LocalBusiness/Person/Event/FAQ) | ✅ build from domain data | provide accurate info |
| FAQ blocks, clear factual copy | ✅ template + prompts | fill in their specifics |
| Fast mobile pages (Core Web Vitals) | ✅ build | — |
| Google Business Profile | guide/onboard | ✅ own & verify |
| NAP consistency | render canonical NAP | ✅ keep identical on GBP/directories |
| Reviews (Google) | (link/encourage) | ✅ earn & respond |
| City/discipline discovery pages | ✅ build | — |

FlowOS's job: make every practitioner/studio an SEO/GEO/Local-ready **entity** out
of the box. The tenant's job: own their GBP, reviews, and accurate info.

---

## 6. Measurement (per channel — they differ)

- **SEO:** impressions/clicks/positions (Google Search Console), indexed pages,
  Core Web Vitals.
- **Local-Geo:** Local Pack/Maps rank (grid/heatmap tools like Whitespark/
  BrightLocal — rank varies by searcher location), GBP insights (calls, direction
  requests, profile views), review volume/velocity/rating.
- **GEO-AI:** brand/citation mentions in AI answers, branded-search lift, referral
  traffic from AI engines. Tooling immature — directional only.

Timeframes: GBP changes 1–4 weeks; on-page 4–8 weeks; reviews/citations/links and
overall local prominence 3–12+ months. Set expectations accordingly.

---

## 7. Priorities for FlowOS — after the 2026-11 baseline

Measured state and the full spec: [`visibility-baseline-2026-11.md`](visibility-baseline-2026-11.md)
(production, 2026-11-09; epic #9970). The order below replaces the 2026-06 list, which put the
technical foundation first — that foundation is built, and the baseline shows where it leaks.

1. **Stop the leaks the baseline measured** — public photos served as 3 MB originals (lab LCP 49–65 s
   on a phone), soft 404s, a DEC-139 hide that no public surface honours yet, a phone-shaped profile
   slug still linked from the catalogue.
2. **Structured data where a crawler may read it** — `Event` on the classes pages (today only on a
   robots-blocked page and without `location`), `LocalBusiness` with `@id`/`geo`/subtype, `Person` in
   the page's language, `Organization`/`WebSite` on the landing.
3. **AI search** — the crawler policy stated by the application (today a CDN-managed block refuses the
   crawlers, unrecorded), `llms.txt`, descriptions built from data.
4. **The class catalogue** `/classes/{city}/{group}` with an existence threshold — the page type that
   answers «йога у Києві». Needs a board first.
5. **The tenant's own visibility** — completeness checklist; the share kit is #7634 / #7635 / #7637.
6. **Measurement** — non-brand impressions and clicks from Search Console (GA4's «organic» is not an
   acquisition number here), bookings with an organic first touch from the product's own attribution.

---

## OPEN / decisions
- **AI crawler policy — decided 2026-11-09 (owner):** yes on public marketing and catalogue pages;
  booking pages, personal links and everything behind sign-in stay closed; DEC-139 hiding holds.
  Production did the opposite on that date through a CDN setting — baseline §2.7, §6.1.
- **Faceted discovery URLs — specified:** `/classes/{city}/{group}`, filters as query strings with the
  unfiltered canonical, no pagination URLs — baseline §4. **Decided 2026-11-10 (owner):** a page fed by a
  single space may be indexed when it meets the threshold; a district comes from a fixed per-city
  list the space's owner picks from — the district route waits for that field.
- **Geography and language — decided 2026-11-09 (owner):** all of Ukraine in the data, a page only
  above the threshold; Ukrainian only, no `hreflang`.
- **`llms.txt` — decided 2026-11-09 (owner):** the product and links to the catalogue, no people or
  spaces by name.
- **Reviews:** unchanged — no `AggregateRating`/`Review` without real reviews; internal Довіра and
  external reviews stay separate.
- **`/classes` is a marketing route for DEC-331 — decided 2026-11-10 (owner):** GTM and the consent
  banner as on `/practitioners`; the decision-log entry comes with the catalogue (#9976).
- Reconcile public routes here with information-architecture.md and
  practitioner-public-page-spec.md (`/p/{slug}`, `/classes`).

---

## References (verify; this space moves fast)
- GEO/AEO overviews: Jasper, WordStream, Wikipedia "Generative engine optimization"
- Google: "Optimizing your website for generative AI features on Google Search" (2026)
- Local: Whitespark 2026 Local Search Ranking Factors survey; local SEO statistics 2026
- schema.org: LocalBusiness, Person, Event, FAQPage, Offer
- Google Search Console; Google Business Profile help
- `docs/architecture/seo-analytics-attribution.md` — SEO strategy + platform plumbing architecture (TRC-SEO-001, #340)
- `docs/product/search-discovery.md` — product SEO/GEO requirements baseline
- `docs/product/growth-and-external-integrations.md` — growth funnel, analytics, Google/Meta integration blueprints
- `docs/ui/pages/index/spec.md` — landing page surfaces
- `docs/product/information-architecture.md` — public URL structure
