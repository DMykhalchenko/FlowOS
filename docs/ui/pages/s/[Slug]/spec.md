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
3. **Gallery** — the studio's own published images (drum), the same component as `/p/{slug}`.
4. **Розклад** — the nearest booking-open slots: discipline · teacher, hall · free places, when,
   and a «Записатись» affordance per row. Each row leads to `/s/{Slug}/book/{SlotId}`.

   > **Blocked field — the teacher.** The mockup's rows read «Хатха · Марія Савченко», but the
   > public projection cannot supply that name today: `PublicClassSlot` carries
   > `(Id, Title, StartUtc, EndUtc, Capacity, BookedCount, Status, PriceKopecks)` and nothing
   > about the instructor (`classes/spec.md` → *Read contract*). Verified live on 2026-08-05:
   > a slot created **with** a teacher and a hall renders on `/s/sintez/classes` as
   > time · title · price · capacity, with neither name anywhere in the HTML.
   >
   > **#3635** adds the field. Until it lands, this page's rows show discipline · time · price ·
   > capacity, exactly like `/s/{Slug}/classes` — the teacher line is **not** to be faked from
   > another source, and the hall follows the same rule. Ship the page without it rather than
   > wait: the front door is worth more than the field it is missing.
5. **Викладачі** — the teachers of this studio, each row leading to `/p/{slug}` where one exists.
   This is the studio half of the discovery graph (§6: *a studio's page lists its teachers — and
   back*).

## Required states

The §8 table applies in full. Four are page-specific and must be designed, not defaulted:

| State | Behaviour |
|---|---|
| **slug not found** | The studio 404 is a *public* 404 — it must not disclose whether a tenant with that slug exists in a non-public state. One message for "no such studio", whatever the underlying reason. |
| **tenant suspended / setup incomplete** | Same public 404. A suspended studio is not a broken page; it is a studio that is not there right now, and the visitor is not owed its operational state. |
| **nothing published yet** | Hero renders; empty regions state so plainly («Розклад ще не опубліковано») instead of rendering empty section headers. A studio that has published nothing is a legitimate state, not an error. |
| **no bookable slots, but classes exist** | The CTA still leads to `/s/{Slug}/classes`; the Розклад region says there is nothing open right now. Never hide the CTA — a visitor who cannot book today may want the schedule anyway. |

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

- #3629 — this page: read model, component, canon (this spec + mockup).
- #3635 — the instructor is absent from the public class projection, so the Розклад rows here and
  on `/s/{Slug}/classes` cannot name who teaches. Found while verifying this spec against the live
  staging surface; the mockup draws the field, the model does not carry it.
- #3610 — public studio directory; unblocked by the ruling above, ships after this page so that
  directory results have somewhere to land.
- `/p/{slug}` still shows «Студії» as a disabled placeholder (see that page's spec → *Mockup vs
  this spec*). The teacher half of the same discovery graph is therefore still open; this page
  should not wait for it.
