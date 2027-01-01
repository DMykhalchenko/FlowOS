# Practitioner public page (`/p/{slug}`) — page spec

> **D52-X99 (#9873 layer 5, I2 of D52-K14; boards `PublicProfileNeu` at 390, `DeskPublicList` at 1440, owner 2026-12-15):** «Розклад» is the whole read (90 days, up to 20 classes) grouped by day under a day header («Сьогодні · вт 15 грудня», «Четвер · 17 грудня»); a row is time · title over the place · one raised price key. A strip of the next seven days stands above the list and **jumps** to its day, it does not filter — a day with no class is dimmed and cannot be pressed. This replaces the five-row cap and the «show more» key of #5496 (`PractitionerScheduleByDay`, shared by the phone list and the desk tab).

> **#13976 (DEC-456; boards `PublicProfileAdLink`, `DeskPublicAdLink`, `AdPrivacyTeacher`):** to a visitor whom a Meta ad of this teacher brought, the hero on a phone, and the line of the catalogue links on a computer, carry the link «Приватність і реклама». It opens the window of the one switch; nobody else gets the link, and the page asks nothing. Who sees it: `docs/architecture/meta-conversions.md` §3.

> **D36 (DEC-310, DEC-311, owner 2026-10-13):** the desktop frame is shared with `/s`; the head carries the city and the experience («практикую з року») of the profile (the followers count was removed by DEC-449).
> **#7319 layer 3b-2 (board `SpaceBookSignedIn` / `SpaceBook`, D52-S3):** a studio class of this person books in the booking sheet **over this page**: `/p/{slug}?book={slotId}`. The hero pill, the rows of «Розклад» and the desk list link there; a studio-less class keeps its own door `/events/{id}/book`. The sheet is the page `/s/{Studio}/book/{slotId}` embedded (`BookingPage` with `ReturnHref`), the scrim dims this page and leads back to `/p/{slug}`; an address naming a class this person does not teach shows no sheet. The payment, the confirmation and the return from the provider continue on the booking page's own address (`?booked=` carries the seat). A guest's no-account confirmation, which has no address of its own, covers the page as a sheet-coloured page. From 1024 the sheet is the glass panel of the Desk boards (`DeskSpaceBook`, `DeskSpaceBookSignedIn`, D52-L2): the desk frame narrows beside it (`PublicDeskFrame` `PanelOpen`, the photo 40 %) and stays clear and live, a «×» closes it (#7319 3b-3).
> **D19 (DEC-238, DEC-242, owner 2026-10-12):** the header carries only «Поділитися» (no search); «Стежити» is «В обране» / «В обраному» with no public counter.
> **#8387 (D13-P1…P5, board `PublicProfile`, owner 2026-10-23 verification):** the first screen is the shared `PublicHero` — a full-screen photo (the FIRST photo of the gallery — the order is the cover, D52-P7 — else the board's empty-photo state), a transparent header carrying only «Поділитися», four round glass section buttons (Розклад · Про мене · Галерея · Зв'язок, each shown only when its region exists; the schedule and gallery carry a count), the eyebrow «ВИКЛАДАЧ · МІСТО · N РОКІВ», the name in Cormorant 40, the meta «дисципліни · N занять», and at the foot the tinted-glass pill «Записатися / найближче — д ммм, гг:хх» (the soonest session, #5495) plus «В обране». The layout's sticky banner steps aside for this page. **Replaced by this:** the eyebrow link «← Викладачі» (the edge back to the directory is now the small «на flowOS» under the main button, D19-S5, which leads to `/practitioners` — the route stays the owner's call, D36-K7), the centred avatar with its nebula, the role chip and the sticky booking dock; «Поділитись» moved from the plate into the header, and the plate (`#pub-contact`) now holds only the social keys. **Photo pager (#7319 layer 1, board `PublicProfile`, D13-P1, D19-S5):** from two photos on, the dots stand at the foot of the photo above the eyebrow — `role="tablist"`, one `role="tab"` button per photo, the current one 18 × 4 and the rest 6 × 4 with a 6 px gap, the profile's main photo first and then the gallery in its own order; a tap shows that photo (the hit area is 44 px tall, half the gap wide on each side). With one photo or none there are no dots. **Not on this slice (no board for the state):** the guest sign-in sheet on «Записатися»/«В обране» (a guest sees no «В обране» yet — **since #7319 3a-2 he does**: the button is drawn for everyone, its tap opens `SignInWaysSheet` titled «Увійдіть, щоб додати в обране» with the person on a card (board `PublicLoginFollow`, D52-S10), every way returns to `?follow=1`, and the page finishes the follow once signed in and drops the marker — D52-S10, the same pattern as D19-R4’s purchase → sign-in → payment; it never unfollows), the 1440 px layout (`DeskPublic`: the hero is a 480 px column until then), the «Онлайн і на Подолі» line (no data source), the sticky booking pill below the first screen.
>
> **Empty-photo state (owner 2026-12-25; boards `PublicProfile`, `DeskPublic` and the states that share their hero):** the icon alone, no caption. «Фото викладача · головне» was a drawing note on the boards and reached visitors.

| field | value |
|---|---|
| **Route** | `/p/{Slug}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/PractitionerPublicProfilePage.razor` over the shared view `src/Web/FlowOS.Web.UI/Components/Pages/Public/TeacherView.razor`; the app: `src/App/FlowOS.App/Components/Pages/TeacherPage.razor` (#13988) |
| **Layout** | LandingLayout |
| **Auth** | anon |
| **Archetype** | Tenant-Mobile — see [`archetypes.md`](../../../archetypes.md) |
| **Board** | `canvas/PublicProfile.html`, `canvas/PublicProfileQuiet.html`, `canvas/PublicLogin.html`, `canvas/TeachDiscPublic.html`, `canvas/SpacePropose.html`, `canvas/DeskPublic.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 |
| **Status** | dissolved from spec; trust-signal boundary enforced (no balance/tier) |

---

> **D52-K14 N1–N3, N8 (owner 2026-11-09, #9873; boards `PublicProfileNeu`, `DeskSpaceBookNeu`, `NeuControls`):** on the public pages only the controls turn neumorphic. «Поділитися», «В обране», the desktop «‹» and the booking panel's «✕» are **round raised keys** (`.flow-round-key`, app.css): 40 px, or 54 px (`--lg`) for «В обране»; on a photo (`--media`) they take the media shadow, on the panel they lie on its own face; pressed or chosen = pressed in with a 1 px outline (K11). **«В обране» is a heart** — its words are the key's accessible name (`aria-label`), not drawn. The theme toggle of `/account/sign-in` and of the public bar is the same key. Cards, panels, lists and text stay flat.

> **D52-K14 N9, N10 (owner 2026-11-09, D52-K14c; boards `NeuControls`, `PublicProfileNeu`, `DeskSpaceBookNeu`, `SpaceBook`):** every «Записатися» is a SOLID OPAQUE fill — the space's accent when it chose one, else the primary pair `--cta-fill` / `--cta-ink` (the default accent, olive) — with NO neumorphic shadow pair. Height by width: 54 px on a phone (the hero key), 52 px from the desktop frame (the pinned key, the booking panel's confirm); the catalog card's key stays 44 (its board). Only a key that HANGS over scrolling content — the desktop pinned «Записатися» — carries the one soft separation shadow (K6g, `--shadow-xl`); in the page's flow (the hero) there is none. The sub-line takes the key's own ink. Secondary ovals («Знайти заняття», «Увійти», «Почати») stay flat, with ONE outline token — `--oval-line`, 25 % of `--sumi` — on every page.

> **D52-K14 N6 (owner 2026-11-09, #9873; boards `NeuControls`, `PublicProfileNeu`, `DeskSpaceBookNeu`):** the price on a class row is ONE raised key on `/p` and `/s` alike (`.flow-price-key`, app.css) — 32 px high, radius 16, 13 px bold, the face of what it lies on, `--key-raise`; pressed (the row under the finger) = `--key-press` + 1 px outline (K11); a free class is the same key («Безкоштовно»); a price that cannot be booked now (closed, cancelled, started) is the disabled key — dashed edge, no shadow. It replaces the outlined price (`/p`) and the tinted pill (`/s`); the row's own layout is unchanged.
> **D52-P10 (owner 2026-11-09, #9865):** a profile that is not public (`Draft`, `Suspended`) has no public page for anyone but its OWNER, who sees it on `/p/{slug}` as it will look: the dashed note of the boards `PublicProfileOwnDraft` / `PublicProfileOwnSuspended` (+ `DeskPublicOwnDraft` / `…Suspended`) at the foot in place of «Записатися» / «В обране», with «Опублікувати» in it for a draft (a suspended profile has no key — it is not the owner's to lift); no «Поділитися», no booking, `noindex, nofollow`, no canonical. `PublicSurfaceExistenceMiddleware` lets only the owner through (it reads the sign-in cookie itself, being before authentication); everyone else gets the 404 they always did. `/practitioner/profile` redirects here.
> **D52-P9 (owner 2026-11-09, #9865):** on the owner's own `/p/{slug}` (the viewer's platform actor equals the profile's) the hero photo — `PublicHero` on a phone, `PublicDeskFrame` from 48rem — is a link to the gallery editor (`/practitioner/profile/edit?active=gallery`, accessible name «Редагувати галерею»). It is a transparent link under the scrims and every control, so nothing is drawn differently; anyone else gets the plain photo. The same editor opens from the first row of «Налаштування · Викладання» (`docs/ui/pages/settings/spec.md`).
> **#7570 (D36-S1, boards `DeskPublic`, `DeskPublicAbout`, `DeskPublicGallery`, `DeskPublicContact`):** from 48rem the page is the shared desktop frame `PublicDeskFrame` (built for `/s`, #8718) — the photo 46 % (the profile's main photo), the round mark (the person's own photo, else the initial), «ВИКЛАДАЧ · МІСТО · N РОКІВ» over the name, the line «дисципліни · N занять · N підписників», «Поділитися» top right, **tabs as links** (`?tab=sched|about|gallery|contact`) **only of the built sections** in the board's order — **Розклад** (`PractitionerDeskSchedule`: «день · час · назва / студія · ціна», a row leads to the booking, «Безкоштовно» for a free class, the trial note above the rows when it is true of every studio-backed class), **Про мене** (the bio; «Де викладаю» and «Сторінки» stand under it — the board has no tab for them), **Галерея N**, **Зв'язок** (a row per account: the network, its address without scheme and `www`, «Відкрити», and «Написати» for Telegram) — and at the foot «Записатися · найближче — …» (the first session) and «В обране». The phone page (hero and sections) is hidden from 48rem, the frame below it; the layout's site strip steps aside under the frame, as on `/s`. A page with none of the sections has no tabs and an empty panel. **Not drawn because the read has no source:** «Веду · головні · ★ · з 2012», «Для кого», «Освіта й сертифікати» of `DeskPublicAbout` (the public profile carries disciplines but not their start year, audience or education), the handle («@maria») of `DeskPublicContact` (the profile stores the address). The sessions cap of the phone list («показати ще») does not apply on the desktop: all fetched sessions are rows.

# Practitioner Public Page Spec

Trace ID: TRC-UI-PUBLIC-PAGE-001
Related: TRC-UI-SYSTEM-001, TRC-PRACTITIONER-FIRST-001, TRC-TRUST-ECONOMY-001, TRC-UI-CALENDAR-001
Depends on: archetypes.md, practitioner-first-blueprint.md, trust-economy.md
Issue: #562

---

## Purpose

Define the behaviour and states of `/p/{slug}` — the practitioner's public profile
and booking page. This is the **first page** of the washi UI build (handoff order:
Epic 3) and the canonical reference for how the UI system (`archetypes.md`) is
applied to a real surface.

This spec defines *what the page does and which states it has*. It does **not**
redefine the visual system (see `archetypes.md`), the domain
(`practitioner-first-blueprint.md`), or the trust signal rules
(`trust-economy.md`). Where those overlap, this spec links rather than restates.

The page is **public** — discoverable without authentication, indexable. It is the
practitioner's portable storefront: the studio is a venue they choose, not the
brand. The page belongs to the practitioner, not to any tenant.

---

## Mockup vs. this spec

The mockup shows what `PractitionerPublicProfilePage.razor` shipped before #4087:
hero (avatar, name, role badge, disciplines, optional bio), a **FlowPlate**
quick-actions toolbar (Заняття/Студії reserved-disabled, Follow for an
authenticated non-owner viewer, Share as the primary action), and a photo
gallery grid.

**Head facts (#7572, D36-P2/P4, DEC-311).** The `who` line under the name reads `Викладач · {місто} · {N років}`. City and years are the practitioner's own optional words
(`PractitionerProfile.Location`, `PracticeSince`); each is simply absent when unsaid, and years of 0 are omitted. No public page
shows a follower number (DEC-449, D19-F1). The catalog card (`/practitioners`) reads the same fields through
`PractitionerSearchResultReadModel`; it has no catalog-only fields. The phone head carries no numbers (D36-P4).

**#4087 closed the Sessions / "Where I teach" gap** — inline, not as a toolbar
key: the FlowPlate's reserved-disabled Заняття/Студії buttons are **removed**
(a key that only re-navigates to content already on this same page adds
nothing), and two new list regions render in their place — see
[Page regions](#page-regions). Each session row routes into
`/s/{tenantSlug}/book/{slotId}`; each studio row routes into `/s/{tenantSlug}`.
Both regions are absent entirely (no heading, no empty state) when the
practitioner genuinely has none, the same posture the Сторінки region below
already uses. The sticky "Book a session" CTA, the discipline-tag chip
component, and the two-column desktop enhancement remain unbuilt — see
[Follow-up tasks](#follow-up-tasks). The mockup shows both regions.

---

## Domain grounding (do not invent entities)

From `practitioner-first-blueprint.md`:

- The backing read model is **`PractitionerPublicPage`** (a projection in
  `PlatformDbContext`, keyed by `ActorId` — see `practitioner-infrastructure-spec.md`).
  It is platform-scoped: **no `TenantId` chrome** on this page.
- The page is discoverable only once **Намір (Intention)** is declared
  (`ProfileStatus = Active`). Before that, `/p/{slug}` does not resolve publicly
  (see [States](#states) — *pre-Намір / not found*).
- **The slug is owner-editable, and this route has no memory of the previous one (#5129).**
  Since #5129 the practitioner can change their handle from «Основне» on
  `../../practitioner/profile/edit/spec.md`; the old URL then 404s like any unknown slug —
  there is no redirect and no reserved-handle history. That page warns the owner before the
  change; nothing on THIS page can, because by the time a visitor arrives the old slug
  resolves to nothing at all.
- The query behind the page is `GetPractitionerPublicProfile` (public/student).
  Available sessions come from the Scheduling read model via the same projection —
  the page **never** joins Practitioner ↔ Scheduling at the database level.
- A practitioner may collaborate with several studios (`StudioCollaboration`,
  Active). Sessions are shown across all of them; each session names its studio as
  a **label**, not as tenant navigation.

There is **no** new aggregate here. The page is a read surface over existing
projections.

### Public vs private — the trust signal boundary

`trust-economy.md` §7 (Privacy by default) is a constitutional invariant and the
hard rule for this page:

- The page shows **no trust signal at all** (updated 2026-06-16 — RES-007 removed
  Щаблі; DEC-035: trust is self-only and never a discovery/ranking signal; Privacy
  Model: numeric Довіра balance is "visible to others = No"). The previously
  specified tier badge / numeric balance is **removed** from the public page.
  Discovery ranks by relevance, not Довіра.
- The page **never** shows raw `TrustLedgerEntry` rows, deltas, multipliers,
  participants, per-act history, **or the Довіра balance/tier**. Trust detail is
  visible only to the practitioner themselves, on `/practitioner/trust` (tier-free
  summary — a distinct component, see `ui-page-map-and-plan.md`).
- Any future opt-in, identity-detached aggregated reliability signal (e.g. a
  completion-rate band) is a **separate decision**, not part of M7.
- No private practitioner metrics (earnings, occupancy) ever appear on the public
  page.

---

## The first sentence (D52-V1, #10025)

Under the h1 — phone `Meta`, desktop `pub-desk-sub` — stands ONE sentence built by `PublicMetaDescriptions.PractitionerFacts`: «{напрями}, {місто}. Найближче заняття: {день}, {час}, {простір}, {ціна} ₴.»; with no nearest class it ends at the city, and with nothing known the old «напрями · N занять» line stays. It replaces the head's counts and followers on 1440 (the numbers are in the tabs). The page says the day in words («сьогодні, 19:00»); the meta description, which a crawler keeps, says the date — one builder, the caller writes the day. Every space inside the day and time and before ₴ is a no-break one.

## Archetype and layout

**Tenant-Mobile archetype** (`archetypes.md` §4.1), designed from 375px up;
**Tenant-Desktop** (§4.2) is the enhancement. Both themes (§6).

```
[eyebrow: ← Викладачі]                             ← named-destination link (#5690, page-canon §3)
[top bar: brand seal + share]                     (notch-aware, ~42px top pad)
[hero: avatar (sun-disc glow), name (serif H1),
       discipline chips, tier-trust badge]
[brush divider]
[about: short bio / intention statement]
[section "Gallery": photo grid]                    ← practitioner's own photos
[section "Sessions": vertical ClassCard list]      ← bookable sessions
[section "Where I teach": studio labels]           ← collaborating studios
[spacer]
[STICKY bottom CTA — "Записатись: <soonest session>", bounded-width dock-plate (component-canon §4a), safe-area — present only while the Sessions region has content; books that session (#5495)]
```

Component reuse (all from `archetypes.md` §3): `ClassCard` for each session,
`tier-trust` badge for the trust signal, a standalone foot-action dock-plate for
the CTA (component-canon §4a's `ConversionForm` precedent, generalized — not
`FlowButton`, never full-width), hero **sun-disc** motif behind the avatar
(§3.6). New component this page introduces: **discipline-tag chip** (pill,
`--r-pill`, from the `discipline-tag` icon family §2.3) — register it in
`component-catalog.md` when built.

Desktop enhancement (§4.2): two-column — sticky profile/hero left, sessions +
studios right. CTA returns to bounded width.

---

## Page regions

| Region | Content | Source |
|--------|---------|--------|
| ~~Eyebrow (#5690)~~ — removed by #8387 (the transparent hero header carries only «Поділитися»; the way back is the browser's) | «← Викладачі» — a named-destination link to `/practitioners`, above the hero. Labelled with the directory's own title (`Directory.Title`), the same rule `p/[ActorSlug]/pages/[PageSlug]/spec.md`'s back-to-author link and `s/[Slug]/spec.md`'s tenant-name eyebrow already follow: the link's text names the destination, never a bare "← Назад" (page-canon §3). | static — no query |
| Hero (#8387) | `PublicHero` — see the #8387 note above. Name, eyebrow (role · city · years), meta (disciplines · classes), photo (the first of `PublicPractitionerProfileDto.GalleryRefs`), section buttons, booking pill, favourite. ~~Avatar, practitioner name (serif), discipline chips, tier-trust badge~~ | `GetPractitionerPublicProfile` |

**Avatar sizing (#3947) — retired by #8387:** the page no longer draws the person's avatar (the board has none); it still resolves it for the share card (`og:image`). Kept for the record of why the two heroes once drifted. The hero avatar is `FlowAvatar Size="140"` — the same profile-hero size `components/Profile/spec.md` §*Identity hero* defines, so this page's identity hero reads at the same visual weight as `/me/profile`'s own-profile hero. The photo is composited by `FlowAvatar` itself via `ImageSrc` (an SVG `<image>` clipped into the core), not a separately-sized `<img>` overlay — the previous hand-rolled overlay (`Size="96"`, a fixed-inset `<img>`) is what let the two heroes drift to different pixel sizes with no shared token. **#5481** — the call site no longer pins `CorePortion="0.85"`: that value is now `FlowAvatar`'s own default at/above icon size (canon §7 core:nebula ratio), not a profile-hero-only deviation.
| About | The practitioner's «Про себе» bio (`.pub-bio`, under the identity cluster, centred, preserves line breaks). Built #2773 — `PublicPractitionerProfileDto.Bio` ← `PractitionerProfile.Bio`. Absent (no empty box) when unset. | profile projection |
| Gallery | The practitioner's own photo grid (`.pub-gallery-section`, see `components/Gallery/spec.md`), immediately after the hero/FlowPlate cluster and ahead of the two bookable-content lists below (#4763 — #4087 inserted Sessions/Where I teach before it instead of after, which read as booking content outranking the practitioner's own identity photos). Absent entirely when `GalleryRefs` is empty. **Below 48rem since D52-X75a (#12481): no region and no «Галерея» chip under the hero — the photos are the hero's swipe (cover = the first photo, DEC-177); the region above is the desktop tab «Галерея».** | profile projection (`PublicPractitionerProfileDto.GalleryRefs`) |
| Sessions (#4087) | Upcoming bookable sessions across all studios — class title, time, studio label, price (#5030, below). Absent entirely when there are none (same posture as Сторінки below). Capped to 5 visible rows with a "show more" key beyond that (#5496, below). **A studio-less (venue-less) session of the practitioner is a row too (#6676)** — it has no studio, so the meta line ends in «Без студії» where a studio row names its studio, it carries no trial mark, and the row links to `/events/{SlotId}/book` (the slug-less door, [`events/[SlotId]/book/spec.md`](../../events/[SlotId]/book/spec.md)) instead of `/s/{slug}/book/{id}`. **Whose session a row is (#6678, DEC-094 rule 1/6 — the owner's is the public offer):** a practitioner's Sessions are the classes where they are the **roster instructor OR the owner** (`SlotOwner.Practitioner`), one row per class however many of the two match. Ownership matters because a venue-less session has no roster instructor, and neither has a **hoteling** class — held at a studio, owned by a practitioner with no roster entry there. A hoteling row looks like any studio row: it names the hosting studio, carries that studio's trial mark, and routes through `/s/{slug}/book/{id}`. When a class has a roster instructor and a **different** practitioner owner it shows on both profiles: one teaches it, the other sells it. Its typed address is **not** shown on the row: a list is read by every visitor and crawler, the booking page already states the place, and a teacher's free-text address may be a private one. Not yet built: availability indicator, capacity. Trial offer mark per row (#4903, below). | `GetPublicOpenSlotsHandler` (platform-wide, filtered by instructor actor id) |
| Where I teach (#4087) | Studios the practitioner actively collaborates with — logo (#6756, below) + label, linking to `/s/{tenantSlug}`. Absent entirely when there are none. Read capped at 20 (#5496, below); no display fold — see why below. | `StudioCollaboration` (Active), via `ICollaborationClient.GetActiveCollaborationsAsync` |
| Сторінки (#3720) | The practitioner's **published** platform Content Hub pages, one row each (title only), leading to `/p/{Slug}/pages/{PageSlug}`. Absent entirely when there are none — no heading, no empty message. | `GetPlatformContentPagesQuery` (status `Published`), read through `IPublicPlatformContentClient` |
| Соцмережі (#5514) | The practitioner's own accounts elsewhere — **one key per configured network on the `pub-plate` toolbar, beside «Поділитись»**, in the fixed canon order below. Structurally identical to Follow and Share: monochrome brand glyph over the network's name, equal width, hairline between keys; the plate wraps past four. `rel="me" target="_blank"`. Absent entirely when none is set — the toolbar carries Follow and Share alone, as before. | profile projection (`PublicPractitionerProfileDto.SocialLinks`) |

> **#7218 — the follow key's glyph is the bell** (`FlowIcon` `bell`, both states; the caption «В обране» / «В обраному» and `aria-pressed` carry the state). Was `plus` / `check`. One subscription icon on every surface: this page, `/s/{slug}`, and the `PractitionerDetail` key group.
| Primary CTA (#5495) | «Записатись: 12 вер., 19:00» — a standalone foot-action dock-plate (component-canon §4a) that **routes into the soonest session's booking page** (`/s/{tenantSlug}/book/{slotId}`, or `/events/{slotId}/book` when the soonest session is studio-less, #6676) and **names that session in its own label**, in the same `d MMM, HH:mm` string the row's own meta line opens with, so the CTA and the row it books are matchable by eye. Absent entirely when Sessions has none. ~~"Book a session" — a dock-plate that scrolls the Sessions region into view; the row itself, not the CTA, routes into the booking (choosing the class stays the visitor's step, same principle as `s/[Slug]`'s CTA, which routes to a list rather than a slot directly).~~ — reversed by #5495; the reasoning it replaces is kept below, not deleted, because it explains why the anchor existed. | the first row of the Sessions projection above — already ordered by `StartUtc`, so no new query |

### Primary CTA — why it books the soonest session instead of scrolling (#5495)

Owner ruling, 2026-09-09: *«Кнопка "Записатись на заняття" просто якорит список занятий. Т.е
бесполезна. Нужно довести ее до состояния где она действительно инициирует запись.»*

**The reasoning that is struck through above was defended by an analogy that does not hold.** Measured
in the code, not inferred:

| Page | CTA | What it does |
|---|---|---|
| `/s/{Slug}` | `StudioPublicHomePage.razor` | `<a href="/s/{Slug}/classes">` — **navigates** to a separate list page |
| `/p/{Slug}` | `PractitionerPublicProfilePage.razor` (before this change) | `<a href="/p/{Slug}#pub-sessions">` — **anchors** into a region of the page already on screen |

Both honoured «choosing the class stays the visitor's step». Only one of them was an action: the studio
CTA takes the visitor somewhere they were not, the practitioner CTA moved the scroll position on a page
they were already reading. **The shared principle was never what separated the two — the absence of a
`/p/{Slug}/sessions` list page was**, and citing the studio CTA as the precedent hid that.

What the reversal does, and what it does **not** concede:

- **It books the soonest session.** The Sessions projection is already `OrderBy(StartUtc)` and capped at
  20 (`GetUpcomingClassesByInstructorAsync`), so the pick is its first row — no new query, no new
  surface.
- **The pick is never silent.** «Записатись на заняття» above a list of ten of them is the trap the
  ruling names; the label carries the session it books, so the CTA cannot promise more than it does.
  This is the whole reason option 1 was survivable — a one-tap CTA that does not say *which* class
  would have replaced a useless button with a dishonest one.
- **The visitor still chooses — one step later, not never.** `/s/{tenantSlug}/book/{slotId}` is a
  detail-and-confirm page, not a completed booking, and the full Sessions list stays directly beneath
  the CTA for anyone who wanted Thursday. The old principle survives; what changed is that the CTA now
  *starts* the flow rather than pointing at it.

Rejected, and why, so neither is re-proposed:

- **A booking sheet listing the sessions** — it would duplicate, in an overlay, the list already sitting
  a few hundred pixels below it **on the same page**. A sheet earns its cost where the content is not
  already on screen; here it is.
- **Relabelling to «Переглянути заняття»** — honest, and the cheapest option, but it describes a
  non-action. The ruling above asks for an action.

**`s/[Slug]` is deliberately NOT changed here.** Its CTA is already navigation, and giving a studio's
front door a "book the soonest class" key is a decision about a different surface with states this page
has no equivalent for — the `#3745` booking-acceptance gate and the "no bookable slots, but classes
exist" row, both of which that spec resolves by keeping the CTA and changing its words. **Ruled on
(#5511, 2026-09-10): the two storefronts diverge deliberately, not just for now** — see that spec's
own Page regions → CTA note for the reasoning.

### Eyebrow — closing the other half of #5596 (#5690)

**The gap was real, and #5596's own review found it.** LandingLayout's sticky header carries a
«Викладачі» link (#3612) reachable on every `/p/{slug}` page, and #5596 was closed believing that
covered this page's "way back" requirement — but that link is **global site navigation**, not a
**contextual toward-parent affordance on the page itself**, which is exactly what page-canon §3
distinguishes and exactly the gap #5596 closed for `/practitioner/venues` (Зали). Neither this spec
nor `s/[Slug]/spec.md` prescribed an in-page link back to `/practitioners` before this task.

**Destination and label.** `/practitioners` — the directory lists both practitioners and studios
(#3610), so it is the correct "up" destination from either public storefront, not just this one.
Labelled with the directory's own title (`Directory.Title` = «Викладачі»), not a route-derived string
and not a bare "← Назад" — the same naming rule the two sibling back-links (`p/[ActorSlug]/pages/
[PageSlug]`'s back-to-author link, `s/[Slug]`'s tenant-name eyebrow) already follow.

**Placement — above the hero, not on the `pub-plate` toolbar.** The toolbar (Follow/Share/Соцмережі)
is this page's **action** surface — things a visitor *does* to or with this profile. Movement to a
different page entirely is a **navigation** affordance, and page-canon §3's own examples ("До списку
клієнтів", "До розкладу") are always rendered as a standalone leading link, never folded into an
action toolbar. `PublicContentPage`'s `pub-content-eyebrow` and `VenuesPage`'s `ven-eyebrow` both
follow this same split.

### Сторінки — why this region, and why not a toolbar key (#3720)

Measured on staging, on a real founder's profile: the page's entire link list was `/`,
`/practitioners`, sign-in, register, `/privacy` — **not one link to her own published page**, while
that page rendered fine and carried real content (a cardiologist's bio, ten years of clinical
practice). The material existed, was published, and was unreachable except by typing its URL.

The obvious-looking fix is to light up one of the toolbar's reserved-disabled keys. It is the wrong
slot: the keys are **Заняття** and **Студії**, and neither means "pages" — Yoda's measurement noted
there is no «про себе» tab at all, so the bio is not hidden behind a control, it has no control. A
disabled key is a promise about a *different* feature; overloading it would ship the link and lose
both meanings. Заняття and Студії were out of scope for the Сторінки region.

**#4087 — Заняття/Студії are no longer disabled placeholders.** They were reserved-disabled with no
data binding at all since page creation (#531/#532; #1753 believed it had fixed this but its closing
PR #1756 only ever touched the practitioner's own settings view, never this public page). The keys
are now **removed from the toolbar entirely** and replaced by the Sessions / Where I teach regions
above — real content in place of a button that would only have re-navigated to content already on
this same page.

The region takes the same shape as the studio front door's (`s/[Slug]/spec.md` → *Page regions* —
**Сторінки**; cited by number until #3730 inserted Абонементи above it and renumbered it, which is why
regions are named here rather than numbered)
and for the same reason — the two public pages are deliberately one design language. Same two rules
on the read: filter `Published` explicitly, and take a bound (the list handler is paged).

**This half of the graph is already asymmetric and stays that way, correctly**: the practitioner's
content page carries a back-link to its author (`p/[ActorSlug]/pages/[PageSlug]/spec.md` →
*Component inventory*, "back-to-author link"), so once this region exists the practitioner edge is
closed in both directions.

### Соцмережі — brand keys on the toolbar, beside Share (#5514)

Measured on staging 2026-09-09 (during #5494, which decided only the separate Share question): the page
carried **zero** outbound links to the practitioner's own accounts. The material exists — practitioners
run Instagram and Telegram channels that are, in practice, where a prospective student first met them —
and this page, their portable storefront, did not name any of it. Same class of gap as Сторінки above,
and it is scoped as a Feature rather than a UI tweak because it needs a profile field, a write path,
input validation and this decision.

**Which networks — a fixed, ordered set, at most one link each.** Instagram · Telegram · Facebook ·
TikTok · YouTube · Viber · **Сайт**. Fixed rather than free-form because the editor's whole value is that
the practitioner types the **handle** they already know (`@maria`) and never has to find the canonical URL
form; a handle can only be resolved into an address by a network that is named. «Сайт» is the escape
hatch for everything not on the list — a personal site, a network nobody here anticipated — and it takes
a full absolute URL only. It is the reason this list does not have to grow every time a network becomes
popular, and the reason «etc.» in the issue is answered without an open-ended enum.

**Owner ruling, 2026-09-10 — brand keys on the toolbar, not a labelled list at the foot.** This shipped
first as a labelled row-list region, last on the page. The owner reversed both halves of that in two
lines: *«ссылки нужно было добавить на плашку рядом с поделиться»* and *«использовать брендовые кнопки,
можно монохром»*. The reasoning that was overruled is kept below rather than deleted, because it explains
what the rows were defending and what the ruling gave up in exchange.

- **Where.** On the `pub-plate` quick-actions toolbar, immediately before «Поділитись» (which stays the
  emphasised key, `pub-ak-prim`, and stays last). Beside Share is where a visitor already looks for
  *what else there is of this person* — the same cluster, one glance, no scroll. Follow keeps its place.
- **What the key is.** The network's **brand mark**, monochrome, drawn on this system's own 24-unit grid
  at this system's tier weights (`FlowIcon`, `stroke: currentColor`) — not an official asset, which would
  bring back the colour and the filled shapes «монохром» rules out. These are the only brand marks in the
  icon set, and the exception is named at their declaration.
- **Every key on the plate is the same key, and hairlines divide them.** Second ruling, same day:
  *«все кнопки должны выглядеть одинаково на плашке и должны быть разделены линиями»*. So a social key
  is structurally Follow and Share — glyph over label, equal width (`flex: 1 1 0`), one hairline
  `border-left` between neighbours and none around the row. The icon-only shape the first version of
  this had is gone, and with it its departure from `icon-system.md`'s *icon + label for any functional
  action*: the page now keeps that rule everywhere.
- **Overflow is a ladder, not a wrap (#6835, owner request 2026-10-02 — supersedes the next bullet).** When the plate's keys do not fit one line the captions hide on **every** key of the plate at once (Follow and Share too — they keep an `aria-label` equal to their caption), keys stay ≥ 44px; if even bare keys do not fit, the social keys split into equal groups behind a toggle while Follow and Share stay pinned. Contract: [`components/FlowKeyRow/spec.md`](../../../components/FlowKeyRow/spec.md), canon §3b. Measured before the change: 7 networks + Share = 8 keys → 2 rows at 390 and at 1440, uk and en, both themes (the plate is capped at 300/420px).
- **(Superseded for overflow by the bullet above; kept for the reasoning.) The plate WRAPS rather than squeezing or scrolling.** With all seven networks configured there are
  nine keys, and equal width is the thing being kept — so they wrap to a second row (4 × 2 at 390px,
  measured). Not a horizontal scroll: this cluster sits directly under the identity hero, and a second
  scroll direction there competes with the page's own. A wrapped row's first key carries no divider,
  which CSS alone cannot know; one stray hairline is accepted over a JS-measured row index for a
  decorative rule.
- **Height: 44px is the floor, not a target.** *«можно намного уменьшить высоту самой плашки»* — taken
  out of padding and leading (~57px → 44px, plus 10px off the wrap's own bottom padding). 44px is
  `layout-ergonomics.md`'s touch minimum and this is the one control cluster an anonymous visitor uses
  on a phone, so going below it would be trading the hit area itself — a different decision, and one
  worth asking for explicitly rather than absorbing into a height tweak.
- **The accessible name stays a full sentence.** «<practitioner> — <network> (opens in a new tab)» on the
  key, glyph `Decorative`, so a reader announces it once and knows the link leaves the site. The visible
  label is the bare network name; the two are deliberately not the same string.

~~**Labels, not brand marks.** Each row renders the network's own name, in the same row shape
Заняття/Студії/Сторінки use. The icon system is thin mono-line, `stroke: currentColor`, in three optical
tiers; Instagram's gradient camera and Facebook's blue «f» are none of those, and this page's visual law
admits no element colour outside the mastery map. A washi line-art redrawing of six brand logos would be
both a trademark question and six glyphs carrying none of the recognition that was the only argument for
using them.~~ — **overruled**. The colour objection is answered by monochrome; the recognition argument
was the ruling's own reason. What survives from it is the *drawing standard*: the marks are redrawn on
this grid at these weights, so the toolbar reads as one row of keys rather than as a pasted logo strip.

~~**Why it is the last region.** Every other region routes deeper into FlowOS and this one routes off the
platform, so it sits after the on-platform paths are exhausted and a visitor who came to book meets the
booking first.~~ — **overruled**. That ordering logic still holds for the page's *regions*, and Сторінки
is now the last of them; it simply does not decide where a toolbar key goes. The exit is now one glance
from the identity cluster, which is the trade the ruling made deliberately.

~~The one place the row differs from its three on-platform siblings is its trailing mark: an
`open_in_new` glyph where they carry a chevron «›».~~ — moot: there is no row. `target="_blank"` and
`rel="me noopener noreferrer"` still carry the off-platform contract, and `rel="me"` is still the identity
claim a machine reads.

**Input: handle or URL, resolved at the write, stored resolved.** The editor accepts either form and
stores the absolute URL, so the public page never parses anything and a row can always be rendered as a
link. Both forms are accepted because both are what a practitioner has to hand: the handle is what they
know by heart, the URL is what the app's own «share profile» button gave them.

| Network | Accepts | Stored as |
|---|---|---|
| Instagram | `@maria`, `maria`, or any `instagram.com/maria` URL | `https://instagram.com/maria` |
| Telegram | `@maria`, `maria`, or any `t.me/maria` URL | `https://t.me/maria` |
| Facebook | `maria`, or any `facebook.com/maria` URL | `https://facebook.com/maria` |
| TikTok | `@maria`, `maria`, or any `tiktok.com/@maria` URL | `https://tiktok.com/@maria` |
| YouTube | `@maria`, `maria`, or any `youtube.com/@maria` URL | `https://youtube.com/@maria` |
| Viber | an absolute `https://` URL only — Viber has no handle namespace, its invite links are opaque | as given |
| Сайт | an absolute `http(s)://` URL only | as given |

A rejected value is refused **inline on its own row**, never silently dropped and never saved in a form
the page could not link to. An emptied row **clears** that network — additive-only, the same posture as
the bio («blank clears», `SetPractitionerBioCommand`) and as the student's own `SocialMediaLink` (#4789):
nothing on this page has a presence requirement, and none of it gates booking.

**What is deliberately not here.** No follower counts, no embedded feeds, no verification tick. The
platform does not check that an account belongs to the practitioner who typed it, and a mark implying it
did would be a reliability signal this page is constitutionally forbidden to carry (*Public vs private*
above). The link is self-declared and unverified — the same contract `SocialMediaLink` states for a
student's own link.

### Trial offer mark (#4903)

A session row names its studio (`session.StudioName`) but has no `TenantId` field of its own on the
DTO exposed to the page (`PublicPractitionerSessionDto`) — it is resolved internally, per session, by
`PublicScheduleClient.GetUpcomingClassesByInstructorAsync`. Same studio-level fact as
`classes/spec.md` → *Trial offer mark* and `s/[Slug]/spec.md`'s Розклад addendum: does the row's
studio currently offer a first-class deal, resolved via `GetTrialClassPolicyQueryHandler` — never a
per-viewer eligibility claim.

**Batched, not per-row.** A practitioner can teach several sessions at the same studio; the client
resolves the tenant policy **once per distinct `TenantId`** among the loaded sessions (an in-memory
dedupe within the one DI scope the call already opens, ADR-0014), not once per session row — the same
"one tenant, one lookup" posture `classes/spec.md`'s page-load read takes, just batched across
multiple tenants here instead of one.

**Still unconditional on price (#5030).** `PublicPractitionerSessionDto` now carries `PriceKopecks`
(read straight off `PublicSlotDto.PriceKopecks`, threaded from `ScheduleSlot.PriceKopecks`) and the
row shows it — `PublicPriceDisplay.Format` when priced, «Безкоштовно» when null or zero, `.pub-session-price`,
placed beside the time/studio line, same convention as `classes/spec.md` → *Price*. The trial mark
itself stays ungated on price, deliberately: `classes/spec.md`'s row gates the mark because a free row
already says so and the mark would read as redundant beside it; this page did not have that
distinction to gate on before #5030, and #5030 fixes the missing price display without also revisiting
the mark's gating — that stays the same open question `s/[Slug]/spec.md`'s Розклад addendum names, not
resolved here. Mark: same copy keys (`StudioClasses.TrialOfferFree` / `StudioClasses.TrialOfferDiscounted`)
and visual as the other two surfaces. No mark when the session's studio has no policy `Enabled`.

Session availability uses the washi indicator rule (`archetypes.md` §3.2,
`calendar-hoteling-spec.md`): text + colour, never colour alone — `--take`
available, `--ouchre` filling up, `--sumi-3` full/closed. A full session shows the
`ClassCard` full state (opacity .5, disabled book button) and offers waitlist
where the booking flow supports it.

### Session row — time and price lead; one trial badge on the heading (#6745)

Owner review 2026-10-01 (`/p/demo-vykladach`, staging): the «Заняття» region read as a wall of identical
rows — five identical «Перше заняття зі знижкою» pills, and the two facts a visitor chooses by (when,
how much) sat in the dimmest line of the row under a title that repeats. Three decisions, each answering
one of the issue's open questions:

**1. Row hierarchy — when and how much lead.** Mobile-first, two lines:

| | left | right |
|---|---|---|
| line 1 (primary, 15px / 600) | `d MMM, HH:mm` | price (`PublicPriceDisplay.Format`, «Безкоштовно» when null or zero) |
| line 2 (secondary, 13px / 12px dim) | class title · studio label («Без студії» when studio-less) | chevron `›` |

The price keeps its #5030 contract (never blank; free is quiet, `--sumi-3`, paid is `--sumi`). The title
is no longer the largest text in the row — it is the same on most rows of a one-class teacher, so it
cannot be the thing that separates them.

> **Superseded by #6756 (below):** the two-line table above is no longer the row. The date-time moved
> to the right column, above the price; title and studio each took their own line on the left. What
> survives from decision 1 is the *weight*: time and price are still the 15px / 600 facts of the row.

**2. The sticky CTA still matches by eye.** The CTA label's time and the row's line 1 are the same
`d MMM, HH:mm` string from the same call (`StudioTime.ToDisplay(StartUtc).ToString("d MMM, HH:mm")`),
and it is now the first text of the row rather than the middle of a dim meta line, so the match gets
easier, not harder (#5495's rule kept; the format is deliberately **not** changed).

**3. One trial badge, on the heading line.** The outlined pill (`.pub-sessions-trial`, same copy keys
and visual as before) is rendered once, right-aligned on the same line as the «Заняття» section label.
The per-row pill (`.pub-session-trial`) is removed — except in the mixed case below.

**What the single badge says when sessions mix studios (open question 1).** The trial mark is a
per-studio fact (#4903), so the heading may only claim what is true of every row it sits above. Each
session has an *offer*: `Discounted`, `Free`, or `None` (no enabled policy). **Studio-less rows (#6676)
carry no mark and take no part in the comparison** — they say nothing either way. Over the studio-backed
sessions of the **full fetched list** (not just the visible five, so «Показати ще» never changes the
heading):

| Studio-backed sessions' offers | Heading badge | Rows |
|---|---|---|
| all the same offer, not `None` | that offer, once | no pill |
| all `None`, or no studio-backed session | none | no pill |
| **mixed** (Discounted/Free/None in any combination) | **none** | a small pill **only on rows whose offer is not `None`** |

Rejected: "show it when *any* does" (the heading would then promise a deal on rows that have none — the
reliability-signal posture this page refuses, *Public vs private*) and "show it only when *every* row
shares one offer, else nothing" (a teacher at two studios, one with a deal, would lose a true fact the
visitor is choosing by). The mixed fallback is the issue's third candidate, applied only where the
first cannot be said honestly.

**Thumbnail (option 3) — decided: dropped.** The mockup shows both variants (class image, studio logo)
next to the chosen row. Neither ships, for these reasons: (a) neither field is on
`PublicPractitionerSessionDto` or carried by `GetUpcomingClassesByInstructorAsync`, so it would widen
`GetPublicOpenSlots` and the DTO for a decoration; (b) the demo seed gives no studio a logo and most
classes have no image, so the real row would be the **fallback** — an empty or initial-letter tile on
nearly every row, which is the same identical-rows problem the owner review is about, now with weight
that competes with time and price; (c) a studio-less row has neither a logo nor a studio to take one
from. Revisit only when class imagery is a ratified, populated field; the fallback then has to be
specified (class image → studio logo → no tile, never a placeholder glyph).

**Scope (open question 4).** This page only. `/s/{Slug}/classes` and the studio home's Розклад keep their
own treatment (their trial mark was already moved to a single list-level line by #5594); carrying this
row hierarchy there is a separate decision.

### Session row — date over price on the right; title and studio on their own lines (#6756)

Owner review 2026-10-01, on a phone, of the #6745 row: with a real studio name the secondary line
«title · studio» wrapped mid-phrase («Хатха-йога · демо · Демо-стенд · перевірка / бронювання») — two
different facts joined by the same «·» that already occurs inside each of them, so the line could not
be parsed at a glance. Ruling: *«дату начала нужно перенести вправо, над стоимостью. Название события и
студии должно начинаться с новой строки»*.

| left column (`.pub-session-info`, grows, wraps) | right column (`.pub-session-side`, right-aligned, never wraps) | |
|---|---|---|
| class title — 14px, `--sumi` | `d MMM, HH:mm` — 15px / 600 | chevron `›` |
| studio label («Без студії» when studio-less) — 12px, `--sumi-3` | price — 15px / 600 («Безкоштовно» quiet, #5030) | |
| per-row trial pill — only in the mixed case (#6745) | | |

- Title and studio are **separate lines**, never joined by «·»: each starts its own line and wraps
  within the left column on its own.
- The right column holds the two facts a visitor chooses by, stacked: when, then how much. It keeps
  #6745's weight for both and does not shrink — the left column gives way.
- The sticky CTA still matches by eye (#5495): same `d MMM, HH:mm` string from the same call; it is now
  the top-right text of the row.
- Everything else of #6745 stands: the single heading trial badge, the mixed-studio per-row pill, the
  dropped session-row thumbnail.

### «Студії» row — the studio's logo (#6756)

Same ruling: *«внизу, где список студий, у студии нужно показывать лого»*. Each «Студії» row leads with
the studio's logo — `FlowAvatar` at 36px in a squircle frame (component-canon §6: a squircle reads as a
place, not a person), `ImageSrc` = `/media/{Tenant.LogoRef}`, `FirstLetter` = the studio name's initial
as the generated fallback, so a logo-less studio never renders an empty box. This is the
`/practitioners` studio row's idiom (#5490) reused, not a new pattern. The logo is decorative
(`aria-hidden`); the row's accessible name stays the studio name. `LogoRef` rides on
`CollaborationDto.TenantLogoRef`, joined in `CollaborationClient` from the same tenant lookup that
already supplies `TenantName`/`TenantSlug` — no extra query.

This does **not** reopen #6745's dropped session-row thumbnail: that was a decoration repeated on every
session row and competing with time and price; this is one mark per studio, on the row whose subject
is the studio.

### Sessions cap — display cap, not query cap (#5496)

Owner ruling, 2026-09-09: *«стоит ограничить количество показываемых занятий, остальное под скролл»*.

**Measured** on staging (`/p/demo-vykladach`, 1440×900): the Sessions region rendered 10
`.pub-session-row` items at **804px tall against a 900px viewport** — already close to a full screen
before anything else on the page is counted, and unbounded, since nothing capped the render.

**Cap chosen: 5 rows visible on first render, "show more" reveals the rest.** Rejected: an inner
`overflow-y` scroll container. The reason is the sticky CTA this same page already ships (#5452/#5495):
its whole job is to scroll the page **to** this region. If the region became its own scroll container,
landing on it via the CTA would hand the visitor a second, different scroll gesture immediately after
the first one — two nested scrolls on a phone, which is exactly the interaction this page's canon
avoids elsewhere (see *Primary CTA* above). A cap + "show more" key adds one tap instead of a second
scroll axis, and needs no new query: `GetUpcomingClassesByInstructorAsync` already fetches and
`OrderBy(StartUtc)`s up to 20 sessions, so "show more" reveals rows already in memory
(`PractitionerPublicProfilePage.VisibleSessions`) rather than re-fetching.

**The cap is applied where the sessions are read (rendered), not hidden in CSS.** `VisibleSessions`
slices the in-memory list before the `@foreach` runs — a capped render never lays out the rows it
isn't showing, unlike a `max-height`/`overflow:hidden` approach that would still pay to render every
row and only clip the paint.

**The Primary CTA is unaffected — it still books the true soonest session**, not the soonest of the
*visible* 5: `NextSession` reads `_sessions[0]` (the full fetched list), never `VisibleSessions`. The
cap only bounds what the Sessions **list** shows; it does not change what the sticky CTA books (#5495).

**«Де викладає» (Where I teach) was checked for the same unbounded shape in the same pass** — it
had the same absence of a cap (`ICollaborationClient.GetActiveCollaborationsAsync` returned every
Active collaboration, no `Take`). It gets a **read-level cap only (20, matching the Sessions ceiling
for symmetry)**, not a display fold: a collaboration row is a single 44px line, not a multi-line card,
and a practitioner's *active* studio count is structurally small (bounded by how many concurrent
collaborations are realistic, not by anything this page controls) — so the visual-overcrowding problem
this task exists to fix does not manifest there today. The read cap exists so an unbounded
collaboration count still cannot grow the page without bound in the future; if that ever changes, this
region gets the same cap + "show more" treatment Sessions has.

---

## Booking entry

The CTA and each `ClassCard` action route into the booking flow at
`/book/{sessionId}` (`booking-flow-waitlist-availability.md`). This page does
**not** implement booking — it is the entry point. Capacity, waitlist, and Довіра
threshold checks all happen in the booking flow / Booking context, not here.

---

## The sheet for a keyboard and a screen reader (D52-S3, D52-L2, #8968)

The sheet title is `<h2>`: the page beneath it has its own `<h1>` (the space's here, the practitioner's on `/p/{slug}?book=`), so the sheet is the heading one level below it and the page never carries two `<h1>` from 48 rem. Below 64 rem the page beneath is `inert` — the sheet covers it, so it leaves the tab order and the reading order; from 64 rem it stays beside the sheet and live. **Esc** closes the sheet to where the scrim leads (the scrim's own click, so the browser history behaves as for a tap on it), **Tab** stays inside the sheet, and **closing returns the focus to the key that opened it**. All of it is `wwwroot/js/public-booking-sheet.js` (a plain script: the page is static SSR and may never get a circuit); the width rule is `beneathIsInert`, run as the shipped file by `PublicBookingSheetKeyboardTests`.

## Share action (#2450, decision recorded #5494)

The `pub-plate` toolbar's emphasized action (`pub-ak-prim`) is **«Поділитись»**. The
owner's ruling (Telegram, 2026-09-09) was *either a real share, or remove the
action* — resolved as **a real share**, which already shipped this way since #2450:

- **Mechanism** (`wwwroot/js/share.js`, `shareOrCopy`): `navigator.share()` — the
  OS share sheet — where the platform offers it (mobile browsers primarily).
  Desktop browsers largely lack it, so the same call falls back to
  `navigator.clipboard.writeText(url)` there. Neither available → the click does
  nothing further; nothing was promised, so nothing fails visibly.
- **Feedback**: only the clipboard-fallback path needs in-page confirmation — the
  button label swaps to `PractitionerPublic.ActionShareCopied` for 2s
  (`_justCopied`) then reverts. A native OS share sheet (`'shared'`/`'cancelled'`
  result) is its own confirmation and gets no additional page feedback.
- **Placement unchanged**: still the toolbar's one primary key; Follow remains the
  equal secondary (see *Follow action* below). No alternative was ever built, so
  there is nothing to decide about what would replace Share as emphasized.
- **Social links are a separate surface, not a Share variant**: outbound links to
  the practitioner's own accounts (Instagram/Telegram/etc.) link *away*; Share is
  about *this* page. Built as its own region under #5514 — see
  [Соцмережі](#соцмережі--brand-keys-on-the-toolbar-beside-share-5514)
  above; the profile field, editor, validation and canon network list it needed
  all live there, and Share is unchanged by it.

---

## Follow action (#2189, TRC-FOLLOW-001)

The `pub-plate` quick-actions toolbar carries a **Follow / Unfollow** toggle
(«стежити» ↔ «не стежити») alongside the existing Share action. It backs the
generalized actor-follow edge (`FollowEdge`): a follower subscribes to this
practitioner's upcoming **Intents (Намір)**, folding them into the follower's
Актуальне feed («відстежувані» — see the feed spec / `DefaultActiveFeedStore`).

- **Placement**: a secondary `pub-ak` button in the existing `pub-plate` toolbar —
  **not** a new button row. Share stays the emphasized action (`pub-ak-prim`);
  Follow is an equal secondary. This is the public storefront's action toolbar,
  distinct from the own-profile edit surface's retired button row (§5a / #2131).
- **Visibility**: rendered **only** for an authenticated viewer who is **not** the
  profile owner. Anonymous viewers (the page is `anon`) and self-view do not see it.
- **Interaction**: one tap toggles follow state; no confirmation dialog (matches the
  follow model — silent, idempotent Follow/Unfollow). State (`стежити` vs `не
  стежити`) is read via `IsFollowingQuery`; the button reflects the current state and
  flips optimistically on tap. Full state set (default/hover/focus-visible/active).
- **Refusal** (#2715): a follow the domain refuses is **said, not crashed on**. The
  toggle keeps its previous state (the button snaps back) and an inline
  `flow-inline-message flow-inline-message-error` line appears directly under the
  `pub-plate` toolbar — the localized sentence for the refusal, or the generic
  «Не вдалося змінити підписку» when the code has none. A raw error code is never
  rendered. Until #2715 the click had a `try/finally` and no `catch`, so the refusal
  reached the `<ErrorBoundary>` and took the whole page down (#2705).
- **Trust boundary**: Follow is a **visibility subscription, not a trust signal** — it
  exposes only already-public Intents and grants no delivery channel. It therefore
  does **not** breach the no-trust-signal rule of this page (§ trust-signal boundary;
  DEC-035). A follower count is **not** shown.

## States

| State | Trigger | Behaviour |
|-------|---------|-----------|
| Loading | Initial fetch | Shell + hero skeleton + session-list skeleton. Transient motion only (loading-and-progress-spec.md); respects reduced-motion. |
| Ready | Profile Active, sessions available | Full layout, sticky CTA enabled — labelled with, and routing into, the soonest session (#5495). |
| No sessions | Profile Active, no upcoming bookable sessions | Sessions section shows empty state ("No upcoming sessions — check back soon"); CTA absent (same posture as the Sessions region itself — no heading, no disabled control). |
| Pre-Намір / not found | Slug resolves to a profile that is Draft, Suspended, or non-existent | Public page does **not** render profile data — a real navigation never reaches it: **#3719** — `PublicSurfaceExistenceMiddleware` resolves the same Active check BEFORE the request reaches this page and answers with the shared public-404 body + a real `404` status (was `200`) itself. Do not leak existence of a non-discoverable profile. |
| Suspended | Profile `Suspended` after being public | Treated as not found publicly (404, both body and status — #3719); no partial render. |
| Partial failure | Profile loads, sessions read fails | Render hero + about; sessions section shows an inline "couldn't load sessions" state; CTA disabled. Page never hard-fails on a session-read error. |
| Follow refused | The domain refuses the follow/unfollow (any `InvalidOperationException` domain code) | Follow state unchanged, inline error line under the `pub-plate` toolbar (see *Follow action* → Refusal). Page never hard-fails on a refusal (#2715). |

The pre-Намір / suspended → 404 rule enforces `trust-economy.md` privacy and the
blueprint's discoverability gate: a profile that is not `Active` is not publicly
discoverable, and the page must not confirm it exists.

---

## Accessibility / responsive

- Touch targets ≥ 44px hit area; sticky CTA respects
  `padding-bottom: max(16px, env(safe-area-inset-bottom))`.
- The sticky CTA is `position: fixed`, so the end of the page must clear it: the reserve is the
  layout footer's bottom padding (`LandingLayout.razor.css`, `.lp-root:has(.pub-shell--has-cta)
  .lp-footer` → `40px + var(--dock-h)`), not the profile shell's — the footer sits outside the shell,
  and a shell reserve left the copyright line under the bar (#7292). Over the page body the bar
  overlays whatever scrolls beneath it; that is the nature of a fixed bar, not a defect.
- Avatar lazy-loads with explicit dimensions (no layout shift); meaningful `alt`
  (practitioner name), decorative sun-disc `alt=""`.
- Availability conveys state by **text + colour**, never colour alone. (No trust
  tier/balance is rendered on this page — see the trust-signal boundary above.)
- One `<h1>` (practitioner name); section headings nest logically.
- `prefers-reduced-motion`: no hero/card entrance animation; grain is static.
- Public page is indexable — set page title and Open Graph tags
  (`og:title` = name + disciplines, `og:image` = avatar) for share previews.
  **Title (#10315):** `{Name} · викладач · {up to two disciplines} · {city} — FlowOS` (EN «instructor»), `og:title` the same;
  with neither disciplines nor a city, `{Name} — FlowOS` (baseline §4.5). A profile whose bio is shorter than 100 characters
  or with no class in the 30 days either side of now says `noindex, follow` and is not in the sitemap (#10314).
  **`og:image` falls back to the default platform card** `/brand/og-default.png` when the
  practitioner has no avatar (#4858). The order is the point: a real person shares as
  themselves, and the platform card is what a missing photo falls back to — never what every
  profile shows. Because an image is now always emitted here, `twitter:card` is
  `summary_large_image` unconditionally on this route.
- Mobile-first single column; desktop two-column per §4.2.

---

## Follow-up tasks

- Build the `PractitionerPublicPage` projection read path (see
  `practitioner-infrastructure-spec.md`).
- Build the page as Tenant-Mobile archetype (§4.1) with Tenant-Desktop enhancement.
- Add the **discipline-tag chip** component to `component-catalog.md`.
- ~~Wire session actions into `/book/{sessionId}`.~~ **Done (#4087)** — Sessions region rows link to `/s/{tenantSlug}/book/{slotId}`; `ClassCard` reuse is still open.
- ~~Build the sticky bottom "Book a session" CTA.~~ **Done (#5452)** — standalone foot-action dock-plate (component-canon §4a), present only while Sessions has content.
- ~~Make the CTA initiate a booking rather than scroll to the list.~~ **Done (#5495)** — routes into the soonest session and names it in the label; see *Primary CTA — why it books the soonest session instead of scrolling* above. `s/[Slug]`'s own CTA left to **#5511**.
- ~~Reserve a follow/notify affordance for the no-sessions state (no implementation).~~ **Done (#2189)** — Follow/Unfollow toggle in the `pub-plate` toolbar (see *Follow action* above).
- Add `/p/{slug}` share + Open Graph metadata.

---

## References

- `docs/ui/archetypes.md` — washi build system, archetypes (§4.1/§4.2), components, indicators (§3.2)
- `docs/architecture/domain/practitioner-first-blueprint.md` — Practitioner context, PublicPage, Намір, discoverability
- `docs/architecture/domain/practitioner-infrastructure-spec.md` — `PractitionerPublicPage` projection persistence
- `docs/product/trust-economy.md` — §7 privacy, tier/Довіра signal rules
- `docs/ui/blueprints/booking-flow-waitlist-availability.md` — `/book/{sessionId}` booking flow this page enters
- `docs/ui/blueprints/calendar-hoteling-spec.md` — shared availability indicator language, studio-as-label rule
- `docs/ui/sitemap.md` — `/p/{slug}` placement; `/practitioner/trust` (private raw ledger)
- `docs/ui/contracts/loading-and-progress-spec.md` — loading/skeleton + transient motion

## Рядок «Шукаю» під розкладом (D52-X63y (2), #12375)

Під списком занять, над «Ще йога у Києві ›»: «Немає зручного часу? Напишіть, коли вам підходить ›» → `/p/{slug}/шукаю`. Лише за ввімкненого `Release.Relationships.Seek`. Дошки `PublicProfileSchedSeek`, `SpaceSchedSeek`.

## Абонемент у подарунок (#12603, D52-X88)

За релізним прапором `Release.Memberships.TeacherGift` (вимкнений — нічого з цього не видно). Дошки: `PublicProfileGiftPlans`, `TeacherBuyPlanGift`, `TeacherGiftAwaiting` та їх `Desk*`.

- **Шторка `?sheet=gifts`** — плани вчителя, які продаються в подарунок; один рядок про те, що гроші йдуть учителю напряму. Рядок веде на `/p/{slug}/buy/{planId}`. Клавіші, яка відкриває шторку зі сторінки, ще немає: її не намальовано на затвердженій дошці.
- **`/p/{slug}/buy/{planId}`** — форма подарунка (кому, побажання), спосіб «напряму вчителю», клавіша «Замовити». Оплати на сторінці немає. Анонім іде на вхід і повертається з набраними словами.
- **Після замовлення `?order={id}`** — «чекаємо, поки вчитель підтвердить оплату», дата автоскасування (7 днів) і «Написати» вчителю. Кодом подарунка до підтвердження не володіє ніхто. Замовлення читає лише його покупець.
- Імʼя вчителя не відмінюється й не отримує роду: у текстах «викладач».
