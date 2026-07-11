# Studio public classes (`/s/{Slug}/classes`) — page spec

| field | value |
|---|---|
| **Route** | `/s/{Slug}/classes` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/StudioClassesPage.razor` |
| **Layout** | LandingLayout |
| **Auth** | anon |
| **Archetype** | Tenant-Mobile (public discovery surface) |
| **Mockup** | *(none yet)* |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 |
| **Status** | scaffolded — spec pending → this pass |

## Purpose

A studio's public, bookable-class listing — the tenant-scoped counterpart to the practitioner's `/p/{slug}` public profile (page-canon §6 "Content Hub: hosted pages" — studio side, `/s/{slug}`). This is the **discovery** page; booking a specific class hands off to [`../book/[SlotId]/spec.md`](../book/[SlotId]/spec.md).

## Domain grounding

- Backing query: `IPublicScheduleClient.GetPublicClassesAsync(Slug)` → `(StudioName, IReadOnlyList<AvailableSlotDto>)`; a `null` name means the studio slug doesn't resolve.
- NAP (name/address/phone) profile fetched separately (`GetStudioNapProfileAsync`) purely for SEO structured data + an optional "View on Google Maps" link — not used for on-page display beyond that.
- Slots are grouped **by local day** and rendered oldest-first within each day group — a flat availability list, not the feed/calendar projection described in page-canon §6/§7 (this route is explicitly listed as "survives as a route" in the route→flow collapse table, i.e. it is *not* expected to become a feed projection).

## Component inventory

Studio header (avatar-initials + name + subtitle + optional GBP link) + per-day `cls-day-group` sections, each holding `cls-card` rows (time · title · availability + Book link). Availability uses **text + colour** correctly (`cls-spots`/`cls-spots--urgent`), matching the component-canon §6 availability-indicator rule (never colour alone) even though this predates the formal `FlowFeedItem` vocabulary.

## Behaviour

1. Fetch classes by `Slug`; `null` studio name → not-found branch.
2. Group available slots by calendar day (local time), sorted ascending; each group's day label uses "Today"/"Tomorrow" special-casing, else a full weekday+date.
3. Each slot card shows a start–end time range, class title, and an availability label: `≤2` spots → urgent singular/plural copy; otherwise an "X of Y available" copy. Every card's action is a plain link to `/s/{Slug}/book/{slotId}`.
4. Rich SEO head: meta description, OG tags, Twitter card, canonical link, and three JSON-LD blocks (`LocalBusiness`, `BreadcrumbList`, and — only when slots exist — `ServiceList` of distinct class titles).

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | `!_loaded` → "Loading…" text (plain, not a skeleton — see Discrepancies). |
| empty data | Studio resolves but has zero slots → a single "no classes" message inline where the day-groups would render — matches the canon "friendly empty-state message" intent, though it offers no next-action link (see Discrepancies). |
| not found | Studio slug doesn't resolve → dedicated not-found branch + link home. |

Other rows (background refresh, partial failure, mutation-*) don't apply — this page performs no mutations itself; booking happens on the child route.

## Discrepancies / backlog

- The empty-data state ("no classes scheduled") has no follow-up action (e.g. a link back to the studio's own future public profile, or a "notify me" affordance) — page-canon §8 calls for "the one relevant next action (never just a blank list)"; today it's just a sentence.
- **Loading state is plain text, not a skeleton** — still live here. The old cross-reference ("same gap as the Content Hub public pages") is no longer accurate: `/pages/{TenantSlug}/{Slug}` does render a real skeleton (`pub-content-skeleton` / `pub-skel-*`, `src/Web/FlowOS.Web/Components/Pages/Public/PublicContentPage.razor:33-43`), so this route is the one left behind, not part of a shared public-route gap. Corrected in the canon-rot sweep #2449; `PublicContentPage`'s skeleton is the pattern to copy.
- Urgency threshold (`Available <= 2`) is a hardcoded magic number in the component, not sourced from any documented capacity policy — flag if this should be centrally configurable rather than duplicated per usage site (also appears identically on the booking page, see [`../book/[SlotId]/spec.md`](../book/[SlotId]/spec.md)).
