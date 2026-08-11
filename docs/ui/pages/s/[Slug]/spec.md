# Studio public home page (`/s/{slug}`) — page spec

| field | value |
|---|---|
| **Route** | `/s/{Slug}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/StudioPublicHomePage.razor` |
| **Layout** | LandingLayout |
| **Auth** | anon (`[AllowAnonymous]`) |
| **Archetype** | Tenant-Mobile — see [`archetypes.md`](../../../archetypes.md) |
| **Mockup** | [`mockup.html`](mockup.html) — see [Mockup provenance](#mockup-provenance) |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 |
| **Status** | built (#3629) |

---

Trace ID: TRC-UI-PUBLIC-PAGE-001
Related: TRC-UI-SYSTEM-001, TRC-FEED-PROJECTION-001
Depends on: `page-canon.md` §6 (Content Hub: hosted pages), §8 (archetypes & required states), `pages/p/[Slug]/spec.md`
Issue: #3629 · Parent epic: #3598

---

## Purpose

`/s/{slug}` is the studio's public front door: the page a studio puts in its Instagram bio.
Until #3629 the route did not exist, so that link had to point at `/s/{slug}/classes` — a
visitor arrived inside a schedule without ever being told what this studio is, where it is,
or who teaches there.

This is **not a new design**. `page-canon.md` §6 already specifies it: the anonymous public
page — `/p/{slug}` for practitioners, `/s/{slug}` for studios — is the **Content Hub hosted
page**, same profile-projection shape (nebula aura hero, CTA, gallery, transition rows) served
on `LandingLayout` without the authenticated shell. This spec writes down the studio half of
that design, which the canon itself flagged as unbuilt.

The page is a **read surface over existing projections**. It introduces no aggregate, no
command, and no tenant-scoped mutation.

## Mockup provenance

The mockup is **recovered, not invented**. `docs/ui/pages/s/[Slug]/mockup.html` existed as the
ratified artefact for this design — its own `<h1>` read *«Публічні профілі — учитель і студія»*
and it carried a complete `studioBody()`. It was deleted in PR #3620 (#3604) on the reasoning
that no bare `/s/{Slug}` route existed to justify a mockup at that folder level.

That reasoning inverted the defect: **the missing route was the gap, and the mockup was the
evidence of it.** Deleting the artefact removed the only visual record of a page the canon
text still described as intended. The file here is that artefact restored from
`5e1d2eef` and re-scoped to the studio — the teacher variant is kept as one comparison column,
because the two pages are deliberately the same language and a reviewer should be able to see
that in one glance.

Two adaptations were made to the recovered file: the web variant now renders the **studio**
(it previously showed only the teacher), and its right column carries Розклад + Викладачі —
the same sections the mobile variant stacks below the fold.

## Domain grounding (do not invent entities)

- A **Studio is a Tenant** (`docs/domain/ubiquitous-language.md` → *Studio*: "yoga/wellness
  business operating inside one tenant"). `/s/{slug}` resolves the tenant by its `Slug`.
- The fields the page shows about the studio itself — `Name`, `Slug`, `Status`,
  `AddressLocality` — are the ones `Tenant` actually carries today (verified in #3610 while
  ruling on listing consent).
- **Teachers** come from `StudioInstructor` (Scheduling), which already carries an avatar
  (`AddStudioInstructorAvatarUrl`). A teacher row links to that person's `/p/{slug}` when the
  instructor is a platform actor with a public page, and is a plain row when they are not —
  a studio may employ someone who has no FlowOS profile, and inventing a dead link for them
  would be worse than no link.
- **Schedule rows** are booking-open slots, the same source `/s/{Slug}/classes` reads. The page
  shows the nearest few, not the full schedule — the full list is what `/s/{Slug}/classes` is
  for, and duplicating it here would give the visitor two schedules that can disagree.
- **The read model is `StudioPublicHomeClient`** (`src/Web/FlowOS.Web/Scheduling/`), built in #3629.
  It is assembled in the Web layer, not in a module, by the same rule the practitioner page obeys:
  the page needs Platform (name, locality, phone) and Scheduling (roster, open classes) in one view
  and **never joins them at the database level**. One DI child scope per call (ADR-0014), so the
  tenant lookup and the reads it composes share one `DbContext` and cannot race the circuit's.

### Public vs private — the boundary

Identical in kind to `pages/p/[Slug]/spec.md`, and it is a hard rule, not a preference:

- **No studio operating metrics** — occupancy, revenue, attendance rates, client counts. None
  of it appears on a public page in any aggregated or rounded form.
- **No Довіра signal**, of the studio or of its teachers (DEC-035: trust is self-only and never
  a discovery or ranking signal).
- **No client identities.** «4 вільних» is a capacity fact about a slot; who booked it is not.
- Anything shown here must already be public somewhere else. That is what makes this page safe
  to aggregate — and it is the same reasoning the listing ruling rests on (below).

## Page regions

Order is the reading order on mobile; the web variant moves the last two into a second column.

1. **Hero** — nebula aura, studio mark, name, «Студія · <kind>», locality with an outbound map
   link. This answers *what is this and where* before anything else.
2. **CTA — «Записатись на заняття»** — the primary action, in the thumb zone. It leads to
   `/s/{Slug}/classes`, never directly into a booking: choosing a class is the visitor's step,
   not ours.

   > **Booking gate (#3745, owner ruling 2026-08-06).** `Tenant.BookingOpensAtUtc` (null = always
   > open) gates whether the studio accepts a booking at all — independent of any slot's own
   > `BookingOpen` status. While gated, the CTA reads **«Переглянути розклад»**
   > (`StudioHome.PrimaryCtaPreview`) instead — same target (`/s/{Slug}/classes`), a different
   > promise: the page cannot offer to book what the server refuses. `syntez` carries the gate
   > until 28.08.
3. **Gallery** — the studio's own published images (drum), the same component as `/p/{slug}`.
4. **Розклад** — the nearest booking-open slots: discipline · teacher, hall · free places, when,
   and a «Записатись» affordance per row. Each row leads to `/s/{Slug}/book/{SlotId}`.

   > **Gated (#3745).** While `Tenant.BookingOpensAtUtc` is in the future, a row is not a link:
   > it shows title + when only (no seats count, no `/book/{SlotId}` href) — the schedule stays
   > visible, the booking affordance does not, because the server refuses that route too
   > (`PublicScheduleClient.GetSlotDetailAsync`). Below the list, an honest line reads
   > «Простір відкривається <дата>. Тоді ж відкриється запис на заняття.»
   > (`Schedule.SpaceAndBookingOpenAt`, the tenant's studio-local date), sourced from the same
   > field the gate itself reads — moving the date is a one-value
   > edit that keeps text and behaviour together.

   > **Blocked field — the teacher.** The mockup's rows read «Хатха · Марія Савченко», but the
   > public projection cannot supply that name today: `PublicClassSlot` carries
   > `(Id, Title, StartUtc, EndUtc, Capacity, BookedCount, Status, PriceKopecks)` and nothing
   > about the instructor (`classes/spec.md` → *Read contract*). Verified live on 2026-08-05:
   > a slot created **with** a teacher and a hall renders on `/s/syntez/classes` as
   > time · title · price · capacity, with neither name anywhere in the HTML.
   >
   > **#3635** adds the field. Until it lands, this page's rows show discipline · time · price ·
   > capacity, exactly like `/s/{Slug}/classes` — the teacher line is **not** to be faked from
   > another source, and the hall follows the same rule. Ship the page without it rather than
   > wait: the front door is worth more than the field it is missing.

   > **Row grammar — `component-canon.md` §6d (`#3786`, owner ruling 2026-08-10).** Rows follow
   > the public feed-row law: a flat line-row separated by a hairline (`border-bottom`), never a
   > rounded card/box — the `pub-fd-*` class family shared across all §6d-scoped public pages, not
   > this page's own prefix. No scroll-driven depth ladder and no «зараз» focus row: an anonymous
   > visitor has no role-scoped commitment for a feed to centre on, so ordering (chronological,
   > ascending from now) carries "current" instead of tone. The mockup's `schedRow` accent circle
   > (a teacher photo) stays aspirational until `#3635` lands the instructor field — the live row
   > renders title · when · seats only, no accent avatar.
5. **Викладачі** — the teachers of this studio, each row leading to `/p/{slug}` where one exists.
   This is the studio half of the discovery graph (§6: *a studio's page lists its teachers — and
   back*).
6. **Сторінки** (#3720) — the studio's **published** Content Hub pages, one row each (title only),
   leading to `/pages/{Slug}/{PageSlug}`. Last, because it answers *read more about us* — the
   question a visitor asks after *what/where*, *when*, and *who*. Absent entirely when the studio
   has published no pages (see Required states).

   > **Why a region and not one link into a hub.** The front door shipped (#3629) with no route to
   > the studio's content pages at all, while the directory lists a studio *precisely because* it
   > published some (#3610 — a published page is one of the two listability signals). So a visitor
   > could be sent to a studio **on the strength of pages the studio's own page did not link to**.
   > The smaller alternative — a single «Про студію» link into a tenant page-index route — was
   > considered and rejected: it requires a **new route** that does not exist, to hold a list that
   > is typically two or three rows. A region needs no route and shows the titles themselves, which
   > is the information the visitor is choosing between.
   >
   > **Cost was measured, not assumed** (#3720): `GetTenantContentPagesQueryHandler` already exists,
   > is already DI-registered, and honours a `ContentPageStatus` filter in SQL
   > (`ContentPageRepository`). No domain or infrastructure query is added — only a Web-layer read
   > on `IPublicContentClient`, the same shape as the existing `GetPublishedPageBySlugAsync`.
   >
   > **Order is `UpdatedAt` descending**, inherited from the repository rather than chosen here — so
   > the list reorders itself when the studio edits a page, and what survives the bound is what they
   > last worked on. That is a defensible order for a doorway (freshest first) but it is *inherited*,
   > and it is written down so the next reader does not mistake it for a decision. If a stable order
   > is ever wanted, it costs a new query — which is exactly what this region avoided.
   >
   > **Two rules the read must obey.** (a) Filter **`Published`** explicitly — the unpaged
   > `GetAllTenantContentPagesQuery` carries no filter and would put drafts on a public page.
   > (b) The list path is **paged**, so this region takes a bound (the same posture as Розклад's
   > nearest-few): it is a doorway into the studio's content, not its archive.
   >
   > **The 15.08 ruling makes this region load-bearing, not decorative** (owner, 2026-08-06): the
   > storefront opens on 15.08 **without booking** — pages, a schedule to look at, and contact; open
   > booking not before 28.08. So for that fortnight a studio's published pages are the only content
   > behind its front door, *and* the only thing making it listable at all (verified on staging: Синтез
   > appears in `/practitioners` with zero booking-open classes, on the published-pages half of the
   > listability predicate). A front door that does not link them would, in that window, be a page with
   > nothing behind it.
   >
   > **Open for review** — this region is the one part of #3720 that adds a *region* to a spec
   > ratified two days ago, rather than an `href`. If review prefers the single-link form, it is
   > the same PR.

## Required states

The §8 table applies in full. Four are page-specific and must be designed, not defaulted:

| State | Behaviour |
|---|---|
| **slug not found** | The studio 404 is a *public* 404 — it must not disclose whether a tenant with that slug exists in a non-public state. One message for "no such studio", whatever the underlying reason. **#3719 — the HTTP status line must say 404 too**, not just the markup: this page's own not-found body used to render correctly under a `200 OK` status, indistinguishable from a real page to an external client (a crawler, a link checker, the sitemap-coverage check #3719 itself asked for). `PublicSurfaceExistenceMiddleware` (`src/Web/FlowOS.Web/Middleware/`) now resolves the tenant BEFORE the request reaches this page at all and, when it does not exist, answers with its own shared 404 body — this page's own `sh-not-found` block is unreachable for a direct navigation and stays only for the (pre-existing, out of scope) client-side SPA-navigation case where no new HTTP response is issued. See that middleware's own comment for why two earlier attempts (setting the status from inside this page's render) both failed against a live server: InteractiveServer discards a component's body once a non-2xx status is set, regardless of when. |
| **slug renamed by the platform (#3898)** | The one case that is *not* a 404: a slug the platform itself corrected (`sintez` → `syntez`) answers **301** to the same path under the current slug, query string and any deeper segment carried through. The old address is what the studio printed in its Instagram/Facebook bio, so it is a link we published and must move rather than break. Decided in the same layer as the row above, and only between two live facts: **nobody currently holds** the old slug, and somebody **does** hold the new one. While a tenant still answers on the old name, its own states (suspended, unpublished page, unknown page) stay its own 404 rather than being cached forever as "moved to another studio"; and where the target holds nothing — the reference studio is in one seed profile only, so that is every `demo`/`dev-rich` database — the 404 stands, because a permanently cached 301 into a 404 is worse than the 404 it replaced. Wider than the routes that layer's existence check governs, deliberately — `/s/{Slug}/book/{SlotId}` is persisted as the payment provider's return URL, so a checkout begun before the rename comes back to the old address after it. An entry is removed once nothing outside the app points at it. |
| **tenant suspended / setup incomplete** | Same public 404, same mechanism. A suspended studio is not a broken page; it is a studio that is not there right now, and the visitor is not owed its operational state. |
| **nothing published yet** | Hero renders; empty regions state so plainly («Розклад ще не опубліковано») instead of rendering empty section headers. A studio that has published nothing is a legitimate state, not an error. |
| **no published content pages** (#3720) | The **Сторінки** region does not render — no heading, no empty message. This is the one region that differs from *nothing published yet* above: an absent schedule is worth stating («Розклад ще не опубліковано») because a visitor came to find out when they can come, and silence would read as a broken page. Nobody arrives at a front door looking for an "about" page they have no reason to think exists, so an empty one announces a hole instead of filling it. |
| **no bookable slots, but classes exist** | The CTA still leads to `/s/{Slug}/classes`; the Розклад region says there is nothing open right now. Never hide the CTA — a visitor who cannot book today may want the schedule anyway. |
| **booking not yet open (#3745)** | Distinct from the state above — classes ARE open (`ScheduleSlotStatus.BookingOpen`) but the tenant-level gate is not. Schedule renders; every row is inert; the CTA reads «Переглянути розклад»; an honest «Простір відкривається <дата>. Тоді ж відкриється запис на заняття.» line appears (#3763). Server refuses the booking route regardless of what the UI shows (`PublicBookingEndpoints`, `PublicScheduleClient.GetSlotDetailAsync`). |

## Chrome, locale, SEO

- `LandingLayout` owns the header (wordmark · Практики · Увійти/Почати for anonymous ·
  `FlowLanguageSwitcher`). **This page authors content only** — it must not render a bar of its
  own (#3612), and the locale switcher must remain hit-testable over the page's content (#3614).
- The page is indexable and must carry its own title/description and be reachable in the sitemap
  sweep that #3606 established for public routes.

## Listing rule — what this page must NOT become

The owner ruling of 2026-08-05 (#3610) makes a studio publicly listable when it has **already
published a public surface**: a Content Hub page, or classes open for booking.

**The existence of `/s/{slug}` is not such a surface.** Every studio will have this route the
moment #3629 ships, so treating it as evidence of consent would make the rule self-fulfilling —
it would filter nothing while appearing to filter something. The listing signal remains an
**intentional** act of publication: a Content Hub page, or booking-open classes. This page
merely renders whatever those acts already made public.

## Discrepancies / backlog

- #3745 — booking-acceptance gate (`Tenant.BookingOpensAtUtc`): CTA/Розклад rows/honest string, above.
- #3763 — the honest string now also names the space's own opening, not only booking's: same field,
  one combined sentence (above).
- #3629 — this page: read model, component, canon (this spec + mockup).
- #3635 — the instructor is absent from the public class projection, so the Розклад rows here and
  on `/s/{Slug}/classes` cannot name who teaches. Found while verifying this spec against the live
  staging surface; the mockup draws the field, the model does not carry it.
- #3610 — public studio directory; unblocked by the ruling above, ships after this page so that
  directory results have somewhere to land. **It shipped pointing at `/s/{Slug}/classes` anyway** —
  every one of the 12 listed studios skipped this page — and #3720 repointed the row. The intent was
  written here (Purpose, above) and in that page's own spec; nothing enforced it, and a link that
  goes *somewhere real* raises no error.
- `/p/{slug}` still shows «Студії» as a disabled placeholder (see that page's spec → *Mockup vs
  this spec*). The teacher half of the same discovery graph is therefore still open; this page
  should not wait for it.
- #3728 (fixed) — §5's «each row leading to `/p/{slug}` where one exists» was written but not built:
  `StudioPublicTeacher` carried `LinkedActorId` with no profile slug to link to, so every row rendered
  as a plain `<span>`. `StudioPublicHomeClient` now resolves the linked `PractitionerProfile` and
  carries its slug when (and only when) the profile is `Active`.
