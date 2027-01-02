# Studio public home page (`/s/{slug}`) — page spec

> **D52-K14 N1, N2, N3 (owner 2026-11-09, #9873; boards `DeskSpaceBookNeu`, `NeuControls`):** «Поділитися», «В обране», the desktop «‹» and the booking panel's «✕» are round raised keys (`.flow-round-key`; see `pages/p/[slug]/spec.md`) — the share key and the «‹» both lie on the panel's own face (the «‹» is at the left end of the column's top row, mirroring the share), so both take the panel's shadow; only a key on the photo (the phone's share and «В обране») takes the media shadow. The rest of the page stays flat.

> **D52-K14 N5 (owner 2026-11-09, #9873; board `NeuControls`):** the day strip (the desk «Розклад» tab and the phone sheet) draws the chosen day's underline as ONE line that glides to the day picked (K10e, `--dur-settle` / `--ease-pop`; none under reduced motion), not a border per day.

> **D52-K14 N6 (owner 2026-11-09, #9873; boards `NeuControls`, `PublicProfileNeu`, `DeskSpaceBookNeu`):** the price on a class row is ONE raised key on `/p` and `/s` alike (`.flow-price-key`, app.css) — 32 px high, radius 16, 13 px bold, the face of what it lies on, `--key-raise`; pressed (the row under the finger) = `--key-press` + 1 px outline (K11); a free class is the same key («Безкоштовно»); a price that cannot be booked now (closed, cancelled, started) is the disabled key — dashed edge, no shadow. It replaces the outlined price (`/p`) and the tinted pill (`/s`); the row's own layout is unchanged.

> **D52-K14 N9, N10 (owner 2026-11-09, D52-K14c; boards `NeuControls`, `PublicProfileNeu`, `DeskSpaceBookNeu`, `SpaceBook`):** every «Записатися» is a SOLID OPAQUE fill — the space's accent when it chose one, else the primary pair `--cta-fill` / `--cta-ink` (the default accent, olive) — with NO neumorphic shadow pair. Height by width: 54 px on a phone (the hero key), 52 px from the desktop frame (the pinned key, the booking panel's confirm); the catalog card's key stays 44 (its board). Only a key that HANGS over scrolling content — the desktop pinned «Записатися» — carries the one soft separation shadow (K6g, `--shadow-xl`); in the page's flow (the hero) there is none. The sub-line takes the key's own ink. Secondary ovals («Знайти заняття», «Увійти», «Почати») stay flat, with ONE outline token — `--oval-line`, 25 % of `--sumi` — on every page.
> **D43 (DEC-341, DEC-343, owner 2026-10-13):** the link of `/s` carries the entry-point mark (`qr`, `button`, `maps`, `tg`, `link`); `LocalBusiness` is added to the home page.

> **D36 (DEC-310, owner 2026-10-13):** on the desktop a two-column frame shared with `/p`; the tabs are only of the built sections (Про простір · Розклад · Абонементи · Викладачі · Сторінки); «Зали» waits for its read model; «Умови» is built by #7666, «Магазин» by #14026 (below).
> **D19 (DEC-238…DEC-243, owner 2026-10-12):** the page shares the base of `/p`, carries only «Поділитися» in the header, shows tiles by operating mode and the sections as sheets; the term is «В обране»; the schedule hides a renter's class moved online.

> **#8390 (board verification, 2026-10-24):** on the phone the schedule is the **«Розклад» sheet** (`SpaceSched`, D19-R1) over the front door — `StudioScheduleSheet`, opened by `/s/{Slug}?sheet=sched[&day=yyyy-MM-dd]`: a strip of seven days from today (a dot where the day has classes), then that day's classes as «час · назва / хто [· N місць, лише коли ≤ 4]» with the action-price on the right (`300 ₴`, `безкоштовно` for a free slot, «Записатися» for an unpriced one; no link while booking is not open), and under them the 48px key «Розклад на місяць» to `/s/{Slug}/classes`, which opens on the month with today chosen (D52-K33, #13763); then «Немає зручного часу?», and under a thin line the quiet links of the catalogue and the guide in one row. The desktop tab has the same block with the key at 44px and the seek line on its row (D52-K35, #13780, `CatalogueMoreLine`). The sheet is a URL, not component state, so it opens before the circuit is up and closing is a link back to the bare page. Below 48rem the page opens on the **shared `PublicHero`** (#8387) in its row layout (`SectionsLayout=Row`, D19-S2): the first published photo (curated gallery, then a hall's, then the nearest class's image; the board's empty state when none), «Простір · {місто}», the name, one row of tiles — Розклад (classes in the next seven days), Абонементи, Умови (the italic «i»), Викладачі, each only when its section exists — the pill «Записатися · найближче — сьогодні, 19:00» that opens the sheet, and «В обране» for a signed-in viewer who is not the host. The Абонементи, Умови, Викладачі and Сторінки tiles open their sheets (below), and what a tile opens is not drawn again under the hero (#12443, owner 19.11 variant A in `board-index.md`); one exception — a space with the rental accent has no «Абонементи» tile, so its plans stay as a section under the hero. **D52-X75 (owner 2026-12-08, boards `SpacePublic`, `SpaceAbout`, `SpaceAboutDark`):** nothing else stands under the hero. The gallery is flipped on the hero itself (a swipe or a dot; the cover is the first photo, DEC-177), the conditions are behind the «Умови» tile only, and the space's about text stands on the hero under the conditions line, clipped to three lines, with «Докладніше ›» that opens `/s/{Slug}?sheet=about` (`StudioAboutSheet`: the whole text, line breaks kept; no text → neither the lines nor the sheet). «Зали» (the tile, only for a space that offers a hall) opens the sheet below. The old head, key row and schedule stay in the DOM and come back from 48rem, where the desktop frame (#7570) is the page and the site banner stays. Not on the hero yet: the disciplines line and the host-chosen conditions line (D19-S3) — neither has a source in the read model.

**The desktop frame** (`DeskSpacePublic`, D36-S1, DEC-310, #7570) is `PublicDeskFrame`, drawn from 48rem; below it the phone front door above is the screen, and the two are in the page together, one hidden by width. The site strip of the layout steps aside (`LandingLayout`: `.lp-root:has(.pub-desk)`), as the board draws none: the wordmark stands on the photo and leads to the catalog. Photo 46 % (the first published image, the board's empty swatch when none; the photo stays while the right column scrolls); on the right the round mark (the studio's logo or its initials), «Студія · {місто}» over the name in the serif, the street under it (the board's «хатха · віньяса · …» line has no source in the read model — a space has no disciplines — so it carries the street alone), «Поділитися» top right. **The tabs are links** (`?tab=about|sched|plans|teachers|pages`, default `sched`), only of the built sections, in the board's order: **Про простір** (only when the space says something about itself: its text, photographs, a map or phone, accounts elsewhere, or declared conditions), **Розклад** (always, the count is the next seven days as on the phone's tile), **Абонементи**, **Викладачі** (own teachers and renters), **Сторінки**; an unknown or absent tab opens the schedule. **«Розклад»** is `StudioDeskSchedule`: the strip of seven days from today (`?day=`, the same days as the phone's sheet, `StudioScheduleDays`), the chosen day underlined, weekends in the fire ink, then that day's classes as «час · назва / хто · N місць · ціна» (the price pill is `безкоштовно` for a free class and «Записатися» for an unpriced one, a link to the booking while booking is open, a look while it is not). Not drawn, because the read has no source: the hall on the second line and «У чергу» (a full class is not in the list). The opens-at line and the trial offer sit above the strip as before; «Усі заняття» leads to `/s/{Slug}/classes`. At the foot «Записатися · найближче — …» leads to the booking of the nearest class (a look, «Переглянути розклад», while booking is closed) and «В обране» is there for a signed-in viewer who is not the host. The other tabs show `PlansList`, `StudioTeacherRows`, `PagesList` and `ConditionGroups` — **no board draws those four panels at 1440**, the open question for the owner; until one is drawn they are the existing sections, not a new layout.

**#14026 — the door to the shop** (boards `SpacePublicShop`, `DeskSpacePublicShop`). A space with goods on its public shelf has a round key «Магазин» in the phone's column, after «Викладачі», and a tab «Магазин» between «Викладачі» and «Сторінки»; both are plain links to [`/s/{Slug}/shop`](shop/spec.md), which leaves this page, so the tab is never the selected one. The shelf is `StudioPublicHome.HasShop`: the same rule the shop page draws by (`PublicShopClient.ShelfAsync` — available goods, and Pro while `Release.Platform.ProLimits` is off). With an empty shelf there is no door. The app draws the same key and tab from the same read.

**#13725 — the frame against its boards.** A link that names a phone's sheet (`?sheet=plans`) opens the tab of the same name on a wide screen; `?tab=` wins when both stand. «Сторінки» are flush rows of 66px with a hairline under each (`DeskSpacePublicPages`). The photographs of «Про простір» are a plain row from the left edge, 120 × 88 (`DeskSpacePublicAbout`). The schedule row follows the width of its column, not of the screen: from 560px down it has no seats (`DeskSpaceBook`), and from 320px down the key stands under the name. The links under the schedule stand one per line (`SpaceSched`).

**The «Зали в оренду» sheet** (`SpaceHalls`, #8485) is `StudioHallsSheet`, opened by `/s/{Slug}?sheet=halls` and only for a space that offers at least one hall for rent (`StudioPublicHome.HasHallsSheet`; a hall is offered by exactly the rule a rental request is held to, `ListOfferedHallsHandler`). A row per hall: its own photo (the board's empty swatch when it has none), the name, «{N} місць · вечір {price} ₴», and the hour price as the tinted pill «{price} ₴/год» that leads to `/practitioner/find-hall` (an `[Authorize]` page: an anonymous visitor is sent to sign in and back). Below the rows the board's two terms, «Підтвердження» (вручну / автоматично) and «Безкоштовне скасування» (за {N} год), each **only when every hall says the same** — a hall carries its own terms and the board draws one line each, so a term the halls disagree on is left out until a board draws it per hall; a window of 0 hours states no line. Beside the space name the sheet says «без комісії платформи» (`StudioSheetFrame` `SpaceNote`; the platform takes no percent, DEC-224, DEC-307 Q2 — not the bare «без комісії», which would read as no bank commission either, D52-S6). The sheet sits 360 px from the top (`StudioSheetFrame` `Low`).

**The «Абонементи» sheet** (`SpacePlans`, D19-R1) is `StudioPlansSheet`, opened by `/s/{Slug}?sheet=plans` and only for a space with active plans: a row per plan — the name, its terms in the board's small green uppercase line — ONE line, «групові · онлайн · 60 днів · 8 занять» (owner 25.11, D52-X37: what the plan covers, its validity, its visits; the count always, «без ліміту» for an unlimited plan, nothing guessed from the plan's name; one formatter `StudioPlanTerms` shared with the section below and with the 1440 tab «Абонементи», which draws the same rows, `StudioPlanRows`) — and the price as the tinted pill that leads to `/s/{Slug}/buy/{PlanId}` (a look, not a link, while booking is not open — #3745) — then, when the studio offers a trial class and has classes to take it on, one row «Перше заняття · безкоштовно / {price}». The areas a plan covers («групові · онлайн», «індивідуальні») are the first part of that line, not a second one; the board's «до 10:00» in a plan's line has no source — a `MembershipPlan` has no hours — and is not drawn, nothing is invented. The sheet is lower than the schedule's (270 px from the top, the board's), so the shared frame `StudioSheetFrame` (scrim, handle, title, the space's mark and name — also the schedule sheet's) takes `Short`. Its colours are the theme's sheet tokens (`--sheet-grad`, `--sumi*`, `--take*`), so it follows the theme although `SpaceSched` draws only the light one. **Keyboard (#8440):** every phone sheet shares the frame's behaviour, from `wwwroot/js/studio-sheets.js` — a plain delegated script, so it works before any circuit: Esc closes (back to the bare page), focus moves into the sheet on open and returns to the control that opened it on close, and Tab / Shift+Tab stay inside the open sheet (a Tab that starts outside, on the scrim or the page behind, comes back in). Closing is also the scrim link, the swipe down and the browser's back.

**The hand-off line** (#8043, boards `SpacePlansHandoff`, `DeskSpacePublicPlansHandoff`): a guest who chose «Абонемент» with no usable membership signs up and is sent to `/s/{Slug}?sheet=plans&tab=plans&handoff=1` — the phone sheet and the 1440 tab of the plans open, and above the rows stands «Заняття ще не заброньоване. Оберіть абонемент і запишіться на заняття ще раз.» (`role=status`). Without `handoff=1` the line is not drawn.

**The «Викладачі» sheet** (`SpaceTeachers`, ratified 2026-10-24) is `StudioTeachersSheet`, opened by `/s/{Slug}?sheet=teachers[&all=1]` and only when at least one teacher has a public page: a row per teacher — the studio's own, then those renting a hall — with the avatar, the name and «наступне: {день} {час} · {назва}» (the teacher's nearest class in the page's upcoming list, «занять поки немає» when there is none), leading to `/p/{slug}`. A teacher without a `/p` page is not listed (the board). Up to three rows; with more, «Ще викладачів: {N}» is a link to the same sheet with `all=1`, so the sheet never scrolls inside itself (D13-S1) and the full list is still a URL. **Not on the rows yet:** the board's second line («хатха, мобільність · Київ») — a teacher's disciplines and city are not on the studio read model, so the row carries no such line and nothing is invented; the board's «Ще 3 викладачі» is worded «Ще викладачів: 3» to avoid declining the count. The frame is the shared `StudioSheetFrame`, `Short`.

**The accent follows the operating mode** (`Tenant.OperatingMode`, D19-S7, DEC-238 item 4, #7413; boards `SpacePublicRent`, `SpacePublic`, `SpaceHalls`). The mode and, for a space that lets halls by the hour, what is free today come from the public read (`StudioPublicHome.OperatingMode`, `Rental`, #7406). **A space that lets halls (`Rental` is set, mode «Оренда погодинно»):** the main key is «Знайти вільний час» over «сьогодні вільно N год · від X ₴» (the free hours are left out when nothing is free today; the price is the lowest hour price), it opens the «Зали» sheet on the phone and the hall search (`/practitioner/find-hall`, sign-in first) from 48rem, where no halls tab is drawn; the tiles are **Зали · Умови · Розклад · Викладачі** in the board's order, no «Абонементи». **«Свій розклад»:** «Записатися» as before, the tiles of the page, **no «Зали»** even when a hall is on file. **«Обидва»:** «Записатися» and the tiles of the page with «Зали» after «Умови». Each tile is still drawn only when its section has something (D19-S4). The header carries only «Поділитися», no search; «на flowOS» under the key leads to the catalogue (`/practitioners`). The line of up to two conditions under the name (D19-S3, #10444) is `StudioUnderNameLine`, drawn on the phone and from 48rem: the rows the host chose in «Під назвою на сторінці» (the premises wizard, or «Що є в приміщенні» in the settings), in the order chosen.

**The «Умови» sheet** (`SpaceCond`, dark `SpaceCondDark`, D19-R5) is `StudioConditionsSheet`, opened by `/s/{Slug}?sheet=cond` and only for a space that declared amenities or something near it (`StudioPublicHome.HasConditionsSheet`; the «Умови» tile follows the same rule). **Owner 2026-10-24: the sheet is the board's; storage stays the catalogue's (DEC-352).** First the address — the street over the locality (the board's «· 2 поверх» needs a floor field of the address itself; the lift's floor is a wrong source, owner 2026-10-24, #8443) — with the pill «Маршрут»: `StudioDirections.BuildAddressUrl` of «street, locality», a link to the maps by address that sends nothing to a third party until the tap (D19-R6; absent without a street). Then three groups, each drawn only when it has something: **«У приміщенні»** — every declared amenity but the shelter, in the catalogue's order, the name with its detail on the right in the quiet ink («до 8 год»; the parking's «безкоштовна» / «платна»), an own amenity with the small «своє», and under the list the «немає: …» line of «Доступність» under the pills' rule (region 9); parking is an amenity here, not «Поруч» (DEC-371). **«Поруч»** — «Укриття» with the formula of the alarm banner («до укриття 2 хв» / «укриття в будівлі», DEC-359) and the owner's place («підвал») as the row's second line, and «Метро · N м» (`PlaceNearby`, DEC-371), values in the ink. **«Під час тривоги»** — «Правило · пауза й укриття / продовжуємо на місці / скасовуємо» and, for «Пауза й укриття» only, «Довше N хв · переносимо, оплата зберігається» (DEC-359 — the default of 45 is stored by the domain, so a missing value is not drawn). The shelter's free note (up to 300 characters, DEC-359) is the space's own declaration and is drawn muted as a second line under «Правило» (owner 2026-10-24; the board `SpaceCond` is to be redrawn with it). It is the higher sheet (`StudioSheetFrame` `Tall`, 40 px from the top — the board's). The words are `StudioConditionsResource` (`Conditions.Sheet.*`); the shelter's formula and the other details are `StudioConditionDetailText`, shared with the pills and the alarm banner. The sheet is a URL like the other two and behaves like them (above); same `role=dialog` limits.

| field | value |
|---|---|
| **Route** | `/s/{Slug}` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Public/StudioPublicHomePage.razor` over the shared view `src/Web/FlowOS.Web.UI/Components/Pages/Public/SpaceView.razor`; the app: `src/App/FlowOS.App/Components/Pages/SpacePage.razor` (#13999) |
| **Layout** | LandingLayout |
| **Auth** | anon (`[AllowAnonymous]`) |
| **Archetype** | Tenant-Mobile — see [`archetypes.md`](../../../archetypes.md) |
| **Board** | `canvas/SpacePublic.html`, `canvas/SpaceSched.html`, `canvas/SpaceCond.html`, `canvas/SpaceHalls.html`, `canvas/SpacePlans.html`, `canvas/SpaceFollow.html`, `canvas/SpacePublicRent.html`, `canvas/SpaceOff.html`, `canvas/DeskSpacePublic.html`, `canvas/AmenPublic.html`, `canvas/SpaceCondDark.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-UI-PUBLIC-PAGE-001 |
| **Status** | built (#3629) — except the **Абонементи** region, which is spec-and-mockup only until #3739 (#3730) |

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
- **The studio's own words about itself are `Tenant.About` (#5447)** — a `StudioAbout` value
  object on the tenant, free text, length-bounded, absent when unset (there is no "empty about";
  clearing is `ClearAbout()`, never `SetAbout("")`). It mirrors `PractitionerProfile.Bio` /
  `PractitionerBio` field-for-field, deliberately: `/p/{slug}` and `/s/{slug}` are the same page
  in two voices, and its About row (`pages/p/[slug]/spec.md` → *About*) already reads a **profile
  field**, absent with no empty box. See *Where the text comes from* below for why this is a
  stored field and not an excerpt.
- **Teachers** come from `StudioInstructor` (Scheduling), which already carries an avatar
  (`AddStudioInstructorAvatarUrl`). A teacher row links to that person's `/p/{slug}` when the
  instructor is a platform actor with a public page, and is a plain row when they are not —
  a studio may employ someone who has no FlowOS profile, and inventing a dead link for them
  would be worse than no link.
- **Renting teachers (#6793)** come from `HostLease` (Leasing) — a teacher who rents one of this
  studio's halls (DEC-094/DEC-098). This is a **DISPLAY rule, not roster membership**: DEC-094/#6678
  say a hoteling owner has no ROSTER entry, and that stands. A renter is **never** a `StudioInstructor`
  row and never appears on a staff-only or roster surface; they are shown on this page only, beside the
  studio's own teachers. Only a **live** lease counts — `Status = Active` **and** `now` inside
  `[EffectiveFromUtc, EffectiveToUtc)` (`HostLease.IsLiveAt`); Proposed, Declined, Withdrawn and Ended
  never appear, and neither does an Active lease whose window has not begun or has passed (expiry is a
  read, never a stored transition, DEC-098). The lease row is the **studio's own tenant's** — the read
  is `IHostLeaseRepository.ListForStudioAsync(tenant)`, so no other studio's lease can surface here.
- **Schedule rows** are booking-open slots, the same source `/s/{Slug}/classes` reads. The page
  carries every class of the 14-day window (#9278 — the seven-day strip reads its days from the list, so a
  cap emptied the days after the fifth class); the full list and the longer horizon stay on `/s/{Slug}/classes`.
- **Membership plans** come from `MembershipPlan` (Memberships, shipped #3729) — a tenant-owned,
  priced, sellable catalog entry (`Name`, `VisitCount`, `IsUnlimited`, `ValidityDays`,
  `PriceKopecks`, `IsActive`), distinct from the issued per-client `Membership` it mints. The read is
  the **existing** `GetMembershipPlansQuery(TenantId, ActiveOnly: true)`, whose own doc comment
  already reserves the `ActiveOnly` half for the storefront. #3739's acceptance criteria name a
  `GetPublicMembershipPlansQuery` — **no such query exists and none needs to be added**; what that
  criterion is really asking for (anon-readable, tenant-scoped through this page's own slug→`TenantId`
  lookup, never a global plan list) is satisfied by calling the existing one with the tenant this page
  already resolved. Verified 2026-08-12: the query and its handler have zero non-test callers today
  (`OrphanedHandlerGuardTests` allowlists them against #3731/#3642), so this region and the admin
  catalog are their first two.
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

## The first sentence (D52-V1, #10025)

Under the h1 — the phone `Meta` of PublicHero, the desktop `pub-desk-sub` — stands ONE sentence built by `PublicMetaDescriptions.StudioFacts`: «{вулиця}, {місто}. {N} занять цього тижня, від {min} ₴. Перше заняття — {trial} ₴.» A clause with no data is dropped. **When only the city is left** (no street, no classes, no trial) it would repeat the eyebrow, so the line names up to three declared disciplines, «Хатха · Віньяса · Пілатес» (board `SpacePublicRent`), and is not drawn when the space declares none; the meta description keeps the city (#13794); the prices carry a no-break space before ₴. The page does not repeat its name; the meta description is «{Назва} — » + the same sentence (`StudioHome`), one builder. The studio's directions and district are not on the public read model, so the clause is not drawn until they are. The meta description, and only it, also names up to three of the space's declared disciplines after the address («{вулиця}, {місто}. Хатха, Пілатес, Стретчинг. …»), and the title names up to three (#12749).

## Page regions

Order is the reading order on mobile; the web variant keeps hero · CTA · **Про студію** · gallery in the
left column and moves **every row region** — Розклад, Абонементи, Викладачі, Сторінки — into the second
one. Про студію goes with the identity half and not with the rows because it is a paragraph, not a row:
it belongs beside the name and the mark that the reader is already looking at (verified at 1440, both
themes, #5447). (This line
read "the last two" from #3629 until #3730; the mockup has stacked three there since #3720.)

> **The right column's own height is bounded, not left to grow with the row count (#5500).** Measured
> live on staging at 1440px: left column (About + Gallery) = 253px, right column (Розклад + Абонементи +
> Викладачі + Сторінки) = 537px — more than double, and the ratio worsens the more a studio has to list
> (more halls, more upcoming slots, more plans). The asymmetry is genuinely content-driven, not a fixed
> defect one studio happens to exhibit worse than most (§*Purpose* of this page is not damaged by it),
> but an unbounded column still reads as an unbalanced front door on every studio whose right column has
> more than a couple of rows in it — which is the common case, not the edge one.
>
> **Chosen here: cap the right column, rather than accept the asymmetry or invent filler (#5500).**
> #5500 filed the observation and listed three options for a canon decision — accept, cap/scroll, or
> add filler — without resolving which one, on purpose: "the right answer depends on how much this
> matters visually across many studios' real data." This section records the implementation's pick of
> option 2, not a ruling anyone with product authority made; **flag for the owner if a different option
> is wanted**, since the issue explicitly left that call open. **Superseded at ≥48rem by #7570:** the two-column grid and its `max-height: 70vh` cap are gone with the old desktop head — the desktop is the frame described under «The desktop frame» (the photo stays while the right column scrolls with the page), and the column-bound guard test was retired with the rule. The note below is kept for the phone page, where the sections stack as before.

0. **Eyebrow (#5690)** — «← Викладачі», a named-destination link to `/practitioners` above the hero.
   Same rule and placement as `p/[slug]/spec.md`'s own eyebrow (#5690, added alongside this one) — the
   directory lists both practitioners and studios (#3610), so it is the correct "up" destination from
   this front door too. Labelled with the directory's own title (`Directory.Title`), never a bare "←
   Назад" (page-canon §3). Sits above the hero, not on the CTA — navigation to a different page is not
   an action *on* this page, the same split `PublicContentPage`'s `pub-content-eyebrow` and
   `VenuesPage`'s `ven-eyebrow` already draw.

   **Before this task, this page had no back-link at all** — #5596's review found that `/p/{slug}`'s
   only "way back" was LandingLayout's global «Викладачі» nav item (#3612), not a contextual
   affordance, and the same was true here: neither this spec nor the practitioner sibling prescribed
   one.

1. **Hero** — nebula aura, studio mark, name, «Простір · <район>, <місто>» (D52-K28), the address line (text only since #6926 — the map
   link moved into the action group, region 2). This answers *what is this and where* before anything else.

   > **One social network is centred (#6926, owner review of prod 2026-10-02).** `.sh-hero` centres its text, not its
   > children, so the Соцмережі row (a 300/420px-wide box) sat flush left under a centred hero whenever it held a single
   > key — the lone glyph floated in the middle of a box that itself hung off the left edge. The row now centres itself
   > (`align-self: center`), and a row of exactly one key shrinks to that key's width instead of drawing a 300px rule
   > around it. Two or more keys keep the equal-width row and its overflow ladder unchanged.

   > **The studio mark (#4086).** The mark leads the hero, above the name: a visitor arriving from an
   > Instagram bio asks *am I in the right place* before *what is this place*, and a mark answers that
   > in one glance where a name has to be read.
   >
   > **Geometry is the mockup's, and it is deliberately NOT the classes page's.** Here the slot is
   > **96px** with the mockup's `.disc.studio` squircle (`border-radius: 26%`) over the frosted
   > `.avw` well; on `/s/{Slug}/classes` it is a **56px circle** (`.cls-studio-avatar`). The two differ
   > because their contexts do: this is a centred hero whose job is identity, that is a compact header
   > row above a schedule. A first draft of this section asserted one shared 56px circle for both and
   > was corrected against this page's own mockup — the squircle predates #4086 and was never up for
   > revision by it.
   >
   > **Two states, both complete.** With `Tenant.LogoRef` set, the slot is the studio's own uploaded
   > mark, served `/media/{ref}` and masked to the slot's shape. With it null — every tenant until it
   > uploads one — the slot is the **generated initial disc** the mockup has always drawn. The fallback
   > is not a placeholder awaiting an upload; it is the permanent rendering for a studio that has no
   > logo, and most will not have one.
   >
   > **The mask is a MASK, not a crop** (`FlowUpload` → `CropShape.Square`): the stored bytes stay
   > square, so one asset serves both this squircle and the classes page's circle, and still renders
   > correctly anywhere it is later shown unmasked.
   >
   > **`object-fit: cover`, no padding — reverses the original "never `cover`" stance (owner ruling
   > 2026-09-09, #5498, supersedes the paragraph below).** The mark now fills its slot exactly like any
   > other photographic asset on this page, cropping rather than padding when the uploaded square's
   > content doesn't reach the frame's own edges. Reported live (staging, 2026-09-09): a studio's
   > uploaded mark rendered visibly smaller than its 96px slot, with a plain-colour margin on every
   > side. The upload-time crop was cleared of blame first — `FlowUpload`'s `CropShape.Square` step
   > geometrically guarantees the confirmed bytes always *cover* the destination frame
   > (`crop-geometry.js`'s `cover()` floor, `CropGeometryTests`), so no pipeline stage could have padded
   > a freshly-cropped mark. The actual cause was `.sh-mark-img`'s own `padding: 14%` — carried over,
   > unchanged, from the mockup's placeholder **SVG glyph** styling (`.disc.studio.mark`), which
   > genuinely needed breathing room around an icon. Applied to a real uploaded photo instead of an
   > icon, the same padding baked a margin into every studio's mark. The `contain`/never-`cover` choice
   > below was real and reasoned, but for an icon-shaped placeholder, not for the photographic asset
   > this slot actually renders once a studio uploads one.
   >
   > ~~`object-fit: contain` on a transparent ground, **never `cover`** — a logo is authored artwork with
   > its own margins, and cropping to fill would cut the mark. This is the one place a studio image
   > differs from a photo: a hall photo may be cropped, a mark may not.~~ **Superseded above.** An
   > authored logo with real transparent margins is now cropped to the frame exactly like any other
   > studio photo — the owner's ruling accepts that trade for every mark, not only photographic ones,
   > since distinguishing the two at upload time (considered and declined, #5498) is materially more
   > work for a case that mainly means "frame the logo with more margin before uploading it" if a studio
   > wants breathing room preserved.
   >
   > **Decorative, not an action.** The mark carries `aria-hidden` and no link — the studio's name sits
   > directly below it and is the accessible identity. A mark that navigates somewhere would be a second
   > affordance competing with the CTA for the one thing a visitor came to do.
   >
   > **It is not the platform's mark.** `LandingLayout`'s `FlowWordmark` and the site favicon stay
   > FlowOS's own for every tenant (`brand-mark.md`); this slot is the tenant's, and the two never
   > substitute for each other. Per-tenant favicons are explicitly out of scope — serving one needs a
   > per-request document-head change this page does not own.

   > **Соцмережі (#5499) — the studio's own accounts elsewhere, in the identity cluster, not beside the
   > CTA.** Companion decision to `/p/{slug}`'s own Соцмережі (#5514, decided the same week): the two
   > front doors are deliberately one design language, and this region reuses `/p/{slug}`'s exact
   > networks, canon order, value object (`SocialLink`, `docs/domain` shared kernel — moved out of
   > Practitioner into BuildingBlocks precisely so `Tenant` could carry it, #5499), brand-key visual law
   > (monochrome `FlowIcon` glyph over label, equal width, hairline dividers, wraps rather than
   > squeezing or scrolling), and input contract (a handle or a full link, resolved and stored as an
   > absolute URL, `rel="me"`).
   >
   > **Placed under the hero, before the CTA — not joined to it, and that is the divergence from
   > `/p/{slug}`. (#6926 revisits this: the CTA now has a group — map, call, CTA — but the Соцмережі row stays its own row
   > above it, because those keys are the studio's accounts elsewhere and the group's keys are what to do *here*.)** The practitioner ruling put the social keys on the `pub-plate` toolbar beside
   > «Поділитись» because that toolbar already existed as a *group* of equal actions (Follow, Share).
   > This page's CTA has no group to join: region 2's own canon note above is explicit that the CTA is
   > component-canon §4's **solo action** — "it does not route through §4's FlowPlate/bottom-sheet
   > resolution... nothing to group, nothing to defer" — and dressing it as a multi-key row would
   > violate the same rule #5449 wrote this page's CTA against. So the keys render as their own row in
   > the identity cluster, directly under the hero (mark, name, kind, locality, phone) and above the
   > CTA — the same "one glance, no scroll" placement principle the practitioner ruling gave for *why*
   > social keys sit near the visitor's first look, applied to this page's own structure rather than
   > copying its literal toolbar.
   >
   > **Overflow (#6835, owner request 2026-10-02).** The row never wraps of its own accord: it steps down
   > full → icon-only (captions hide on all keys at once, ≥ 44px keys) → equal groups behind a toggle, by
   > the row's own width — contract in [`components/FlowKeyRow/spec.md`](../../../components/FlowKeyRow/spec.md),
   > canon §3b. This replaces «wraps rather than squeezing or scrolling» above. Measured before the change:
   > 7 networks → 2 rows at 390 and 1440, uk and en, both themes (the row is capped at 300/420px).
   >
   > **Absent entirely when the studio has set none** — no heading, no empty row — the same rule every
   > other optional region on this page follows (Про студію, Абонементи, Сторінки).
   >
   > **Domain and write path.** `Tenant.SocialLinks` (Platform module), same shape as
   > `PractitionerProfile.SocialLinks`: `SetSocialLink`/`ClearSocialLink`, jsonb column persisted by
   > network NAME (never ordinal — a name survives `SocialNetwork` gaining a member; an ordinal would
   > silently relabel every stored row). Written from the studio's own settings (`StudioSettingsBody` →
   > **Соцмережі**, `docs/ui/components/StudioSettingsBody/spec.md`), one network per commit — that tab
   > has no dock (#2648: every row saves itself), unlike `/practitioner/profile/edit`'s batch form, so
   > there is no batch command here, only `SetTenantSocialLinkCommand` per row.
   > **Follow «В обране» (#6668) — the studio-follow lives HERE, not in `EventDetail`.** Until revision 3
   >
   > **#7218 — its glyph is the bell** (`bell` in both states, was `add` / `check`); the word and `aria-pressed` carry the state.
   > of `components/EventDetail/spec.md` the studio-follow sat on the class detail's header; the owner moved
   > it to the studio's own page, where the follow is about the place itself. It is a quiet text action in
   > the identity cluster — on the kind line, «Студія · йога-простір · **+ В обране**» — **not** a key beside
   > the CTA (the CTA stays the §4 solo action). Shown only to a signed-in viewer (a `PlatformActorId`
   > claim) who is **not the host of this tenant** (following your own studio is nonsense, #2523); absent
   > for an anonymous visitor rather than a control that fails. `aria-pressed`, `add`/`check` glyph, «В обраному»
   > once set, and it feeds «Мої студії» through the same `IFollowClient.SetFollowingStudioAsync` the class
   > detail used — no new write path. It needs the tenant's id, so `StudioPublicHome` gains a trailing
   > optional `TenantId` (set by `StudioPublicHomeClient`); the anonymous public read otherwise exposes
   > nothing new.
2. **Actions — «Мапа» · «Зателефонувати» · «Записатися на заняття»** — one group of keys, the primary CTA last. The CTA
   leads to `/s/{Slug}/classes`, never directly into a booking: choosing a class is the visitor's step, not ours.

   > **Owner ruling 2026-10-02 (#6926): the map link, the phone and the CTA are ONE control group.** On the live page
   > (`/s/syntez`) they were three loose items on three lines — the map link trailing the address, «Зателефонувати +380…»
   > on its own line, and the CTA a floating text line two regions down — so the visitor's three ways to act on the place
   > were scattered across the hero. They are now a single row of equal keys (`.sh-actions`, glyph over caption, hairline
   > between, none around — the visual law of the Соцмережі row and of `/p/{slug}`'s `pub-plate`; `location-pin`,
   > `phone`, `calendar`), centred and bounded to 420px, never a full-width bar. The **CTA key alone takes the take ink**
   > (§3, NORMAL weight, no fill) so the primary stays primary inside the group; the map and the call keep the muted key
   > tone. The map and the call render **only when the studio published them** (#3662 — a key with nothing behind it is
   > worse than none), so a studio with neither shows the CTA key alone, which is the old solo CTA's one-key row. The
   > phone *number* is no longer printed in the hero: it is the key's `title` and part of its accessible name
   > («Зателефонувати +380…»), and `tel:` still dials it. The group sits after the Соцмережі row, where the solo CTA sat.
   >
   > **Canon.** This supersedes the solo-action reading below *for this region*: the surface now has several actions, so
   > §4's solo clause no longer applies to it, and the shape is the already-ratified equal-key row (§3b, `FlowKeyRow`),
   > not a new one. The §3 and full-width rules below still bind the CTA key. A surface with ONE action is still §4's solo
   > action.
   >
   > **Canon (#5449, as it stood before #6926).** This was the page's *only* action, not a group — so it does not route
   > through component-canon §4's FlowPlate/bottom-sheet resolution (nothing to group, nothing
   > to defer). It is governed by §3 alone: take-coloured text, **NORMAL weight**, no fill, no
   > glow, no underline — and, per §4's own solo-action clause, never dressed as a full-width
   > button (`display:block`, padding, `border-radius`, bold). The shipped `.sh-cta` was
   > `font-weight: 600` and full-width/padded/rounded, which read as a filled button on the live
   > page while violating both rules at once; it renders as plain primary text now.
   >
   > **Booking gate (#3745, owner ruling 2026-08-06).** `Tenant.BookingOpensAtUtc` (null = always
   > open) gates whether the studio accepts a booking at all — independent of any slot's own
   > `BookingOpen` status. While gated, the CTA reads **«Переглянути розклад»**
   > (`StudioHome.PrimaryCtaPreview`) instead — same target (`/s/{Slug}/classes`), a different
   > promise: the page cannot offer to book what the server refuses. `syntez` carries the gate
   > until 28.08.
   >
   > **Deliberately NOT aligned with `/p/{slug}`'s soonest-session CTA (#5511, owner ruling
   > 2026-09-10).** #5495 made the practitioner page's CTA book the soonest session directly
   > (`/s/{tenantSlug}/book/{slotId}`), citing this page's CTA as the same-principle precedent —
   > and that citation does not survive contact with what each page actually has. The asymmetry
   > was never the shared principle («choosing the class stays the visitor's step»); it is that
   > `/p/{slug}` had no dedicated schedule page to anchor into, and `/s/{Slug}/classes` already
   > exists. A studio's front door also carries two states a practitioner page has no equivalent
   > for, and neither has an honest reading under a "book the soonest class" key: the booking-gate
   > row above (CTA already changes its *words*, not its *target*, to stay honest under the gate)
   > and *no bookable slots, but classes exist* (below — the CTA must never hide, and there is no
   > slot to book). Ruled: this CTA keeps routing to `/s/{Slug}/classes`; the two storefronts
   > diverge knowingly, not silently.
3. **Про студію (#5447)** — the studio's own sentence or two about what this place is, from
   `Tenant.About`. Third, between the CTA and everything that follows: the hero answers *what is
   this and where*, the CTA offers the action, and this answers *what kind of place is this* —
   the question a visitor arriving from an Instagram bio actually carries, and the one the page
   used to answer with a schedule. Absent entirely when the field is unset: no heading, no empty
   state, the Сторінки rule. Plain text, line breaks preserved, no markdown, no links, no CTA —
   the same restraint `.pub-bio` keeps on `/p/{slug}`.

   > **Below 48rem since D52-X75 (2026-12-08):** this is not a region of its own — the text is on the hero, three lines and «Докладніше ›» to its sheet. The region as written here is the desktop tab «Про простір».

   > **Where the text comes from — the open question #5447 was filed to settle.** Two candidates
   > were on the table: a `Tenant` field of its own, or an excerpt of a designated content page.
   > **It is a field**, on three grounds.
   >
   > *Canon symmetry.* `/p/{slug}`'s About row already reads `PractitionerProfile.Bio` — a
   > profile field, rendered when set and absent when not. The two public pages are deliberately
   > the same language (§*Purpose*); sourcing the studio's half from a different mechanism would
   > make them speak two.
   >
   > *An excerpt would make the product guess.* Nothing designates a studio's About page today,
   > and the only order this page has over a studio's pages is `UpdatedAt` descending
   > (`PublicContentClient.ListPublishedPagesAsync`) — so "excerpt the first one" means a
   > «Правила відвідування» edited yesterday becomes the studio's self-description. Introducing an
   > explicit designation is itself a new stored value with an admin surface, so it buys none of
   > the cheapness that made the excerpt attractive, and it spends it on a weaker guarantee. That
   > is the same failure the Абонементи rule already refuses: the product making a claim on the
   > studio's behalf from a value that does not mean what it is being read to mean (#3416).
   >
   > *An excerpt cannot be edited where it is read.* A studio changing what its front door says
   > about it would be editing a content page's first paragraph to move a sentence on a different
   > page — a coupling nobody can see from either end.
   >
   > What the field costs is stated plainly, because it is the argument's weak side: a new stored
   > value, a migration, and an admin surface (Налаштування → Профіль). It buys a studio that
   > has published nothing at all — the pre-booking-window case this epic keeps meeting — a front
   > door that still says what it is.
4. **Gallery** — the studio's own published images (drum), the same shared component as the profile
   drum (component-canon §6a/§6d, `Gallery.razor`).

   > **Below 48rem since D52-X75 (2026-12-08):** no drum — the photos are flipped on the hero. The drum is the desktop tab «Про простір».

   > **Domain grounding — where the images come from (#5453, superseded by #5501).** #5453 scoped this
   > region to `Hall.PhotoUrl` alone, on the grounding that adding a tenant-level gallery field would be
   > new stored state outside that read-only task. That left a one-hall studio — the common case —
   > structurally capped at exactly ONE gallery image, which the owner independently hit as a
   > user-facing complaint (#5501, staging screenshot 2026-09-09). **Canon decision (#5501): `Tenant`
   > gains its own curated `Gallery` (a `MediaRef` collection + a designated default, mirroring
   > `PractitionerProfile.Gallery`/`DefaultGalleryItem`), managed from `StudioSettingsBody`'s own
   > «Галерея» section** (`docs/ui/components/StudioSettingsBody/spec.md`). This is **additive, not a
   > replacement**: the region now composes the studio's curated photos FIRST, then each hall's own
   > `Hall.PhotoUrl` — a studio that photographed its rooms loses nothing, and a one-hall studio is no
   > longer bounded by its hall count. A studio with neither a curated gallery nor a photographed hall
   > still renders no region — the same absence rule every other optional region here follows.
   >
   > **Correction to this region's own line above.** "The same component as `/p/{slug}`" was checked
   > against the live practitioner page while building this region and found not to hold:
   > `PractitionerPublicProfilePage.razor` hand-rolls its own `.pub-gallery` grid — plain `<img>` tiles,
   > no scroll-snap drum, no `.scroll-chrome-none`, no depth ladder — never `<Gallery>`. Only `Profile`
   > (the authenticated own/peer view, `Components/Shared/Profile.razor`) and its edit body call the
   > real component today. This page's own Gallery region below is therefore the first PUBLIC surface
   > that renders the canonical drum; `/p/{slug}` migrating onto it is a separate, pre-existing gap this
   > task did not create and does not fix.
5. **Розклад** — **superseded (#8390): `PublicClassCard` and its spec no longer exist.** The phone's «Розклад» is the sheet (`StudioScheduleSheet`) and the desktop's is the frame's «Розклад» tab (`StudioDeskSchedule`), both described at the top of this spec; the text below is kept for the history. It used to be the nearest booking-open slots, drawn as **the classes-list card** (`PublicClassCard`, #6825); an online class (#7178) carried `Format` and the card's fact group stated «Місце · Онлайн».

   > **#6825 — owner rulings 2026-10-02 (supersede the row grammar, field-order and seats notes below, kept for the
   > history).** A staging screenshot showed this region as one run of free text per slot («Сьогодні · 18:00  Хатха-йога · демо
   > 350 ₴», then the teacher, then «Місце: 11 / 12» as plain text — no dots, no label/value row). It is a fourth public
   > event presentation beside the booking card, `EventDetail` / the studio-less booking card and the classes list, and it
   > now shares the classes list's card instead of a third shape: **ONE component, `PublicClassCard`**
   > (`docs/ui/components/PublicClassCard/spec.md`), consumed by `/s/{Slug}/classes` and this region — title, the
   > teacher (the slot's own name, #6793), the shared `FlowEventFacts` rows (Початок · Тривалість · Записані — dots and «N з M», filling-up
   > warms the card at ≤2 open — · Ціна, #6910; the focus-line/footer-fill shape of #6825 is superseded) and «Записатися». The card carries the time and
   > not the date, so the cards sit in **groups under a studio-day label** (`Сьогодні` / `Завтра` / `4 жовтня`). The old
   > `pub-fd-*` free-text row, its «Місце: N / M» / «залишилось місць: N» seats strings and the `.pub-fd-seats--urgent`
   > tone are gone from this region (the `pub-fd-*` rows remain for Абонементи). **Gated (#3745)** is unchanged in meaning:
   > while `Tenant.BookingOpensAtUtc` is in the future the card renders without «Записатися» (no `/book/{SlotId}` href) and
   > the honest «Простір відкривається <дата>» line follows the list. This region still reads `AvailableSlotDto` (no
   > `PublicClassSlot`, no description, no status): the card's model is built from it with `Status = Open`, and a full class
   > still never reaches the list (`GetAvailableSlotsHandler` drops `Available <= 0`).
   >
   > **Audit (#6825): the free-text fill is gone from every public page.** The only consumer of the
   > `StudioClasses.SpotsAvailable` / `SpotLeftSingular` / `SpotsLeftPlural` / `FullJoinWaitlist` strings was this region's
   > old row; they are deleted with it. Every other public surface states the fill as `FlowFillDots` (classes list, this
   > region) or as the `FlowEventFacts` row (booking cards, `EventDetail`). The one remaining text count on a public page is
   > `/p/{slug}`'s past-event row «N з M» (`ProfileSocial.RowPresentOfCapacity` — attendance of a class that has happened,
   > not a fill; deliberately untouched) and the hall chips' «N місць» (a room's capacity, not a fill).

   > **Field order (#5725) — converges on `classes/spec.md` → *Card field order*.** This region
   > renders the same shared order at its own (narrower) subset of fields: **time → title →
   > [teacher, once the drift below is closed] → footer(price → capacity)** — cover image and
   > description are deliberately absent here (§ Purpose: this is a "nearest few" preview, the full
   > detail lives on `/s/{Slug}/classes`). **This corrects the shipped row**, which currently reads
   > title-before-time (`title → when → price → seats`) — the opposite order from the classes
   > agenda card, and the mechanical half of #5594's "unstructured" complaint on this surface.

   > **Gated (#3745).** While `Tenant.BookingOpensAtUtc` is in the future, a row is not a link:
   > it shows title + when only (no seats count, no `/book/{SlotId}` href) — the schedule stays
   > visible, the booking affordance does not, because the server refuses that route too
   > (`PublicScheduleClient.GetSlotDetailAsync`). Below the list, an honest line reads
   > «Простір відкривається <дата>. Тоді ж відкриється запис на заняття.»
   > (`Schedule.SpaceAndBookingOpenAt`, the tenant's studio-local date), sourced from the same
   > field the gate itself reads — moving the date is a one-value
   > edit that keeps text and behaviour together.

   > **The teacher's face on the schedule card (#6926).** The card's 24px face is the teacher's photo, and the card draws only what
   > the home hands it. The home passed no face at all, so a teacher with a photo showed the generated initial on the schedule while
   > the «Викладачі» region below drew the photo for the same person. The slot now carries its roster `InstructorId`, and the page
   > reuses the face it already resolved for that teacher in region 6 (the person's photo wins over a tenant-side upload, #5537) —
   > no second read. A teacher with no photo, a slot with no instructor, and a rented class (named from the practitioner, no roster
   > row) keep the initial.
   >
   > **#6793 — the teacher line is now built, for rented classes first.** A class rented by a
   > hoteling teacher has `InstructorId = null` (the teacher is not on the roster) and a practitioner
   > `SlotOwner`; before #6793 its row named nobody, and a studio whose classes were all rented read
   > as a schedule with no teachers at all. Each row now carries an optional second line, the teacher's
   > name: the roster instructor's `DisplayName` when the slot has one, otherwise the **practitioner
   > owner's** `PractitionerProfile.DisplayName` when that profile is `Active` — the same
   > activeness gate Викладачі's own linking uses. Neither → the row stays silent; a public row never
   > invents a name (the rule the #3635 note below states). Row order is unchanged: time → title →
   > **teacher** → footer.

   > **Blocked field — the teacher (superseded by #6793 above; kept for the history).** The mockup's rows read «Хатха · Марія Савченко», but the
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

   > **Seats colour (#5732, follow-up to #5595).** The seats line now carries the same "filling up"
   > tone the in-product meter uses — `.pub-fd-seats--urgent` (`--ouchre-ink`, `font-weight: 600`,
   > full opacity) at `Available <= 2`, matching `StudioClassesPage`'s `.cls-spots--urgent` and
   > `BookingPage`'s `.bk-spots-urgent` (`classes/spec.md` → *Capacity / status states*). **There is
   > no equivalent `.pub-fd-seats--full` state, and this is a structural fact, not an oversight**:
   > this region reads `AvailableSlotDto` (`GetAvailableSlotsQuery`), not `PublicClassSlot`
   > (`GetPublicCalendarAsync`, `classes/spec.md`'s read) — see *Discrepancies* below, which already
   > flagged the DTO drift. `GetAvailableSlotsHandler` only adds a slot to the result when
   > `Available > 0`, so a class that fills up simply drops off this list instead of rendering a
   > «Немає місць · черга» row; `SeatsLabel`'s own `<= 0` branch (same copy key,
   > `StudioClasses.FullJoinWaitlist`) predates this finding and is unreachable dead code on this
   > page today. Making Full observable here means moving this region onto the same windowed,
   > all-status read `/classes` uses — a separate task, not this one's bounded scope.

   > **Seats wording (#5794) — this region used to render the free-count-only phrasing
   > (`StudioClasses.SpotsLeftPlural`/`SpotLeftSingular`) unconditionally, so the same class read
   > «залишилось місць: 11» here and «11 / 12 місць» on `/s/{Slug}/classes` for the identical fact.
   > `SeatsLabel` now threshold-branches exactly like `classes/spec.md`'s own *Capacity / status
   > states* table: `StudioClasses.SpotsAvailable` (`{free} / {capacity}`) above
   > `FillingUpThreshold`, the free-count phrasing at or below it. See `page-canon.md` → *§6d. Seats
   > / capacity wording* for the cross-surface ruling this correction follows.

   > **Price (#5030).** `AvailableSlotDto` now carries `PriceKopecks` (see *Discrepancies*
   > below), so every open row shows it beside the seat count — `PublicPriceDisplay.Format`
   > when priced, «Безкоштовно» when null or zero, never blank (same convention as
   > `classes/spec.md` → *Price*). This closes the gap #5030 reported: an anonymous
   > visitor previously saw no price anywhere on `/p/{slug}` or `/s/{slug}`, only one
   > navigation later on `/s/{slug}/book/{id}`.
   >
   > **Trial badge sits on the heading's line (#6926, owner review 2026-10-02).** The «Перше заняття — 300 ₴» pill is no longer
   > a row of its own under «Розклад»: the heading and the badge share one line (`.sh-section-head`), the title at the start
   > and the badge at the end, top-right of the region; on a narrow card the badge wraps under the title rather than
   > squeezing either. Everything below about *what* the line says and *when* it renders is unchanged — it is still gated on
   > there being a list (no upcoming slots shows neither the line nor the badge).
   >
   > **Trial offer mark (#4903), relocated to list level by #5594 / owner ruling 2026-09-14.**
   > When the tenant's `TenantTrialPolicy` is `Enabled` (`GetTrialClassPolicyQueryHandler`,
   > Payments module — read once per page load, same fresh DI scope
   > `StudioPublicHomeClient.GetAsync` already opens, ADR-0014), **one line renders above this
   > region's row list** — «Перше заняття — 150 ₴» when Mode = `Discounted` (the amount from
   > `DiscountedPriceKopecks`, formatted `PublicPriceDisplay.Format`, always present because
   > `TenantTrialPolicy.Validate` refuses `Discounted` with no price) or «Перше заняття
   > безкоштовне» when Mode = `Free` — same copy keys and visual as `classes/spec.md` → *Trial
   > offer mark*, which this page mirrors exactly rather than defining its own variant.
   >
   > **Superseded: a pill per row.** #4903 as shipped repeated the mark on every row and never
   > stated the amount, even though it was already in hand at render time — the defect #5594
   > reported live on staging 2026-09-13. The owner's ruling is explicit about why the relocation
   > is correct rather than merely tidier: the trial offer is a fact about the **studio** (one
   > policy, one tenant), not about any individual class, and no model exists today in which it
   > varies row to row — a per-row mark returns only if such a model is introduced, as the stated
   > exception rather than the rule.
   >
   > **No longer conditioned on price or on which rows are gated.** The line is not attached to
   > any specific row, so `PriceKopecks > 0`/the gate state no longer decide whether it renders —
   > only `TenantTrialPolicy.Enabled` does. It still renders only when this region has a list to
   > sit above (see *nothing published yet* → **Розклад ще не опубліковано**, above): a studio
   > with no upcoming slots shows neither the list nor a trial line floating over nothing. No mark
   > while the tenant's policy is unconfigured or disabled — same absence rule `classes/spec.md`
   > states. A gated schedule (booking not yet open, above) still carries the line: the offer is
   > informational, same posture the rest of this region takes.
6. **Абонементи** (#3730) — the studio's **active** `MembershipPlan`s, one row each: name · what it
   grants · price · a «Придбати» affordance, each row leading to `/s/{Slug}/buy/{PlanId}`. Placed
   directly after Розклад because the two are one question asked twice — the schedule says what a
   single visit costs, this says what coming regularly costs — and a visitor who has just read
   «888 ₴» against one class is exactly the reader for «8 занять · 5 600 ₴». Викладачі and Сторінки
   follow, because *who* and *read more* are trust questions a visitor asks after the commercial one,
   not before it.

   > **Why this is a region and not `/s/{Slug}/memberships`.** Ratified in `page-canon.md` §6
   > (*The membership OFFER folds into the front door; only the PURCHASE gets a route*) — the decision
   > is the graph's, not this page's, and this spec may say how the edge is drawn, never whether it
   > exists. The short of it: three rows do not earn a route, a payment state machine does.

   > **Row contents, and the one thing they must not invent.** `MembershipPlan` carries
   > `Name`, `VisitCount`, `IsUnlimited`, `ValidityDays`, `PriceKopecks`, `IsActive` — and nothing
   > else. So a row reads name · «N занять» or «Безліміт» · «діє N днів» · price, and **no
   > description, no per-visit unit price, no «вигідніше на 15%» comparison**: the aggregate holds no
   > copy field and no notion of a recommended plan, and a computed saving is a marketing claim the
   > studio never wrote. If a studio wants to explain a plan, it has Content Hub pages and the
   > Сторінки region below.
   >
   > **Price uses `PublicPriceDisplay.Format`** — the one public-surface money format
   > (`classes/spec.md` → *Price*), never `Money.ToDisplay()`. Unlike a class, a plan has **no free
   > state to render**: `MembershipPlan.Create` refuses a non-positive price
   > (`membership.plan_price_invalid`), so `PriceKopecks == 0` cannot reach this row. Do not port the
   > class card's «Безкоштовно» branch here — it would be a state the domain forbids, and dead copy in
   > a resource file reads to the next author as a state that exists.
   >
   > **Row grammar is `component-canon.md` §6d**, the same `pub-fd-*` flat line-row law the Розклад
   > rows follow — hairline separation, no card fill, no accent avatar (a plan is not a person and
   > not an event; there is nothing for the tuning-fork accent to tune to).

   > **Bounded by authorship, not by a page size.** `GetMembershipPlansQuery(TenantId,
   > ActiveOnly: true)` is **unpaged**, so this region takes no `Take(n)` — unlike Розклад (a
   > nearest-few window over an unbounded schedule) and Сторінки (a bound inherited from a paged
   > repository). A plan catalog is small because a studio authors it, and a studio with twenty live
   > plans has a pricing problem that a truncated list would hide rather than solve. If that ever
   > happens in the wild it is the evidence §6 names for revisiting the index route — not a reason to
   > silently drop rows off the bottom of a front door.

   > **Booking gate (#3745) closes the buy affordance too — recommended, and open for the owner.**
   > While `Tenant.BookingOpensAtUtc` is in the future the region renders **informationally**: rows,
   > terms and prices, no «Придбати», row not a link. The reason is not symmetry with the schedule, it
   > is a measurable harm: a membership's validity window starts on **the day the client paid** — the
   > grant handler anchors it to the payment instant in studio-local time
   > (`MembershipGrantOnSettlementHandler` → `MembershipPurchase.ValidityWindowFrom`, off the frozen snapshot — NOT the live plan's identically-named method, which this page never reaches) — so a 30-day pass
   > bought two weeks before the space opens is a 16-day pass, and nobody told the buyer. The honest
   > line already required near the schedule («Простір відкривається <дата>…») covers the page; this
   > region needs no second date.
   >
   > **The region owes structured data, and it is #3739's to ship (#3963).** Whoever builds these rows
   > also emits a `schema.org/Offer` per active plan — name, `price`, `priceCurrency: UAH` — off the same
   > `GetMembershipPlansQuery` read the rows render from, reusing `JsonLdSchemas`' offer shape (built for
   > `/s/{slug}/classes` in #3963, which is where the working example is). There is **no free branch**:
   > `MembershipPlan.Create` refuses a non-positive price (`membership.plan_price_invalid`), unlike a class,
   > whose unpriced slot is a real zero-priced offer. #3963 stopped here deliberately rather than emitting
   > the markup ahead of the rows: structured data must describe what the page *shows*, so plan prices in
   > the head of a front door that displays none is precisely the defect a validator exists to catch — and
   > it would also make §6's *"already advertised inside `/s/{slug}`"* look satisfied while a visitor still
   > sees nothing. Half the case against a `/s/{slug}/memberships` route rests on this markup existing, so
   > it is not a finishing touch on the region; it is part of what makes the region the ruled answer.
   >
   > This forgoes real prepaid revenue, which is a commercial call for the owner, not a canon one:
   > **if pre-opening sales are wanted, the fix is in the domain, not here** — the window would start at
   > the later of payment day and the tenant's opening day, which is a change to
   > `MembershipGrantOnSettlementHandler`'s anchor with its own issue. Selling now against a
   > purchase-day window is the one option that should not be taken.

7. **Викладачі** — the teachers of this studio, each row leading to `/p/{slug}` where one exists.
   This is the studio half of the discovery graph (§6: *a studio's page lists its teachers — and
   back*).

   > **#12443 — where the list is.** The teachers are drawn in the «Викладачі» sheet on a phone and in the «Викладачі» tab from 48rem
   > (`StudioTeacherRows` for both). The section under the hero, its fixed window (#6824) and its empty line are gone.
   >
   > **#6793 — renting teachers share this list.** After the studio's own teachers (roster order),
   > the region lists every teacher with a **live** `HostLease` on this studio (domain grounding above),
   > one row each, ordered by display name, deduplicated by person — two live leases for one teacher
   > (two halls) are one row, and a renter who is **also** a linked roster instructor is shown once, as
   > the studio's own teacher.
   >
   > **A renter is not told apart (D52-X37).** A renter's row is the same row as an own teacher's; the «Орендує приміщення»
   > line left the page with the section under the hero (#12443). Each renter links to their `/p/{slug}`. A renter whose practitioner profile is not `Active`
   > is **not listed**: the profile is where the public name comes from, and this page names only what
   > is already public somewhere else (*Public vs private* above) — so unlike an own teacher there is
   > no plain, unlinked renter row. The avatar resolves exactly as #5537 orders it, minus
   > step 2 (a renter has no tenant-side upload).
   >
   > **Not a roster, not a staff surface.** Nothing here makes a renter a `StudioInstructor`, adds
   > them to the schedule's instructor filter, or shows them on `/admin/*` or the studio's staff
   > feed (DEC-094/#6678).
   >
   > **Public vs private still holds.** The row names a person and a fact — «орендує приміщення» — that the
   > studio itself publishes by listing them. It carries **no rate, no window dates, no lease status
   > and no Довіра** (DEC-035): rent terms are the studio's and the teacher's business, not a visitor's.

   > **#5537 — WHOSE face the slot shows.** `StudioPublicTeacher.AvatarUrl` is resolved by
   > `StudioPublicHomeClient` in this order, and the order is the point:
   >
   > 1. **A linked instructor shows the PERSON'S own face** (`FlowOSUser.AvatarRef`, via
   >    `IPersonAvatarClient.GetManyAsync` by actor id) — one face, and it belongs to the human, not to
   >    a role or to a tenant-side record (#2681). It **outranks** a tenant-side copy when both exist: a
   >    studio's older upload for someone who has since joined must not outrank the face that person
   >    maintains.
   > 2. **A placeholder keeps `StudioInstructor.AvatarUrl`** — the photo the studio uploaded by hand for
   >    a roster entry with no FlowOS account, under the *tenant's* media scope (#3336). Unchanged.
   > 3. **Neither → the generated initial disc**, which is a complete rendering, not a slot awaiting an
   >    upload.
   >
   > Reported by the owner from a live stand, 2026-09-10: linked teachers with uploaded photos all
   > showed the initial disc, because step 1 did not exist — the row passed `AvatarUrl` straight
   > through, and the only way to give a linked teacher a face from the studio side was to upload a
   > SECOND, tenant-side copy, i.e. exactly the parallel face #2681 removed. The seam is the Web layer,
   > the same one `/p/{slug}` uses for the same reason: Scheduling does not reference Platform, and this
   > client is already where the two are allowed to meet. `GetManyAsync` is asked **once per page** for
   > every linked actor at once, and not at all when the roster is all placeholders.
   >
   > **#5444 — the avatar slot.** Every row leads with a **36px `FlowAvatar`**, the row-scaled
   > instance of the one avatar (`component-canon.md` §7): `ImageSrc` is `StudioPublicTeacher
   > .AvatarUrl` when the teacher has one (resolved as above), `FirstLetter` the teacher's own initial otherwise — no
   > `Disciplines` (this page has none to give it), so the fallback is the plain soft-edged core +
   > initial, no nebula aura, the same "generated initial disc" every other avatar slot on this
   > page (`.sh-mark`) falls back to when its source image is absent. `AvatarUrl` is already a
   > rendered `/media/{ref}` path (`StudioInstructorClient`, same as `StudioInstructor`'s own
   > admin-side row) — no ref-to-URL composition happens here. The image sits in the avatar's own
   > fixed 36×36 box, so nothing shifts as it resolves; the slot is `aria-hidden`, linked or not —
   > the row's own name text sits right beside it and already carries the accessible identity, so
   > the avatar (whose own label would be a single initial) stays decorative rather than a second,
   > redundant announcement. The row keeps its existing 44px minimum tap target — the avatar sits
   > inside it, not instead of it.
8. **Сторінки** (#3720, extended #4085) — the studio's **published** Content Hub pages, one row each
   (title only), leading to `/pages/{Slug}/{PageSlug}` — **and, filling whatever slots remain up to
   the region's bound, the studio's instructors' own published pages**, leading to
   `/p/{ActorSlug}/pages/{PageSlug}`. Last, because it answers *read more about us* — the question a
   visitor asks after *what/where*, *when*, and *who*. Absent entirely when the region resolves no
   rows at all (see Required states).

   > **#4085 — why an instructor's own pages belong here.** A `PlatformContentPage` (an actor's
   > founder-bio, teaching philosophy, etc.) is deliberately portable and never tenant-scoped
   > (ADR-0013 dual-scope model) — by design, `GetTenantContentPagesQuery` cannot see it. That is
   > correct for ownership, but it left a real launch page unreachable from the studio's own front
   > door: measured live on `staging.mykhalchenko.org/s/syntez`, the founder's «Про засновницю» page
   > was published, correctly localized, and linked from nowhere on the studio's Сторінки list —
   > reachable only via Викладачі → the teacher's own `/p/{slug}` → *its* separate Сторінки region,
   > two extra clicks and a different navigation path than the studio's other three launch pages.
   > During the 15.08–28.08 pre-booking window (below), a studio's published pages are the *only*
   > content behind its front door — an instructor's own page is exactly the kind of content that
   > window exists to surface.
   >
   > **The join, and why it costs no new query.** `GetStudioInstructorsHandler` already resolves this
   > studio's instructor roster with each `LinkedActorId` (the same source Викладачі reads); for each
   > **Active** linked practitioner profile — the same activeness gate Викладачі's own row-linking
   > already applies — `GetPlatformContentPagesQueryHandler` (existing, DI-registered, the same
   > handler `/p/{slug}`'s own Сторінки region calls) returns their `Published` pages. No domain or
   > infrastructure query is added; this is a second Web-layer read alongside the first, same posture
   > as the original region.
   >
   > **Ordering: appended, not merged by date.** The studio's own pages render first (still
   > `UpdatedAt` descending, per below); instructor pages fill the remaining slots in roster order
   > (`GetStudioInstructorsHandler`'s own order — display name). A single "freshest first" order
   > across both would require joining two disjoint tables (`ContentPage`, `PlatformContentPage`) at
   > read time — the exact cost this region has twice declined to pay (see *Cost was measured* below).
   > Written down so the next reader does not mistake the split order for an oversight.
   >
   > **The row itself does not say whose page it is.** Same reasoning as the region's original design:
   > a row is title + chevron, nothing more; a visitor choosing what to read does not need to know
   > which aggregate owns it, only what it is called.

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

9. **Умови (#7666, D48-A6, board W31-04 `AmenPublic`, DEC-352)** — what the place has, as **read-only pills
   with no frame**, grouped as in the catalogue (Світло й безпека · Доступність · Зручності · Реквізит ·
   Хто може прийти), in that order, a group with nothing selected not drawn.
   - **Source:** `GetPlaceAmenitiesQuery` for the studio's tenant (ADR-0027: the system entries come from
     `ICatalogueReader` kind `Amenity`; the owner's own ones are text on `PlaceCharacteristics`). Read on
     the same call as the rest of the page (`IStudioPublicHomeClient`), in the same scope.
   - **Name of a pill:** the catalogue's `NameUk` / `NameEn` by the viewer's culture — not a resx value, because
     the name is catalogue data. The words around it («Умови», «своє», «немає:», the detail phrases) are
     resx, in `PublicResource`.
   - **Detail is in the pill:** a generator `до 6 год`; a shelter **`до укриття 2 хв`** — the alarm banner's formula, one source
     (`StudioConditionDetailText`) — and **`укриття в будівлі`** at 0 minutes (DEC-359, owner 2026-10-15); the
     owner's place («підвал») is a **second line** of the pill; the alarm outcome and its note are **not** shown
     here — they belong to the alarm banner, DEC-266); a lift
     `2 поверх`; parking `платна` / `безкоштовна`.
   - **Accessibility says what is missing (D48-A6):** in «Доступність» a line `немає: ліфт, доступний
     туалет` lists the system entries of that group the owner did **not** select. A person in a wheelchair
     needs the «no» more than the «yes». It is drawn only when the owner declared **at least one accessibility
     item** (a system one or an own one in that group): a studio that ticked only «Душ» has said nothing
     about access, and «немає: ліфт» would be a claim it never made (the same rule `DisciplinesWelcomed`
     follows — an empty declaration is «no opinion»).
   - **Own amenities (D48-A4):** drawn in their group (or in «Своє» when none, or when the stored group is no longer in the catalogue), with the small label `своє`
     and the dashed edge; never searchable, never in a filter.
   - **Not here:** «Поруч · з карти» waits for the maps card (#7634); the region renders without it. The
     catalogue filter on `/practitioners` (D48-A7) is a separate surface.
   - **Empty:** a studio that declared nothing draws no region at all — not an empty heading.
   - **Tabs on the desktop:** «Умови» is a section of the right column after «Сторінки»; D36's «wait for
     their read models» is now satisfied for this one.

## Required states

The §8 table applies in full. Four are page-specific and must be designed, not defaulted:

| State | Behaviour |
|---|---|
| **slug not found** | The studio 404 is a *public* 404 — it must not disclose whether a tenant with that slug exists in a non-public state. One message for "no such studio", whatever the underlying reason, **except a SUSPENDED space (next row)**. **#3719 — the HTTP status line must say 404 too**, not just the markup: this page's own not-found body used to render correctly under a `200 OK` status, indistinguishable from a real page to an external client (a crawler, a link checker, the sitemap-coverage check #3719 itself asked for). `PublicSurfaceExistenceMiddleware` (`src/Web/FlowOS.Web/Middleware/`) now resolves the tenant BEFORE the request reaches this page at all and, when it does not exist, answers with its own shared 404 body — this page's own `sh-not-found` block is unreachable for a direct navigation and stays only for the (pre-existing, out of scope) client-side SPA-navigation case where no new HTTP response is issued. See that middleware's own comment for why two earlier attempts (setting the status from inside this page's render) both failed against a live server: InteractiveServer discards a component's body once a non-2xx status is set, regardless of when. |
| **space suspended (D32-K-E3, DEC-292, #7532)** | The one non-public state that is NOT a 404, and only for the home `/s/{Slug}` itself: a student who follows a link to a suspended space is told, on that page, that the space «зараз не приймає записи» — the board [`SpaceOff`](../../../redesign/canvas/SpaceOff.html): the space's name and the phrase as the title, one line that the bookings and payments are kept, **the space's contacts** (the phone and the address the home already shows to anyone; nothing else), and a line that other spaces and the person's teachers work as before, with the way back («До «Актуальне»»). **The reason is never shown** (the owner knows it; DEC-292) and the read carries no private data — `GetSpaceStatusAsync` returns the name, the public phone and the public address of a space whose status is Suspended, and null for every other case, a deactivated or unknown space included, which stay the one public 404. The page answers `200` with `noindex`; the booking path refuses with the same words (`Booking.Error.TenantSuspended`). Every deeper address of a suspended space (`/classes`, `/shop`, a class) stays the public 404. |
| **slug renamed by the platform (#3898)** | The one case that is *not* a 404: a slug the platform itself corrected (`sintez` → `syntez`) answers **301** to the same path under the current slug, query string and any deeper segment carried through. The old address is what the studio printed in its Instagram/Facebook bio, so it is a link we published and must move rather than break. Decided in the same layer as the row above, and only between two live facts: **nobody currently holds** the old slug, and somebody **does** hold the new one. While a tenant still answers on the old name, its own states (suspended, unpublished page, unknown page) stay its own 404 rather than being cached forever as "moved to another studio"; and where the target holds nothing — the reference studio is in one seed profile only, so that is every `demo`/`dev-rich` database — the 404 stands, because a permanently cached 301 into a 404 is worse than the 404 it replaced. Wider than the routes that layer's existence check governs, deliberately — `/s/{Slug}/book/{SlotId}` is persisted as the payment provider's return URL, so a checkout begun before the rename comes back to the old address after it. An entry is removed once nothing outside the app points at it. |
| **tenant suspended / setup incomplete** | Same public 404, same mechanism. A suspended studio is not a broken page; it is a studio that is not there right now, and the visitor is not owed its operational state. |
| **nothing published yet** | Hero renders; empty regions state so plainly («Розклад ще не опубліковано») instead of rendering empty section headers. A studio that has published nothing is a legitimate state, not an error. |
| **no published content pages** (#3720, extended #4085) | The **Сторінки** region does not render — no heading, no empty message — only when **both** sources resolve nothing: the studio has published no tenant page, **and** none of its Active-linked instructors has a published page of their own. This is the one region that differs from *nothing published yet* above: an absent schedule is worth stating («Розклад ще не опубліковано») because a visitor came to find out when they can come, and silence would read as a broken page. Nobody arrives at a front door looking for an "about" page they have no reason to think exists, so an empty one announces a hole instead of filling it. |
| **no teachers, no renters** (#6793, #12443) | No «Викладачі» tile and no tab: with neither an own teacher nor a live renter there is nothing to open. |
| **no About text** (#5447) | The **Про студію** region does not render — no heading, no empty message — when `Tenant.About` is unset. The same rule Сторінки and Абонементи follow, for the same reason: an empty "about us" announces a hole rather than filling one, and the page has nothing honest to put there. This is the ordinary state for every studio the day the field ships, so the region must degrade to nothing without disturbing the reading order around it. |
| **no active membership plans** (#3730) | The **Абонементи** region does not render — no heading, no empty message, the same rule Сторінки follows and for a sharper version of the same reason. A studio with no plans on sale may be a studio that sells them at the desk, or one that does not sell them at all, and the page **cannot tell which**. «Абонемент оформлюється у студії» — #3642's own pre-feature copy — would be the product making a commercial claim on the studio's behalf that it has no field to check. Absence-of-a-value pressed into service as a meaning is the #3416 trap; the honest rendering of "we do not know" is to say nothing. |
| **no bookable slots, but classes exist** | The CTA still leads to `/s/{Slug}/classes`; the Розклад region says there is nothing open right now. Never hide the CTA — a visitor who cannot book today may want the schedule anyway. |
| **booking not yet open, plans on sale (#3730)** | The Абонементи region renders in full — names, terms, prices — with no «Придбати» affordance and no row link, for the validity-window reason in *Page regions* above. Distinct from *no active membership plans*: there is something to sell and the studio is not open to sell it into yet. |
| **booking not yet open (#3745)** | Distinct from the state above — classes ARE open (`ScheduleSlotStatus.BookingOpen`) but the tenant-level gate is not. Schedule renders; every row is inert; the CTA reads «Переглянути розклад»; an honest «Простір відкривається <дата>. Тоді ж відкриється запис на заняття.» line appears (#3763). Server refuses the booking route regardless of what the UI shows (`PublicBookingEndpoints`, `PublicScheduleClient.GetSlotDetailAsync`). |

## Chrome, locale, SEO

- `LandingLayout` owns the header (wordmark · Викладачі · Увійти/Почати for anonymous ·
  `FlowLanguageSwitcher`). **This page authors content only** — it must not render a bar of its
  own (#3612), and the locale switcher must remain hit-testable over the page's content (#3614).
- The page is indexable and must carry its own title/description and be reachable in the sitemap
  sweep that #3606 established for public routes.
- **Title (#10315).** `{Name} · {up to two disciplines} · {district}, {city} — FlowOS` — the disciplines the space's
  published classes carry; a part with no data is dropped; with neither, `{Name} — простір[ на Подолі]`. `og:title` is the
  same string. Rule and examples: `docs/operations/visibility-baseline-2026-11.md` §4.5.
- **Thin page (#10314).** With no public class in the 30 days either side of now the page answers 200 but says
  `noindex, follow` and is not in the sitemap (same §4.3).
- **`LocalBusiness` JSON-LD (D43-M1, DEC-343, #7637).** The head carries one `schema.org/LocalBusiness`
  for the space — `name`, `url` (the canonical `/s/{slug}`), `address` (street and locality, when the
  space set them), `telephone`, `hasMap` (its Google Business Profile link) — built by the same
  `JsonLdSchemas.LocalBusiness` that `/s/{slug}/classes` uses, from the same fields the hero renders.
  It is the markup behind the link an owner pastes into a maps card (`?utm_source=maps`); booking
  inside the maps is later (#7231). An unknown space renders none.
- **Top spacing below the sticky header (#5594).** Owner-reported on staging 2026-09-13: the gap
  between `LandingLayout`'s sticky `.lp-nav` and this page's first text (the hero) read as too
  tight. `.sh-shell`'s own top padding is what sits in that gap — this page owns it because
  `LandingLayout` deliberately contributes none beyond the nav bar's own height (every other page
  on the layout sets its own top rhythm). Widened from `1.5rem` to `2.5rem`; the side/bottom values
  are unchanged and unrelated to this complaint.

## Listing rule — what this page must NOT become

The owner ruling of 2026-08-05 (#3610) makes a studio publicly listable when it has **already
published a public surface**: a Content Hub page, or classes open for booking.

**The existence of `/s/{slug}` is not such a surface.** Every studio will have this route the
moment #3629 ships, so treating it as evidence of consent would make the rule self-fulfilling —
it would filter nothing while appearing to filter something. The listing signal remains an
**intentional** act of publication: a Content Hub page, or booking-open classes. This page
merely renders whatever those acts already made public.

## «Запропонувати заняття» — the request sheet (#7415, D19-F3, DEC-242/243)

Boards: `SpaceFollow` (390, the entry), `SpacePropose` (390, the sheet), `DeskSpaceFollow` and `DeskSpacePropose` (1440), ratified in #10433.

- **Entry.** The link «Запропонувати заняття ›» sits under the facts on the phone (`PublicHero`) and under the schedule panel at 1440 (`PublicDeskFrame`). It is drawn only when the viewer has the space «В обраному ✓» and the space has a teacher with an account — there is nobody to address otherwise. It opens `?sheet=propose`, a place in the URL like every sheet here.
- **Sheet.** «Кому» (the space's teachers with an account; one teacher is a plain row) · «Що» · «Коли зручно» · «Формат» (У залі / Онлайн / Байдуже) → «Надіслати». At 1440 the same sheet is a 480px card centred over the scrim (`StudioSheetFrame` `Centered`).
- **What is sent.** `RequestSessionInterestCommand` to the chosen TEACHER (`PractitionerId`), the space as `StudioHintId`. The aggregate has no «Що» / «Коли зручно» / venue format, so they travel in the note («Що · Коли зручно · Формат»); the window is the next day at 09:00 in the studio's clock (stable inside a day, so a repeat is the typed duplicate, INV-REL-008); `SessionFormat` is `Individual`. A refusal (INV-REL-008 duplicate, INV-REL-010 cap of three open) is shown in the sheet, which stays open.
- **Behind `Release.Relationships.Seek` (#12147, D52-X63l/n/o).** «Коли зручно» is chips — seven days in one row (40×36), then ранок · день · вечір as three equal cells, both multi-select (`WhenChips`) — and the request is a `SeekSessionCommand` with no date; an optional «Кілька слів викладачу · необовʼязково» (200, grows with the text, no resize handle; `RequestNoteField`) joins the note («Що · Формат · слова»). The handle, title and space line stay while the body scrolls; «Що» is a 56 px row like «Кому»; the key reads «Надіслати запит» and waits for «Що», a day and a part. The propose sheet (`ProposeSessionSheet`) draws the same chips and note, and its «Що» / «Де» are fact rows that open a sheet; its note is offered on an addressed request only.
- **Privacy.** Nobody but the addressee reads the request; the student sees no other student's request and no counter (D19-F3, D19-F6).
- **Deviation from the board, on purpose.** The key reads «Надіслати», not «Надіслати Марії»: a name is never declined (D52-E5) and «Кому» already names the teacher.
- **In the app (#14074).** The same sheet over the page of the space, at the same address, which a link from outside opens too. The page names the teachers by a key of their own (`SessionRequestRecipient`) and the server finds the account behind it among the teachers of that space only, so no account reaches the page's answer. A failed request keeps what was written; opened again after a request was sent, the sheet asks for a new one.
- **Keyboard.** On a page no higher than 500 px — a phone with its keyboard up — every sheet of the space starts 40 px from the top, so the field being written in is seen under the pinned head.
- **Not here.** `/p/{slug}` carries no entry (the boards for it do not show one); the feed's «Запросити на заняття» on PractitionerDetail is unchanged.

## Discrepancies / backlog

- #3730 — this pass: the Абонементи region, the `/s/{Slug}/buy/{PlanId}` route it leads to
  (`buy/[PlanId]/spec.md`), and the `page-canon.md` §6 ruling that settles route-vs-fold-in for both.
  **#3739 builds them; nothing here is live yet** — this spec describes a region that does not render
  and a route that does not exist, which is the spec-first posture the task was filed for, not drift.
- **The whole purchase chain behind this region is already shipped and has no caller.**
  `MembershipPlan` (#3729), `MembershipPurchase` (#3732), Order provisioning and the four settlement
  grants (#3735/#3737/#3820) are merged and DI-registered; `RequestMembershipPurchaseCommand`,
  `GetMembershipPurchaseStateQuery` and `GetMembershipPlansQuery` have zero non-test callers. So the
  gap between "a studio can be paid for a membership online" and this page is **exactly two Razor
  surfaces** — this region and the buy route — plus #3731's admin catalog to author the plans at all.
  Worth stating because the reverse assumption is the expensive one: this is not a feature waiting on
  a backend.
- **#4086 — the studio mark, specced since #3629 and never built.** Region 1 has required a mark from
  the day this spec was written; the live hero is text-only (`sh-kind` · `sh-name` · `sh-where` ·
  `sh-tel`) with no `<img>` and no initial disc anywhere in `StudioPublicHomePage.razor` or its scoped
  CSS. The **nebula aura** the same line requires is also still unbuilt, and stays so — #4086 ships the
  mark alone rather than quietly widening into the rest of the region.

  Worth recording because #4086's own issue body located the gap on the **wrong route**: it reported
  «/s/syntez renders a generated single-letter avatar ('C') in the logo's place», but that avatar is
  `/s/{Slug}/**classes**`' `.cls-studio-avatar` — this page renders no avatar at all. Both routes get
  the logo, for the same reason and at the same size, but the two surfaces were in different states
  before it: one had a fallback to fall back to, the other had nothing in the slot at all.
- **Розклад rows read `AvailableSlotDto`, which now carries `PriceKopecks` (#5030) but still no
  `Discipline`** — `GetAvailableSlotsQuery`'s DTO, not `PublicClassSlot` (the calendar read
  `classes/spec.md` uses, which carries both). This spec's own *Розклад* region text describes the
  `PublicClassSlot` shape (line ~168), which the shipped rows still do not actually read — a
  pre-existing drift, not introduced by #4903 or #5030. #5030 added `PriceKopecks` to
  `AvailableSlotDto` directly (trailing optional field, `GetAvailableSlotsHandler` populates it from
  `ScheduleSlot.PriceKopecks`) rather than migrating this region onto `PublicClassSlot` — narrower and
  lower-risk for a bug fix, but it leaves the discipline field and the drift itself unresolved.
  Migrating this region onto `PublicClassSlot` (closing the drift and landing #3635's discipline
  field) is still a separate task.
- **#5732 (fixed here, partially) — the same `AvailableSlotDto` drift above is also why this page can
  never show a Full occupancy state.** `GetAvailableSlotsHandler` drops any slot with `Available <= 0`
  before this page's `UpcomingSlots` ever sees it, so the Full row `classes/spec.md`'s Capacity table
  requires has no path to render here regardless of styling — see the Розклад region's own *Seats
  colour* note above. This task shipped the reachable "filling up" tone only; migrating onto
  `PublicClassSlot` (the fix the bullet above already asks for) is the same prerequisite for both gaps.
- **#5453 (fixed here) — the Gallery region (this page).** Built for the first time: `Hall.PhotoUrl`
  composed through the existing `GetHallsQuery`, no new stored state. See the region's own domain-
  grounding note above for the sourcing decision.
- **#5501 (fixed here) — a one-hall studio could never show more than one gallery photo**, because
  #5453 scoped the region to `Hall.PhotoUrl` alone. `Tenant` now carries its own curated `Gallery`,
  composed ahead of the per-hall photos — see the region's own domain-grounding note above.
- **`/p/{slug}` does not actually call `Gallery.razor`**, despite region 4's own line above having
  claimed "the same component" — found while building this region against the live practitioner
  page. `PractitionerPublicProfilePage.razor` hand-rolls a plain `.pub-gallery` grid with none of the
  drum's canon (no scroll-snap, no depth ladder, no `.scroll-chrome-none`); only the authenticated
  `Profile` view uses the real component. Migrating `/p/{slug}` onto `<Gallery>` is a separate task
  this one did not create and does not fix.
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
