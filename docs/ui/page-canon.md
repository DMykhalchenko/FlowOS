# Page Canon — shell, layout law, navigation, onboarding & the projection contract

Trace IDs: TRC-SHELL-001 · TRC-IA-NAV-001 · TRC-CALENDAR-001 · TRC-FEED-PROJECTION-001 · TRC-UI-LIGHTNESS-001
Related: #1414, #1539

The authoritative reference for **how a FlowOS page/screen is assembled** — the shell, the layout law, navigation, onboarding, and how domain modules reach the UI. Derived from the эталон docs in `docs/product/` (TRC-* above); the эталон wins on conflict. Companion to [`component-canon.md`](component-canon.md) (per-control look) and [`sitemap.md`](sitemap.md) (the route surface). Builders read this before adding a page or layout under `src/Web/**`.

**The former `docs/ui/brand-assets/pages/` illustrations have been distributed into the canon folders** (#2138, 2026-07-07) and the `brand-assets/` folder itself has been removed (2026-07-07): each surface's эталон now lives at its own `docs/ui/pages/<route>/mockup.html` or `docs/ui/components/<Name>/mockup.html`, which — together with this doc — is the source of truth. The favicon/brand-mark source assets now live under `docs/ui/components/FlowWordmark/brand/` (`brand/favicon/`, `brand/wordmark-mono.svg`). Any residual mention of a since-retired `brand-assets` illustration below is a historical note, not a live dependency.

**Visual canon (illustrations, historical — see note above):** `pages/calendar/mockup.html` (shell + calendar + dock), `components/FlowAvatar/mockup.html` (avatar aura), the auth render. Doc wins over mockup (e.g. the dock is **3** buttons per spec, even where a mockup draws 4).

---

## 1. The OS shell (TRC-SHELL-001) — three layers
> **D13 (DEC-202, DEC-203, DEC-207 — owner 2026-10-12) supersedes the diagram and the top-bar / nav-dock bullets below where they differ.** Source: `docs/ui/redesign/decisions-D13-canvas-wave1.md`.
>
> - **Top-bar** (translucent, 12px blur — D13-T2): the **wordmark** and the **inbox** only. The role badge (`FlowRoleBadge`, #7053), the header search (#6172, DEC-200 F3) and the header avatar (#6944's account menu trigger, DEC-203 N3) are gone.
> - **Nav-dock** (phone): **Актуальне · Календар · Меню · Профіль** — four keys (DEC-203 N1). «Профіль» is added as a key (a disc with the initial) next to «Актуальне», which stays a key; this extends #6944 and is not a reversal. The 3-key dock without «Актуальне» is rejected (D13-N4).
> - **From 768px** the dock is a vertical glass **rail** on the left — wordmark and «Вхідні» at the top; at the bottom, bottom-up: **Меню** · **Календар** · **Актуальне** · **Профіль** (D13-A3). The menu is a panel opening from the bottom of the rail (D13-A4); on a phone it is a screen.
> - **The role is a filter category** («Роль»: Викладаю · Мій простір · Відвідую), not a mode; there is no facet switch in the bar. Activation rows live in the menu until the thing exists: «Відкрити студію» in «Мої простори» while the user has no space (the row «+ Створити простір» stays), «Стати викладачем» in «Викладання» while the user is not a teacher; they are not moved into «Профіль» (DEC-203 N9).
> - **Account menu content** (Налаштування, Pro, Вийти) is the «Профіль» screen (D13-N7); theme and language are there too (N6).


```
┌ top-bar ───────────────────────────────────────────┐  system strip (not section nav)
│  flowOS · роль (display)        [search][inbox]│[you]│
├ content ───────────────────────────────────────────┤  feed / master-detail
│                                                     │
│            ⌂ floating nav-dock ⌂                    │  Актуальне · Меню · Календар
└─────────────────────────────────────────────────────┘
```

- **Top-bar** = system minimum. **Left:** the **wordmark** only (`FlowWordmark`, themed via `--sumi`) — no role label (ratified smith 2026-07-13, #2611, superseding the #2609 display-only label described below: with the switch itself moved into the account menu, a separate indicator alongside it would be a second, redundant surface for the same fact). **Centre:** empty for now (no context label). **Right, in this order (ratified smith 2026-07-13, #2609/#2611 — supersedes the flat logout/language/gear/theme/bell row #2132 put here): bell** (Сповіщення + unread badge — stays a standalone icon, the one glanceable signal worth seeing without opening anything) · **`FlowAccountMenu`** (`FlowAvatar`, neutral/no-aura, as the trigger — `aria-haspopup="menu"`) opening a compact popover: the **facet switch** (multi-facet users only — one static indicator row for the active facet, #2057's rule that the current facet is a state not an action, plus one clickable row per other held facet), then — for any facet the user does **not** yet hold — an **activation row** (**#2890**: «стати викладачем» is a full-page POST to `/account/activate-teacher`; «відкрити студію» links to `/onboarding/host`), then a hairline, then **Налаштування** (→ gear icon, `/me/settings`), then a hairline, then **Вийти** (Sign out) at the bottom — the same shape as the reference pattern this issue named. Besides the search (#6172, below), only **two** things sit in the bar itself; everything else that used to be a standalone icon or label is one tap/glance inside the account menu. **#7053 (epic #6941, owner 2026-10-07) reverses #2611, #2890 and #2691 here: the role is a badge-dropdown in the bar — `[search][bell][role badge][account]`** ([`FlowRoleBadge`](components/FlowRoleBadge/spec.md)) — and it alone carries the facet switch and the activation rows; `FlowAccountMenu` is only the account again (Налаштування · Розблокувати Pro · Платформа · Вийти) behind the person's own `FlowAvatar` as its trigger. «Профіль» and «Зворотній звʼязок» left the menu for the launcher sheet (`pages/workspace/spec.md` → *Account tiles*). Where the sentence above describes the switch, the activation rows, the role-icon trigger, Профіль or Зворотній зв'язок inside the account menu, #7053 wins. It indicates; it is **not** section navigation. **The search (#6172, owner-ratified 2026-09-24) is the third item, LEFT of the bell — `[search][bell][account]` — on every authenticated page:** it searches every feed cell the actor reaches, so it belongs to no one page ([`FlowHeaderSearch`](components/FlowHeaderSearch/spec.md)). Collapsed to an icon at every width; tapped, the field takes the whole bar over the wordmark (centred and capped at 640px on a wide screen, using the empty centre). Typing suggests cells by name; Enter searches their rows, grouped by cell; every result leads into the feed. (A small live/connection indicator next to the mark is optional.)
- **Nav-dock** = bottom floating island, **exactly three buttons: Актуальне · Меню · Календар** (#6944, epic #6941, owner 2026-10-04 — reverses #6368's Календар · Меню · Профіль: «Актуальне» is a key again and «Профіль» moved to the header account menu), vertical (icon over label), a **fixed-width pill** (content-sized; only minor mobile adaptation — never edge-to-edge, never a horizontal section bar). **Identical for all facets** — role-specific surfaces (teacher Розклад, host Студія) appear as **projections inside Стрічка / Календар**, never as extra dock/nav items. **On mobile** the dock **floats over** the content with a **fade (not blur)** above it — and that fade **reaches exactly as far as a scroll body reserves for it** (#3315). Its geometry has one source: `--dock-h` (the pill's own footprint), `--dock-fade-ramp` (the roll-off above it) and their sum `--dock-fade-h`; the fade is **fully opaque from the top of the pill down**, so the only band that tints content is the ramp. **A body holding content at REST — a form, a settings list, a detail sheet, a profile — reserves `--dock-fade-h`**, so its last row comes to rest ABOVE the fade at full tone: a field or an action key at the end of a form is not something to dissolve. **The feed reserves `--dock-h` only** — its rows are *meant* to recede under the dock, which is what the ramp exists for. Reserving the pill alone (96-120px against a 300px fade) put the last control of every form under 55-80% page tone; raising one surface's number without touching the fade — #2404's 180px — cleared the hit area and never the tone. **On large screens** the dock sits **below** the floating window, separated by a **fading line + light** (not a tonal band) — the window "floats". Sunken-key press; hairline slits between keys; **no outline, no shadow** (TRC-UI-LIGHTNESS-001). **Пошук is per-surface** (feed toolbar, the gate, etc.), **never a dock key** — the dock stays exactly three. A universal 4th key that searches *any* active page would require every surface to expose a search contract (costly); deferred until it's worth that price. **Implementation:** give the dock an **explicit width** — an absolutely-positioned dock with `overflow:hidden` and auto width shrink-to-fits against `left:50%` and clips the last key. **Destinations:** Календар = the planning desktop; Профіль = the role profile (§5a); **Меню is not a destination** — it raises the **launcher sheet** (the app-launcher grid, `docs/ui/pages/workspace/spec.md`) over the current page without navigating, and is lit only while the sheet is up, reading «Закрити» with ✕ (#6368, owner ruling 2026-09-26 — «просто убрав кнопку воркспейс, добавить кнопку меню, которая по клику поднимала бы шторку над любой поверхностью»). «Актуальне»/Стрічка is a tile in that sheet, not a dock key. The sheet replaced the `/me/workspace` page (#5335), whose route is gone. Only the nav-mode dock carries «Меню»; a contextual dock (§4a) does not. The home landing is «Актуальне» again (line ~50).
- **Browser tab title (#4568).** A page that appends the product name to its tab title joins it with an **em dash**: `<title> — FlowOS`, space, em dash, space. The rule is about the **join**, not about mandating a suffix — 23 of the 67 `<PageTitle>` blocks that ship today append nothing (`/`, Стрічка, Календар, event detail, the studio and practitioner public pages that carry their own suffix resource) and are correct as they are. One separator for the whole product — the ASCII hyphen is not an alternative, in markup or in a resource that builds the suffix itself. This is written down because it was not: 19 pages shipped the hyphen and 25 the em dash, and it was **not** the admin/public split it looks like — `CreateHallPage` took the hyphen and `PractitionerSchedulePage` the em dash, both Practitioner surfaces. Two habits coexisted precisely because neither canon file said anything about tab titles, so a page copied whichever neighbour it was written next to. `PageTitleSuffixTests` asserts both halves — the separator in every `<PageTitle>`, and that no resource ends in a hyphenated product name — because the markup half alone leaves the hyphen legal one indirection away.
- **Header path / breadcrumb: removed** — superseded by the **feed-drum label** (the active group / context is named by the drum itself, §6a). No duplicated breadcrumb in the top-bar.
- **Where things live:** settings = the account menu's **Налаштування** item (top-bar, right) → the **unified `/settings` tree** (§5a, epic #6941: the three per-facet rings `/me|/practitioner|/admin/settings` are retired into one route with four sections Акаунт · Учень · Викладач · Простір). Role switching **and activating** a new facet (Teacher/Host) both live in **the role badge in the top bar** (#7053 — they lived in the account menu until then; #2611 the switch, between already-held facets; **#2890** the activation rows, for facets not yet held — «стати викладачем» / «відкрити студію») — both are quick identity actions, not settings. The **§5a "Роль і студії" settings category is retired** (#2890): its only remaining content was activation (now here) and the teacher **Колаборації** link, which becomes a **teacher-feed assist row** (§6a, gated on the *active* Teacher facet — #2762), the canon home for a teacher's working action. Language/theme = settings **§5a "Вигляд"** — the sole control surface again as of #2609 (see §5a for the #2132 reversal). Notifications = bell (top-bar, standalone). Sign-out = the account menu's last item. Profile = the launcher sheet's **Профіль** tile (#7053; it was an account-menu item #6944, a dock button before that, #6368); **Зворотній зв'язок** = the sheet's tile too (#7053; it was an account-menu row, #5404).
- **Landing page after an explicit facet switch: always the facet's home, never "back to where you were" (ratified Tesseract 2026-08-31, #4794).** Owner report: after switching facet the user felt "dropped somewhere unpredictable." The alternative — return to the page you were on, when the new facet may still see it — was rejected: it would require resolving, for an arbitrary route, whether the *new* facet is permitted there before navigating (a route→policy classifier), which is exactly the shape #4793 removed from `MainLayout` for silently drifting as an ever-growing exception list. `FlowAccountMenu.SwitchToAsync` already always navigates to `FacetRoutes.Home(facet)` — this entry ratifies that as the decision rather than an accident, and closes the "falls back to home instead of a 403" question by construction: the switch never targets the *previous* page, so a facet-scoped page it isn't permitted for is never the navigation target in the first place. **Amended #6318, then #6368 (owner rulings 2026-09-26): the home is `/me/feed` («Актуальне») for every facet** — Актуальне is role-scoped to the active facet, so one route serves all three. #6318 had pointed it at `/me/workspace`; #6368 retired that page for the launcher sheet and moved the home back to Актуальне. The rule above stands; only the destination moved, from a per-facet map (Student `/me/feed`, Teacher `/practitioner/profile`, Host `/calendar`). Bare `/admin` follows `FacetRoutes.Home` as well, rather than pinning a target of its own.
- **A gate looks at what its effect looks at (TRC-SHELL-FACET-GATE-001, ratified Zenbook+Tesseract 2026-07-15, #2762).** A person has several facets but wears exactly one at a time — the *active* facet (`ActiveFacetState`), which is a state, not a role claim (#2057). A surface deciding what to **show, offer, or enable** must ask the question its effect actually answers to, and the two questions are different: *"is this the facet I am wearing right now"* (`ActiveFacetRoles.IsActiveAsync`) versus *"do I hold this facet at all"* (`HoldsAsync`). Use the first for anything scoped to a facet's work (the «Створити заняття» day-menu, the Колаборації row, a Host's «Редагувати» key, the creator feed groups) — a Student-active teacher must not see a teacher's controls. Use the second **only** when the effect reaches the *person* regardless of facet: the `collaboration.invited` notification switch gates on membership, because the invitation e-mail arrives whatever hat is worn — gating the switch on the active facet would hide a control whose effect keeps running, which is the mirror defect (an action with no control) and the worse half. This is a **rule, not an exception list**: an exception list gets re-derived by hand and mis-derived (four surfaces derived it by hand, three wrongly — #2762). Do **not** read the raw claims in a Web surface; the `ActiveFacetGateGuardTests` architecture test fails the build for it. **Activating a facet MUST make it active** (#2777): granting the role without setting the active facet leaves the person a Student to the whole app, and the creator surfaces they just chose become unreachable — that missing door is where six of the twelve #1612 bugs had accumulated, out of reach of both a person and the screenshot harness.

## 2. The layout law (single, cross-cutting)
> **D13 (DEC-207) — one breakpoint scale: `<600` phone · `600–767` phone model (column ≤640, sheet 600px centred) · `≥768` list + detail · `≥1024` wide.** The centred-dialog threshold 640 → **600**; the settings wide threshold 880 → **768** (§5b rule 5). From 768 a sheet becomes a **panel on the right**, the list stays visible with the selected row highlighted, and the contextual dock keys become a glass action bar at the bottom of the panel (D13-A2). The wizard is three columns from 1024 (D13-A7).


- **Narrow → extra information expands compactly at the BOTTOM** (sheet / layer).
- **Wider → MASTER-DETAIL.** On large screens the content "floats": panels are separated by a **fading line + light**, not panel-boxes or drop-shadow; the dock sits below the window with a gap.
- **The feed gives one experience everywhere.** A feed is always **one mobile column wide (~375–400px)** — on mobile it is the full screen; on web it is a **fixed mobile-width column**, never stretched. The **non-feed pane is elastic** (`flex:1`); e.g. on the calendar surface the calendar is elastic and the day-feed is the fixed feed column.
- Decided by **CSS breakpoint / container query — never a C# `if(IsMobile)`**. One content tree; the same feed/detail component on both.
- The day-panel and the event detail never coexist with the calendar on narrow — exactly one drill-in surface is open at a time.

## 3. Navigation = movement TOWARD (TRC-FEED-PROJECTION-001 F2)

- Correct navigation is movement **toward a named destination** ("До списку клієнтів", "До розкладу") — **not** a "← Назад" back-arrow.
- Three distinct movements: (1) through **time** — prev/next week/month is the feed drum's window shift (scroll / range load), **not** navigation; (2) **inward** — list → detail; (3) **toward-parent** — a named TOWARD link.

## 4. Calendar = the planning desktop (TRC-CALENDAR-001)
> **D13 (DEC-207, owner 2026-10-12).** **From 768:** a view switch **Список · Тиждень · Місяць**, default **Тиждень** (changes DEC-188 B12). Week = an hour grid 07–22, the left edge of an event is the role (green — викладаю, grey — мій простір, outline — відвідую), a «now» line, the state in the top-right of the block. Month = up to 3 events per cell + «+N ще». **On a phone:** **Тиждень · Місяць** only — the week is the list, scrolled to today; the month is a compact grid (46px rows) with up to three role dots under the date, today a filled circle, past days muted, and the list of classes from the selected day under the grid. The «Роль» category is the filter (§1). The start screen is «Актуальне», not the calendar (§5).


The calendar is the "desktop with links": a month grid where each day cell carries **type-spines** (feed-type indicators). Drill-in is separate steps: **date → day-panel (that day's classes as feed rows + a role assist) → selecting a class opens its EventDetail** (Title · price · booking — component-canon §5/§6b, #2245), placed by the layout law (narrow = bottom-sheet, wide = master-detail). It is a projection of the feed, not a parallel calendar component. A student's calendar shows their tracked (followed) open slots as well as their bookings (#5943, owner ruling 2026-09-20) — a booked class is told from a tracked one by the «Заброньовано» label, and only real slots are admitted, never followed people (#2937).

> **D13 (DEC-203 N2, owner 2026-10-12) adds to the next paragraph; it does not change it.** The home landing stays «Актуальне»; at its top sits the block **«Потребує дії»** — one row is one action, with a tinted pill on the right — and under it the feed of classes of all roles. The block is the recipient's open `ActionItem`s from Notifications (DEC-203, D14-H7), ordered by deadline and, for an equal deadline, by the class time (D14-H9). The «Актуальне» dock key has **no counter**; only «Вхідні» has one (D14-H10).

> **D14 / D15 (DEC-208…DEC-217, owner 2026-10-12) — the daily cycle on top of the paragraph below.**
> - **«Актуальне»** (DEC-209): the title → «Потребує дії · N» (rows by DEC-208) → the feed of all roles by day. The role is a caption after the title («ви ведете» / the space's name / the teacher's short name), not a mark. Empty: one row «✓ Нічого не чекає на вас», the feed stays. A student with one role sees the same screen without «ви ведете». From 768 an action opens in the panel on the right. **«Відмітити» becomes visible only after the class ends** (`VisibleFrom = ExpectedEndAt`, D14-H11); a mark made earlier from the slot sheet removes it before it appears.
> - **«Вхідні»** (DEC-210): events by day; an action only while current, then an informational row; unread is a dot; «Позначити все прочитаним»; opens from the header icon / the rail.
> - **The space** (DEC-215, DEC-216): three tabs in a fixed order **«Оплати · Розклад · Абонементи»**, «Розклад» is the default; the summary at the top of each tab is a graphic; the space's «Потребує дії» («Нагадати», «Повернути», «Продовжити»). **«Учні» and «Магазин» are sections outside the tabs**, reached from the quick links in Меню → Мої простори («Оплати · Розклад · Абонементи · Учні · Магазин N»). «Учні» replaces the working list «Люди / Контакти» of a space (DEC-188 B9 and DEC-193 G3 in part); staff and access stay in Налаштування → Доступи.
> - **«Досягнення»** is personal: Меню → Моє → Навчання · Обране · Досягнення (DEC-216).

> **D16 (DEC-220…DEC-229, owner 2026-10-12) — premises, hoteling, first launch.**
> - **Entry:** the phone is the main door, the access key the second, Google and e-mail under «Інші способи» (DEC-223, refines D13-P6). «Вітання» has no header and no dock. The first «Актуальне» with no data shows «З чого почнемо?» with three paths — «Знайти заняття поруч» · «Стати викладачем» · «Додати своє приміщення»; the block disappears after the first booking or class. «Стати викладачем» is one sheet.
> - **Premises:** a five-step wizard (Ваше приміщення · Як вас знайти · Умови · Під час тривоги · Умови оренди), every term set at creation (DEC-224). The mode is «Оренда погодинно» (default) · «Свій розклад» · «Обидва». Online is a class format; an away class is an event without a space (DEC-220).
> - **Hoteling:** inside «Розклад» a switch «Заняття · Зали»; «Запити на оренду» as the space's «Потребує дії»; a teacher finds a hall from Меню → Викладання → «Знайти зал» (DEC-225). Rent is hourly, recorded, and paid to the hall directly (DEC-221).
> - **Quotas, not percentages:** without a subscription 1 hall for rent and 1 online class a week (D17, DEC-231 — it was 4 a month in DEC-222); Pro has no limit (DEC-221, DEC-231).

> **D17 (DEC-230…DEC-234, owner 2026-10-12) — online classes, quota by week, short sheets.**
> - **Online class** (DEC-232): the room is any link, the platform is recognised and shown («Google Meet ✓»), the student does not see the link. «Приєднатися» is an action of «Потребує дії» from 15 min before the start, for the host «Відкрити»; the sheet follows the short-sheet rule (component-canon §4e). The countdown «через N хв» appears only under the person's threshold (default 30 min, Профіль → Сповіщення, DEC-234).
> - **Joining through FlowOS** marks the student present as a self-attestation; the host overrides it with the switch (DEC-233). The host's screen during the class: «у кімнаті · записані · ще ні».
> - **Hybrid:** the student chooses «У залі · N місць» or «Онлайн» when booking; hall seats are counted separately, online has no seat limit; the choice can be changed until the start (DEC-233).
> - **Quota:** without Pro **1 online class a week** (the week of the start, in the owner's time zone), hybrid counts, offline is unlimited; the indicator «Ліміт» on the step «Де»; a taken week turns the dock key into «Активувати Pro» (DEC-231, replaces 4 a month of DEC-222).
> - **The student's feed has no payment marks**; an exception is written as text on the right (DEC-230, refines D14-G4).

> **D18 (DEC-235…DEC-237, owner 2026-10-12) — a rental in operation.**
> - **The request** is an action «Підтвердити оренду» in the host's «Потребує дії» (Актуальне and «Зали»), closed by confirmation, refusal or cancellation; a rent settlement never becomes an action (DEC-235).
> - **«День залу»:** a tap on the hall's strip in «Зали» — a strip of the week's days with free hours and rows by the hour (own schedule, rented, a request, free); host view only, a pending request is never shown publicly (DEC-235).
> - **«Оплати → Від учнів · Оренда»:** a switch inside the tab; on top «Чекає N ₴» and «Жовтень, отримано N ₴»; «Отримано» is the host's mark, in the block «Потребує дії» of this view only. Rows: «безкоштовно», «скасовано вчасно» (struck sum), «пізнє скасування» (terracotta, the sum stays).
> - **A teacher cancels a rental** from the rental row in «Актуальне» or the sheet after booking; the sheet shows the consequences first and, for a class inside, the choice «Скасувати заняття · Перенести онлайн» (one choice for all classes in the window; the default follows the weekly quota or Pro, DEC-236). A moved class keeps its bookings and the student may cancel outside the window; in the host's «Розклад» it shows «онлайн · не в залі».
> - **The charge** belongs to the rental window (DEC-237); «Вечір з» is set by the host, default 17:00.

> **D20 (DEC-245…DEC-248, owner 2026-10-12) — after the class.**
> - **«Як пройшло?»** is a sheet in «Потребує дії» («вчора 19:00 · Вечірня віньяса · як пройшло?» → «Відповісти») and replaces the page `/me/close`. One question at a time, what is known is not asked: presence only if not marked; «Чи вплинуло на довіру? Ні / Так» (default «Ні»); only after «Так» the roles table «Зміцнило · Послабило». The window is 48 h from the class's expected end, shown in the sub-title; the row «Простір» exists only when a host person was at the class (DEC-245).
> - **«Зараховано»** (W8-03): the plan step, the streak, the reward with «Використати» — only what changed. A step bound to a discipline (or a series) closes itself when the class is sealed and the student was present (DEC-246).
> - **«Навчання»** (Меню → Моє): plans (form: steps, levels or hours), the streak of weeks, rewards, badges; no «Досягнення» screen and no ranking (DEC-247).
> - **Owner rules «за що → що»** (W8-06): triggers — N attendances · a plan completed · a streak of N weeks; rewards — a free class · a discount · a badge; the owner is a studio or a teacher without a studio (DEC-248). Trust signals are never a trigger.

> **D19 (DEC-238…DEC-243, owner 2026-10-12) — the public page of a space.**
> - **`/s`** is the same base as `/p`: the photo over the whole screen, the eyebrow «Студія · Поділ, Київ», the name, the disciplines, the conditions line chosen by the host (up to 2 items), the main button and «В обране». The header carries only «Поділитися» — no search. Tiles in one row (Розклад · Абонементи · Умови · Зали · Викладачі) follow the operating mode; the sections open as sheets with the logo of the space in the sub-title (DEC-238, DEC-239).
> - **The schedule** shows every class of the premises, a renter's included, and hides a renter's class moved online. **«Викладачі»** lists teachers with a linked account and consent plus instructors the host marked «Показувати на сторінці» (name only).
> - **A guest books in one sheet:** the payment choice (the first class · single · a plan), «Ім’я» and «Телефон», the code by SMS; the consent line under the button is the only exception to K4 (DEC-240).
> - **A plan states what it covers** (Групові · Індивідуальні · Онлайн · Майстер-класи й події · Виїзні) in capitals under its name (DEC-241).
> - **«В обране» / «В обраному»** replaces «Стежити» everywhere; no public counter, no notification channel (DEC-242). **A session request** goes to a teacher; a student never sees other students' requests; demand reaches a host as an aggregate from 3; a recommendation is not on `/s` (DEC-243, INV-PRIV-003).

> **D21 (DEC-249…DEC-255, owner 2026-10-13) — the wizard and the leader.**
> - **The organiser** is the row «Організатор · <name> · <role> ›» with the sheet «Хто організовує» (особисто · мій простір · студії «за запитом»); a foreign studio gets a request and confirms («Надіслати студії»), the slot appears in its schedule only after the confirmation (DEC-249).
> - **Payment terms** of a class: «Передоплата / На місці» for «особисто»; «Перше заняття» — Безкоштовно · −50% · Повна · Своя N %; locked after the first booking with the row «Умови оплати зафіксовано · N записів» (DEC-250).
> - **Import** goes to drafts and stops at the row: «Рядок N з M», «Виправити / Пропустити», the group «Пропущено», «Створити N чернеток» (DEC-251). **Plan form:** «Кількість занять / Безліміт», 1–100 classes, 1–365 days, price > 0 (DEC-252). **«Додати в календар»** in the sheet «Записано»: Google link and `.ics`, never the room link (DEC-253).
> - **Instructors** are leaders without an account; the wizard row is «Веде»; they are never an organiser, a trust-signal party or a row of «Як пройшло?» (DEC-254). **Replacement of a leader:** a teacher is asked, an instructor is assigned; the booked are told and may cancel free outside the window; the actual and the original leader are both kept (DEC-255).

> **D23 (DEC-256…DEC-261, owner 2026-10-13) — settings.**
> - **The tree** keeps the order Акаунт → Учень → Викладач → Простір; «Простір» is: профіль і сторінка · дисципліни · заняття й політики · абонементи · ведучі · зали й оренда · магазин · оплата · інтеграції · сповіщення учням · доступи · тариф і рахунки, a short state on the right; the tariff is the owner's own (DEC-256). «Доступи» is an owner and administrators (DEC-257).
> - **«Ведучі»** splits into teachers and instructors; the sheet edits an instructor's name and phone, the flag «Показувати на сторінці», the invitation by SMS; «Прибрати з простору» is an archive after «Замінити на N заняттях» (DEC-258).
> - **The page of a space:** an accent of 6 colours + «Свій» with a server-checked contrast ≥ 4.5 (DEC-259). **Payment:** providers in groups «Онлайн» and «На місці», «приймаємо готівку», «Куди повертаємо»; **integrations:** calendar, iCal link controls, the space's channels, the alarm source (DEC-260). **Tariff** with weekly limits; **«Що нового»** by role with «N нових» (DEC-261).

> **D22 + D24 (DEC-262…DEC-267, owner 2026-10-13) — inbox, conversations, delivery.**
> - **«Вхідні»** have two tabs: «Повідомлення» (conversations) and «Події» (the history). A conversation is a message inside the service; a template is a draft of the text; the manual send by channel is gone. Who writes: a space or a teacher ↔ a student by an existing relation; student ↔ student — no; an instructor has no conversation. On behalf of a space the owner and the administrators write and the author is shown (DEC-262).
> - **Live updates:** a data-free signal, the component re-reads (DEC-263). **Web Push** is asked for after an action, the payload is the minimum (DEC-264). **Routing** by urgency — «Зараз» · «Термін» · «Інфо»; «Як пройшло?» is not pushed (DEC-265).
> - **Alarm:** a quiet banner in «Актуальне» with «Маршрут до укриття», no push, no sound (DEC-266). **«Профіль → Сповіщення»:** «Куди» and the quiet hours with what passes through them, by default nothing (DEC-267).

> **D25 (DEC-268…DEC-272, owner 2026-10-13) — the host sees.**
> - **The overview of a space** (the chip «Огляд»): a period, four numbers with a comparison — відвідування · заповненість · надійшло (with the rent, «учні N · оренда N») · нові учні; attendance by weeks as one row of bars; the fill of classes (DEC-268). **The overview of a teacher** covers every organiser and shows only the payments that come to them, «Де ви ведете» (DEC-269).
> - **Demand** is aggregates from 3 people without names; «Створити» opens the wizard (DEC-270). **The student card:** the header, «Написати», «Подзвонити» only with a disclosed phone, five rows, the note seen by the owner and the administrators, «Записати» (DEC-271). **The word «борг» is not used** (DEC-272).

> **D26 (DEC-273…DEC-275, owner 2026-10-13) — before the class.**
> - **The countdown strip** tops «Актуальне» under the personal threshold (60 minutes by default): minutes, title, time and hall, «Маршрут»; online — «Приєднатися» (before the join window «відкриється о HH:mm»). Any banner there has ✕ «Сховати» and does not return until the next event (DEC-273).
> - **The booked class sheet:** where, what to bring, «У календар · У Wallet»; after the window «Скасувати без повернення» — the cancellation is allowed, the payment is not returned, the seat goes to the queue; the window is the slot owner's (DEC-274). **Wallet** is a direction gated by #7232 (DEC-275).

> **D27 (DEC-276…DEC-280, owner 2026-10-13) — lists of people.**
> - **Lists are not merged between owners;** a booking follows the owner of the slot: a student of a rented slot is the renting teacher's («Мої учні»), the host sees only a number (DEC-276). The map W13-01 is the canon «who is in which list».
> - **«Учні» of a space:** the source tag «Звідки», segments by attendance (Нові · Ходять · Зникли, one constant of 30 days), import of clients, a merge of two clients (DEC-277). **«Мої учні» of a teacher:** a studio's student only as a name, a count and a tag; erasure is mandatory (DEC-278).
> - **«Доступи»** and a role policy close `/clients`, `/bookings`, `/orders`, `PeopleClient` (DEC-279). **From 1024:** a rail, a list, a right panel (DEC-280).

> **D28 (DEC-281…DEC-284, owner 2026-10-13) — consents and limits.**
> - **The guest form:** the switch «Обліковий запис FlowOS» (on by default; not offered on a practitioner's slot), the separate off-by-default consent «Новини простору», the line «Записуючись, ви погоджуєтесь з умовами FlowOS і політикою приватності», recorded with the versions of the platform's documents (DEC-281). **A lost last seat** → «Стати в чергу · ви N-а»; **the SMS code:** 3 attempts per purpose, a 60-second resend, «Записатися без облікового запису» without a code, the space sees «телефон не підтверджено» (DEC-282).
> - **«Мої викладачі»** (Меню → Моє) replaces the student's «Люди»: «Що бачить <ім'я>» per edge, «Прибрати з моїх викладачів» is irreversible (DEC-283). **The quota of halls** on step 5 with «Без оренди»; **the evening tariff** «від–до», by the rental step, weekends Saturday–Sunday (DEC-284).

> **D29 (DEC-285, DEC-286, owner 2026-10-13) — connection and empty states.**
> - **A thin band under the header** replaces the reconnect card: «Немає звʼязку. Перепідключаємось — дії поки недоступні» (after 1–2 s), «Немає інтернету…» only when `navigator.onLine === false`; no modal, no «Reload». A lost circuit reloads the page and restores the typed text from a component draft («Сторінку оновлено. Чернетку збережено»); a dirty screen reloads only when the draft is written. No offline data cache until its own DEC and ADR (DEC-285).
> - **An empty state** says how the list fills: a title, a line, 2–3 numbered ways, one action (`FlowEmptyState` gets `Title` and `Steps`); on pages and tabs, not in feed cells; a zero counter in a tab is not shown (DEC-286).

> **D30 (DEC-287, DEC-288, owner 2026-10-13) — shop and widget.**
> - **A shop order** shows its payment state — «оплачено · N ₴» only when Payments has a settlement, otherwise «оплата при видачі · N ₴»; «Видати» of a paid order is at once, of an unpaid one a sheet with «Отримати N ₴ і видати» (the settlement first, then the issue); cancel returns the goods; no receipt is promised (DEC-287).
> - **The booking widget:** the schedule by day with only free seats, the space accent (override `WidgetColour`), the form of `/s` without the account switch and with «Створити акаунт» after the booking, a code is mandatory, no queue (DEC-288).

> **D31 (DEC-289, owner 2026-10-13) — accessibility.**
> - **Tokens:** the light `take` is `#58733a` (text on it 4.92), the hover `--take-hi` is darker than the base `#4f6a33` (5.6); the avatar letters on the green are dark `#2a2620`; the secondary text is not lighter than `#6b6458`. Every `role="switch"` and every colour `role="radio"` has an accessible name. **A new screen passes axe A/AA = 0 in both themes before hand-over.** The CSS and `design-tokens.md` change together, in the implementation Task.

> **D32 (DEC-290…DEC-293, owner 2026-10-13) — doors, invitation, errors, legal.**
> - **One door:** the SMS code is the primary, «Отримати код у Telegram» the reserve, «Інші способи» a sheet (Telegram · Google · Facebook · E-mail); a new number asks only the name; sign-out has no page (DEC-290; DEC-122 items 1–2 superseded in part).
> - **`/invite/{token}`** is a screen with four reasons it may not work (DEC-291). **Errors:** what happened → what with your data → one action; 403 names who you are signed in as; 500 carries a code; «Посилання застаріло» is one screen; maintenance is a static edge page; the student's view of a suspended space is on `/s` (DEC-292). **Cookie:** two equal keys and «Налаштувати»; **a legal document** has a version, a date, «Що змінилося» and «Попередні» (DEC-293).

> **D33 (DEC-294…DEC-300, owner 2026-10-13) — e-mail and Telegram doors, links, PWA, icons.**
> - **Doors:** the Telegram wait with a timer; sign-in by e-mail and sign-up by e-mail are two requests of one door, sign-in never tells «no such e-mail» from «wrong password»; «Перевірте пошту» is one screen; the new password shows the Identity rules and keeps this device (DEC-294).
> - **Security:** ways to sign in with «not the last»; «Вийти на всіх інших» (security stamp); the list of devices is deferred (DEC-295). **Suspended space, the owner's view:** a display reason, viewing without writes, booked classes are never cancelled by the platform (DEC-296).
> - **A booking without an account** gets a personal link (no SMS of its own; one-time cancellation; the minimum data) (DEC-297). **Guest forms** of an instructor's event and a membership purchase (DEC-298).
> - **PWA and brand:** `offline.html` promises no cache and no Wallet; the install sheet after the first booking, 30 days of silence; the trisceleon icon stays — mark `#4f6a33`, monochrome, 16 px favicon, `manifest.id`; link cards rendered by page type; the wordmark of `og-default` is the settled `FlowWordmark` (DEC-299).
> - **Icons:** the line 1.1 px on screen at every size, an optional `State` modifier in the corner, 14 base+state pairs as a separate package, the menu on FlowIcon (Lucide and Solar removed), the aria-label on the button (DEC-300).

> **D34 (DEC-301…DEC-306, owner 2026-10-13) — the operator surface.**
> - **Frame:** one desktop frame (rail, tree of 6 groups and 16 items, list, panel) for the 18 routes `/platform/*`; the operator sees aggregates and masks, never the schedule, students, payments or correspondence of a space; the repair of accounts is the named exception; a reason for every changing action (DEC-301).
> - **Studios:** a list by state, a card with the reason and «Відновити», «+7 днів», «Написати власнику» (DEC-302). **Privacy requests** are steps with a term of 30 days; the account is erased and the history anonymised as «Видалений обліковий запис» (DEC-303).
> - **Documents:** `ChangeSummary`, an announcement 14 days ahead with a deferred activation, both locales to publish (DEC-304). **Delivery:** channels of the week, undelivered by recipient, repeat and discard, no message text (DEC-305). **Audit:** before → after, a reason, appended only, kept for 2 years; city and browser deferred (DEC-306).

> **D35 (DEC-307…DEC-309, owner 2026-10-13) — the landing.**
> - **First screen as `og-default`:** a large `FlowWordmark`, the slogan «Твої знання. Твої люди. Твоя Довіра.», the subtitle with «FlowOS не бере відсотка з ваших оплат», two actions and three role cards; the trisceleon is the app icon only; the welcome screen of the app carries the wordmark and the slogan (DEC-307).
> - **Roles:** «Як зараз → Як з FlowOS» per role; 18 tools; «Україна і Довіра». **Only the shipped is claimed:** the readiness of each tool from one source, «незабаром» for the alarm rule, the shop, the replacement of a leader and others; «поруч» and the map are not promised; online payment is «з Pro»; «дані не продаємо» only after the policy says it; no open-code claims (DEC-308).
> - **`/pricing`:** Учень · Без Pro · Pro, amounts from the tariff catalogue, no weekly limits written (DEC-309).

> **D36 (DEC-310…DEC-314, owner 2026-10-13) — the rest of the public pages.**
> - **`/s` and the sign-in on the desktop:** a two-column frame shared with `/p`; the tabs only of the built sections (Про простір · Розклад · Абонементи · Викладачі · Сторінки); the same one door (DEC-310).
> - **The catalog of teachers and spaces:** a switcher Усі · Викладачі · Простори, a card is the head of `/p` or `/s`, the new profile fields city and experience, the followers as an aggregate, one batch read of the nearest classes; the route stays `/practitioners` (DEC-311).
> - **`/bring-flowos`** is an owner's request with a role, a phone or Telegram (DEC-312). **The shop:** a storefront now, a public order after #5950 (DEC-313). **A content page** has a mandatory closing action (DEC-314).

> **D37 (DEC-315…DEC-323, owner 2026-10-13) — the remaining operator sections.**
> - **Common:** one frame, a reason and an audit entry for every action, no student data, masks for phones, cards and e-mails (DEC-315). **Metrics:** a table by city with a threshold of 3 spaces, «Як рахуємо», first numbers then trend (DEC-316).
> - **Teachers:** the states of DEC-139, a platform hide with a reason the teacher sees (DEC-317). **Users:** search by the last digits, one SMS after a merge (DEC-318). **Roles:** the grades of DEC-138 stay, «Юрист» is a right over any grade (DEC-319).
> - **Subscriptions:** one «відстрочка» of up to 7 days, no refund yet (DEC-320). **Integrations:** state without secrets, a platform flag «verified» for sign-in providers (DEC-321). **Feedback:** type, screen, `TraceId`, a reply by the message's channel, a hand-over to a space only by the person's tick (DEC-322). **Leads:** states, cities of 90 days, contact only for open leads (DEC-323).

> **D38 (DEC-324…DEC-328, owner 2026-10-13) — legal pages, my data, contacts, feedback.**
> - **Documents:** one template for `/terms`, `/privacy`, `/offer`, `/refund-policy` — «діє з», «Попередні», «Що змінилося», the table of contents; the announcement of the next version after #7558 and #7557; no PDF; «не продаємо» first in the policy (DEC-324).
> - **`/data-deletion`** stays anonymous for the Meta status; the request and the copy are an action of a signed-in person, confirmed the way they signed in; notes of a space stay without the name (DEC-325). **The status of a request** for the person with a cancellation before the spaces are notified (DEC-326).
> - **`/contacts`** — the space first, one source `PricingCatalogueOptions.Merchant` plus new fields (DEC-327). **`/feedback`** — a type, a reply channel by who is signed in, automatic context, a tick to hand over to a space only with a context (DEC-328).

> **D39 (DEC-329…DEC-330, owner 2026-10-13) — swipes.**
> - **A row swipe** is touch only below 768 px, has a mandatory «Дії» key, and is absent on public pages (rows); the row swipe **is not built** — the first place is the refund in the payments feed (where the provider supports it); pause and a reversible stock need a domain change; conversations, replacement and «Прибрати» wait for D24, the replacement and one command (DEC-329).
> - **Gestures outside rows:** the strip of days by swipe, a sheet pulled up to the full screen, the photos leafed; a row swipe starts only over a row, the ring ratchet (36 px) works outside it (DEC-330).

> **D40 (DEC-331…DEC-332, owner 2026-10-13) — analytics and tags.**
> - **GA / GTM only on the marketing routes** (`/`, `/pricing`, `/practitioners`, `/bring-flowos`, legal) after consent; the cookie banner is by route; `/embed/*` excluded; the app events (`view_storefront`, `begin_booking`, `complete_booking`, `workspace_tile_open`) leave the GTM layer (DEC-331).
> - **No personal data in the dataLayer;** Consent Mode v2 (built); one plan of events; no GA identifiers passed on, first-touch UTM attribution stays; the policy lists GA (DEC-332).

> **D41 (DEC-333…DEC-335, owner 2026-10-13) — states, focus, cursor, accessibility, motion.**
> - **States and focus:** six states of an element; one `--focus-ring` of the text colour; the first Tab is «До змісту»; the focus managed for sheets, the panel, pages, confirmations and forms (DEC-333).
> - **The rest:** live regions, the one-time-code field (with the exception of a code on another person's phone), target size, reduced motion, forced colours, system cursors only — **`not-allowed` out** (DEC-334).
> - **Motion:** three curves as tokens, ≤ 300 ms, no springs; a sheet follows the finger locally, closes past 30 % (DEC-335).

> **D42 (DEC-336…DEC-339, owner 2026-10-13) — letters and system messages.**
> - **Channels:** the inbox always, push for what cannot wait (one `Push` channel with a `tag`, after D22), Telegram as a mirror, **e-mail only the mandatory by default** (optional keys off, switchable), SMS only a code and a paid guest booking (DEC-336).
> - **The letter shell:** a table of details, one button, a footer with the reason and the requisites, a sender name «{Простір} через FlowOS»; «Це не я» after DEC-295 (DEC-337). **Telegram:** up to two inline buttons, a destructive one confirmed in the bot with a binding check (DEC-338). **Text:** what happened with the subject, no «Шановний», one reminder of non-payment, uk and en for every key (DEC-339).

> **D43 (DEC-340…DEC-343, owner 2026-10-13) — entry points.**
> - **«Поділитися й вбудувати»** in the page settings: the link, the QR and the A5 poster (a print page) on every plan, the button on a site is Pro; the QR is the library already in the solution (DEC-340).
> - **The mark of the entry point** is `utm_source` = `qr` · `button` · `widget` · `maps` · `tg` · `link` + `utm_medium=flowos`; the owner's own UTM wins; `AttributionInfo` is unchanged (DEC-341).
> - **The button** is the current loader mode with `hall` / `teacher` / `discipline` and a `variant`; the schedule by day is «незабаром»; #7606 then #7258 (DEC-342). **Maps:** the link with `utm_source=maps`, `LocalBusiness` on `/s`; **Viber** waits for #7230 (DEC-343).

> **D44 (DEC-344…DEC-347, owner 2026-10-13) — how the redesign reaches the code.**
> - **Sources and process:** one chain canvas → D-document → DEC → spec → canon / tokens → code; legacy removed only after a plan to rewrite the links; components first, a page rewritten in its own file and route (whole, or behind a default-off flag); **a route with an external link never changes** (DEC-344, DEC-346).
> - **Checks and order:** the design rules as ratchet guards; the order E0–E4 then P1–P5; feature pages in `docs/features/` (DEC-345, DEC-347).
> **D45 (DEC-348, owner 2026-10-13) — validation.** The submit key is always active; the error is under the field and bound to it; one dictionary key → (field, uk, en); `--field-error`; the plate of a general error on the warning token with the `TraceId`; the typed value is never erased.

**Home landing = «Актуальне» (#6368, owner ruling 2026-09-26; reverses #6318's workspace, which had superseded #2230's Стрічка).** Every facet lands on **«Актуальне»** (`/me/feed`) after sign-in, after a facet switch (§1, #4794) and after Host activation (registration-as-host, the onboarding wizard). Актуальне is role-scoped to the active facet, and every other destination is one tap away in the launcher sheet the dock's «Меню» raises. «Актуальне» is itself a dock key again (#6944), so it is one tap from anywhere, not a tile in that sheet. The calendar stays the *planning* surface reached from the dock. The login redirect, the `returnUrl` fallback, an existing account's Telegram sign-in, a new Telegram registration without an intent (DEC-159 retired the secure-your-account step) and the `/` route all resolve to `/me/feed`; an explicit, validated `returnUrl` still wins. #6318 is kept in the history because the workspace it landed on no longer exists as a page: the launcher is a sheet, not a place to land.

## 5. Onboarding gate (TRC-IA-NAV-001 · TRC-ONBOARDING-001)

**There are TWO hard gates now, and the onboarding one is the SECOND (#5137).** DEC-116 made the phone
the account **identifier**, confirmed by a Telegram binding alone, so an account whose phone is
unconfirmed is held first — on **«Безпека»**, where the binding control lives — by this same §5
mechanism: forced category, every other category `Locked`, nav-dock locked. Only once it holds a valid
identifier does the disciplines gate below become the thing standing in the way. The order is not a
preference: the phone is what the account IS, disciplines are what it prefers, and an account with no
valid key must not be doing anything else.

Three things about the key gate that the disciplines gate does not need, and that a reader would
otherwise get wrong:

- **Which category satisfies it is now DECLARED, not assumed.** `ShellGateState.HardGateCategory`
  carries it; `disciplines` remains the fallback because that gate predates the field and says nothing.
  A surface reading only `HardGateActive` sends someone held for an unconfirmed phone to «Дисципліни»,
  where nothing they can do releases them.
- **It is active ONLY where a platform bot is configured.** With none, the binding control renders
  nothing, so gating anyway would lock the dock, lock every category and draw no way out — an
  unsatisfiable trap. Requiring what cannot be done is not strictness.
- **Holding and releasing use different instruments, deliberately.** A claim answers "hold?"; only a
  real read of the database answers "release?" — the confirmation arrives on a Telegram webhook, a
  different request that cannot re-issue this person's cookie, so a gate that trusted the claim to
  release would hold someone who had already satisfied it. See
  [`pages/me/settings/spec.md`](pages/me/settings/spec.md).

**A hard gate is not a redirect** (learned in review of #5137): a redirect fires once, and ordinary
in-app navigation walks straight out of it — the header wordmark alone was an escape. The gate
re-asserts on every navigation AND withholds the page body, which is what
`PractitionerGateLayout`/`AdminDisciplineGateLayout` have always done with `@if (_allowed)`.

**EVERY hard gate owes the person an explanation, and it is not a footnote (#5153).** The disciplines
gate has always shown an inline guide banner while it holds — that banner is a property of HOLDING
SOMEONE, not a feature of that one category, and this section previously read as though it belonged to
disciplines alone. The key gate shipped without one and the defect was immediate: the owner's first
live look reported «не совсем понятно что требуется ввести номер телефона для разблокировки». Every
category was dimmed, the dock was locked, and the only thing on screen about it was a 13px muted line
saying «Номер не додано» — a statement of FACT where a statement of REQUIREMENT was owed.

So, for any gate that holds:

- It says **why the person is here**, that the rest is locked, and that the two are the same fact —
  not one of the three.
- It says **what releases it**, in the imperative.
- It is styled as the **most** prominent thing on that surface while it holds, not the least. A note
  that was correct as a footnote about the row above it does not become an instruction by being given
  a second job; it stays a footnote and the gate stays unexplained.
- **A screenshot cannot verify any of this.** It answers "did it render", which is a different question
  from "does the person know what is wanted" — the #5137 review had screenshots at both widths and both
  themes, and the gap survived all of them.

Onboarding is **not a separate wizard flow**. The "wizard" is just **filling the fields mandatory to activate a role**, done **on the settings surface** (the category-drum + contextual-dock surface — component-canon §4a). Canonical render: `pages/onboarding/mockup.html`; enforced in code by `DisciplinePicker` + `PractitionerGateLayout` / `AdminDisciplineGateLayout`.

- **First-run (hard gate).** After registration the user has an account and lands in **settings** with the **«Дисципліни»** category active. Until disciplines are **saved**, every other category **and the nav-dock are locked** (shown, not hidden — lock glyph in the drum, dimmed dock). Saving activates access and **the feed forms by the chosen disciplines**.
  - **A Teacher or Host is exempt (#2687).** This gate exists for a blank person who has never told the app anything — it must not fire for someone who already has (a Teacher's real teaching disciplines live on `PractitionerProfile`, a Host's studio on `HostFacetActivation`, both proven by the role claim assigned at facet activation). Those are a different aggregate from the *student-side discovery preferences* this gate actually checks (`StudentProfile.DisciplinePreferences`) — nothing in facet activation populates the latter, so an already-onboarded teacher/host landed on `/me/feed` (the post-login home for every role) and was redirected straight into this gate, nav-dock locked, unable to reach anything by normal navigation.
- **Role activation (soft gate).** To become a teacher / host, the user opens the **«Роль і студії»** category, fills that role's mandatory fields + disciplines, and saves to activate the role. The user already has base access, so other categories stay reachable; only the new role is gated. Same story for both teacher and host.
- **Field placement.** Disciplines are the activation gate. A teacher's **name lives in the «Профіль» tab** and **experience on the teacher profile page** — *not* in the gate. A host's **studio name + address** are host-activation fields. The detail shows only controls; the "why" lives behind the **Guide** key (component-canon §4a).
- **Save / Guide / Close** are the contextual dock keys **while the hard gate holds** (Зберегти is the lit key; Закрити disabled) — the gate's own dock, not a permanent feature of the settings surface (component-canon §4a).
- **Outside the hard gate, the disciplines category is an ordinary settings row (#5611)** — no dock, no page-level Save button, autosave-on-toggle with the §5a quiet-confirmation affordance (#2943), identical to every other settings category. The gate's own Save/Guide/Close dock exists **only** while the hard gate holds; once disciplines are saved and the person revisits the category later, it behaves like Студія/Особисті дані/every other row-based tab. Three surfaces once disagreed on this precisely because nothing said it explicitly: `AdminDisciplinesSettingsBody` kept its dock wired even after the gate cleared, and both `Practitioner/SettingsPage` and `Student/SettingsPage` rendered a permanent manual «Зберегти» button that also navigated away on every save, gate or no gate.

## 5a. Profile (the account menu) vs Account (settings)
> **D13 (DEC-203).** «Профіль» is a **dock key** and a screen: avatar, name, «Мій публічний профіль →» (the teacher's `/p/<slug>`), appearance (theme, language), notifications, security, «Вийти». The entity is in the URL, not the role: a host reaches the studio's public page from **Меню → Мої простори** («Публічна сторінка простору»), not through a facet in `/profile` (restates DEC-186 I2). «Вигляд» is removed from «Налаштування» (D13-N6).


The **Account** (settings, via the account menu — §1) is private — email, security, preferences; one per human. The **Profile** (the launcher sheet's Профіль tile — #7053; it left the dock in #6944) is a **role projection by viewing angle**: the same person rendered differently depending on who is looking (own profile = edit surface; peer's profile = social surface; anonymous public = Content Hub hosted page, §6). One human has several role-profiles (Practitioner, Host). Built with the canon's restraint — **no full-width buttons, no obvious section labels, no button row** (identity + a role-scoped event list, not an action surface):

- **One page, two modes by viewing angle:** own profile = **editable**; another **in-system** user's = **read-only**. One component gated by who is looking — not separate pages per role/route. (The **anonymous public** web page is the **Content-Hub hosted page** a teacher/host authors — §6 — a *separate* surface, **not** a profile mode.)
- **Hero:** frosted avatar over a **nebula aura** (uneven discipline-colour clouds), name, role, disciplines, location, **practice time + classes conducted** (a **student** shows classes **attended** instead). **Довіра (trust) is never shown publicly or numerically; there are no reviews.**
- **Gallery:** a horizontal feed-drum (same perspective behaviour as Стрічка — see component-canon §6a). **Practitioner & host only — a student consumes events and carries no gallery.** **Own-mode editing (shipped, #2324) is the «Галерея» category inside Profile's own §4a edit-form drum** (`docs/ui/components/Profile/spec.md`'s drum — `Галерея` is live at `/practitioner/profile/edit`; `Фото`/`Основне`/`Дисципліни` remain unbuilt) — reached via an edit-entry link on Profile's own-mode gallery section, **not** a navigated-to top-level route. `/practitioner/media-library`'s upload/remove/cap logic is now that category's implementation (`ProfileGalleryEditBody`); the standalone route retired as a deep-link fallback (it stays a Profile concern, not Settings, because the gallery *is* shown on the hero — just not editable from a peer's viewing angle).
- **NO button row (ratified, smith 2026-07-07 — supersedes the "Grouped actions (FlowPlate → menu)" direction this replaces).** The previously-documented `Заняття · Студії · Поділитись` / `Події · Місце · Викладачі · Поділитись` / `Заняття · Викладачі · Поділитись` FlowPlate action groups are retired. (The old `actplate` illustration lived in the since-removed `brand-assets` folder — see the note at the top of this file — and was not reconciled before removal.)
- **Role content below the hero — reuses the feed row law (component-canon §6) with a context-shifting focus per role, never a generic "events" list:**
  - **Student:** «Останні заняття» — the student's own last **completed** events, rendered as feed rows with **teacher-focus** (the person who taught it is the row's name/avatar, matching the everyday feed's person-focus) — element-tinted avatar, `✓ відвідано` + date. No gallery, no about block (a student has neither).
  - **Practitioner (teacher):** a small **«про себе»** block, then the **gallery**, then «Де викладає» — events they taught, rendered with **studio-name focus** (the studio is the row's name/avatar — a studio-icon avatar, `discipline · city` as the eyebrow) instead of the everyday feed's person-focus. The focus shifts because on a *teacher's own* profile the interesting subject of each row is *where*, not *who taught it* (that's them).
  - **Host:** about, then a **spaces block** (space chips: name · capacity · welcomed disciplines — the places this human is responsible for, §6c B; replacing the old menu-nested «Місце» item), then the gallery, then «Заняття в студії» — events at their studio, rendered with **teacher-focus** (the teaching person is the row's name/avatar, `простір · discipline` as the eyebrow) — the studio *is* the page, so the interesting subject of each row is *who* taught it.
- From a teacher/host profile you reach **events with them** via these role-content lists (not a separate action menu); teacher ↔ studio cross-navigation is the public discovery graph (§6 *Content Hub: hosted pages*).
- **The Account screen** (reached via the account menu's **Налаштування** item): the account header is the **human** — **neutral avatar (no aura)** + email. **Ratified design (smith, 2026-07-07, #2132) — supersedes the "navigation-toward rows" direction this replaces.** Settings groups are a **RING** — the same law as the feed ring (component-canon §6a: flush symmetric padding under the header, side-fade, full-width on desktop) — not a flat navigation-toward list. The active group's content is **line-rows** below the ring (title · subtitle · inline action), tone separation, no full-width buttons, **no Save/Guide/Close dock** (removed — each row saves itself inline). **Master-detail on web** (`FlowMasterDetail`, component-canon §6b): group list | detail pane below. **The ring is suppressed on wide (≥880px) — the master list is the only navigation (§5b rule 5, owner 2026-10-06, reversing this clause's earlier «full-width ring above»):** on wide the ring and the master list are the same category nav drawn twice. Below 880px the ring is the nav and there is no master list. The whole settings layout discipline — this plus no-repeated-label, no help-caption, in-row trailing control, one-commit-per-row — is **§5b**. **Контент-хаб is removed from settings** — it's a content destination (its own feed-pattern page), not a setting.
  - **Вигляд returns to settings (ratified smith 2026-07-13, #2609 — reverses #2132's "moves out of settings entirely, into the header" for this one category only).** #2132's own reasoning — a duplicate control surface is worse than one — still holds; what changed is *which* surface is canonical. The header is being reduced to bell + one account-menu trigger (§1), so a header quick-toggle for theme/language would itself now be the second surface #2132 warned against. Вигляд (theme · language) is a settings category again, identical in shape to every other row-based category (line-rows, inline-saving, no dock) — **not** resurrecting the old top-bar toggle anywhere. Sign-out (Вийти) does **not** return to settings — it moves to the account menu (§1), matching where the reference pattern this issue named puts it.
  - **One unified tree, not three per-role rings (epic #6941, owner 2026-10-04 — spec `docs/ui/pages/settings/spec.md`, closes the #1890 route-unification tracker).** The three independent rings (`/me/settings`, `/practitioner/settings`, `/admin/settings`) are superseded by **one `/settings` route** with four owner-boundary sections rendered by the same `SettingsShell`: **Акаунт** (Профіль · Безпека · Сповіщення · Вигляд) · **Учень** (Дисципліни · Оплата) · **Викладач** (Дисципліни · Заняття · Плани навчання · Сторінки · Google Календар · Публічний фід · Біллінг) · **Простір: {name}** (Профіль простору · Дисципліни · Приміщення · Викладачі · Заняття · Абонементи · Магазин · Сторінки студії · Telegram · Messenger · Інтеграції · Біллінг · Сповіщення студії — «Викладачі» here is the facilitators category, told apart from the «Викладач» section by its «Простір» nesting, #7052). The ratified law is unchanged (ring of inline-saving line-rows, master-detail on web, no dock). What the reorganization changes: the five cross-ring duplicates (security, personalInfo, appearance, privacy, notifications) collapse into **Акаунт**; **Особисті дані → Профіль**, which also absorbs `/practitioner/profile/edit` main+social (#6958) and gains photo/location; **Приватність** becomes an accordion section inside **Безпека** (#6952); **Біллінг** = підписка + платежі in one category; **«Практика» is removed** (#6946; the calculation stays, #6947); **«Довіра» leaves settings for a private feed cell** (#6948); catalogs (plans, membership «Види», pages, shop) move in per §6's catalog principle; the vocabulary becomes Простір/Приміщення/Викладач (#6943, as superseded by owner 2026-10-06/#7052 — #6943's Кімната/Ведучий are now Приміщення/Викладач; the settings spec's Vocabulary registry is authoritative). The old routes and every `?active=` deep-link redirect into `/settings?active=<id>` (sitemap). The old per-role ring enumeration is retired by this reorganization; the per-section category list is owned by the `/settings` spec.

  **«Особисті дані» is new (#5323)** — display name and the student-only social-media link, both
  instant-apply line-rows (`PersonalInfoSettingsBody`). Split out of «Безпека» on the owner's own line:
  authenticators/password/sessions stay in Безпека; identity metadata that only ever sat there by
  proximity to the phone row moves here.
  - **Платіжна система** (receiving client payments — acquiring · виплати) and **Підписка** (platform billing — the studio's FlowOS subscription) are **two separate tabs** — platform billing stays separate from client payments (AGENTS.md).

## 5b. Settings layout law (#7050, epic #6941, owner 2026-10-06)

§5a fixes the settings surface's **structure** — a ring of inline-saving line-rows, master-detail on web. This section fixes its **discipline**: five cross-cutting rules the owner gave on reviewing the whole settings tree (2026-10-06), each the fix for something seen on a real category. They bind every `*SettingsBody` and `SettingsShell`; they do **not** reach the hard-gate surface (§5), which keeps its own dock and banner while it holds. Each rule carries a positive and a negative example because every one was broken by a row that looked right.

- **Rule 1 — no repeated label.** A category heading, a field's label, and its placeholder are three different jobs; a row that spends the same word on all three has said nothing twice. The heading names the group, the label names the field's role in it, the placeholder shows the shape of a valid value.
  - ✓ section «Пароль» → field «Новий пароль» → placeholder «принаймні 8 символів».
  - ✗ section «Пароль» → field «Пароль» → placeholder «Пароль».
  A label that only restates its heading is dropped; a placeholder that only restates its label is dropped (§2 — a floating-label line-field needs no echo placeholder).

- **Rule 2 — no optional help comment under a field; the only exception is a gate banner (§5).** A settings row's control *is* its explanation — a switch, a value, a «Змінити» key, read against the row's title. A sentence under it that restates what the control plainly does is the tautology component-canon §4b's #6271 ladder already deletes at rung 1.
  - ✓ «Тихі години» → a time control, no caption.
  - ✗ «Тихі години» → a time control + «Оберіть години, коли сповіщення не надходитимуть».
  This **narrows §4b for settings rows**: §4b tier-1's mandatory inline hint is for an *action/assist* row whose next-move is not self-evident from icon+title (a feed «Запропонувати приміщення»); a settings line-row's trailing control carries the meaning, so a Detail line earns its place only when *choosing* the row needs it (§4b rung 4 — an audience scope, a consent, a filter that explains an empty body), never to narrate a self-evident control. The **one** prominent prose a settings surface may carry is the **hard-gate banner** (§5), which is not help about a control but the explanation the held surface owes the person («the most prominent thing on that surface while it holds»). A banner is not a per-row caption; banning the second does not license the first anywhere but the gate.

- **Rule 3 — the control is not full-width, and its action stays on the row.** A settings row is `label · value · trailing control` on one line — never a control stretched edge-to-edge, never an action dropped to a full-width button below the label.
  - ✓ «Копія даних» → «Завантажити» at the row's trailing edge (`AssistRow.Trailing`, component-canon §6 — the inline control **replaces** the chevron and the row saves/acts itself).
  - ✗ «Копія даних» → a full-width «Завантажити» button spanning the row beneath the label.
  This is §2 (no full-width input), component-canon §3 (no fill; and a settings row has no page-level primary at all) and §4a's dock law (never a full-width button) applied to the row: the trailing edge is where a settings row's one affordance lives, exactly as `AssistRow.Trailing` already specifies. A control that genuinely needs more than a line (a discipline picker's panel) opens from a trailing trigger; it does not become a full-width field.

- **Rule 4 — one inline commit per row; grouped atomic fields share it; never a second «Зберегти».** Each row saves itself (§5a — the surface carries no dock), so the commit is the row's own: a switch commits on toggle, a value commits on blur with the §5a quiet-confirmation (#2943), a «Змінити» opens an inline step whose own confirm commits. Fields meaningful only together — a street + city + timezone address, a from/to window — are **one atomic group with one commit**, not one commit per sub-field.
  - ✓ «Локація» → вулиця · місто · часовий пояс edited inline, one «Зберегти» for the group (or one autosave on the group).
  - ✗ each address sub-field with its own «Зберегти», **or** a page-level «Зберегти» duplicating the rows' inline commits.
  A page-level Save on a settings surface is the #5611 defect (a permanent manual «Зберегти» that also navigated away on every save). It exists **only** while a hard/soft gate holds the surface open, as the gate's own dock, and disappears the moment the gate clears (component-canon §4a, #5611). Outside the gate there is no Save button — only the row's own commit.

- **Rule 5 — on wide (≥880px) the ring is suppressed; the master list is the only navigation.** On narrow the settings surface reuses the feed ring's look (component-canon §6a); on wide it is a master-detail (`FlowMasterDetail`, component-canon §6b) — a left master list grouped under the four `.ss-section` headings, the active body on the right. On wide the **ring and the master list are the same navigation drawn twice**, so the ring is dropped and the master list alone carries it.
  - **D13 (DEC-207): the threshold is 768px, not 880** — from 768 settings are list + detail. «Налаштування» has no subtitle: groups of rows (label · hint · chevron) start at once (D13-S1, DEC-205).
  - ✓ ≥880px: the four `.ss-section` groups in the left panel **are** the nav; no ring above them.
  - ✗ ≥880px: a full-width ring above the master list (two controls selecting one category).
  **This reverses, for the settings surface only, §5a's «full-width ring above, group list | detail pane below»** (owner 2026-10-06) — §5a is amended to match. It is **not** a change to the Стрічка feed ring: component-canon §6a/§6b keep the feed's ring full-width above its master-detail, because a feed's master-detail is a row **drill-in** (the ring still selects the lens that fills the master list), whereas the settings master list already **is** the category nav, so a ring over it is the only duplication. Below 880px the ring is the nav and there is no master list — the narrow surface is unchanged.

`flowos canon /settings` resolves to this section via the settings spec's §5b reference. The implementation aligning `SettingsShell` with rule 5 and the per-category bodies with rules 1–4 lands with the epic's section children, which this task gates (T-E/T-F/T-I/T-L).

## 6. Feed = projection; modules are providers (TRC-FEED-PROJECTION-001 F1)

The **feed + calendar is the universal operational surface**. Domain modules (CRM, Bookings, Payments, Memberships, Notifications) are **projection providers** into the feed — **not** standalone table screens. Everything is an event (something in time); a feed-item is a projection of that event into a specific feed (a CQRS read-model row), carrying its **next move** (assist / forward-navigation). The item surfaces **when relevant** (deferred): a client who hasn't shown up raises a "давно не був" item; an expiring membership raises a "продовжити" item. CRM stops being a place you go to and becomes a stream that suggests.

**The triad as an OS:** **Стрічка** = **the home landing** (post-sign-in) and quick access to what's *actual* — **flow-feed groups** (a flow-feed = a subscription to role-related events; the page is a horizontal **ring** of feeds with one active, the rest displaced, default **«Актуальне» (week ±)**; an **empty feed offers a relevant action**; see component-canon §6a). **Календар** = the *desktop* — higher-level planning over a longer span: a date carries feed **indicators**, and selecting it surfaces that date's available **flows** (actions). **Профіль** = how *colleagues* see you (§5a). Other feeds (Оплати, Учні, Бронювання, CRM-нагадування) are **separate subscriptions**, not rows mixed into one list.

### route → flow collapse

| Survives as a route | Becomes a feed/calendar projection |
|---|---|
| Shell home (`Актуальне`, `/me/feed`) · `Календар` · `Профіль` · settings (gear, tabs) · onboarding (role page) | Bookings · Attendance · CRM clients · Payments · Memberships · Notifications · new-students — surface as typed feeds in the calendar/Стрічка, drilled via day→day-feed→event detail, with next-move actions |
| **Forms** — create/edit surfaces (`/admin/*/new`, `/admin/*/edit`, `/admin/payments/checkout`, the content block editor) | — a form is not a list; it has nothing to project (component-canon §4a) |
| **Settings** (`/admin/settings*`) | — inline-saving line-rows in a ring; nothing to submit, nothing to project (§5a) |
| Public: `/p/{slug}`, `/s/{slug}/classes`, `/s/{slug}/book`, `/s/{slug}/buy`, `/pages/…` · Auth · Errors | — |
| ~~**`/admin/*` stays**~~ **RETIRED (#2473, smith 2026-07-11)** | **Every `/admin/*` management LIST becomes a feed cell** — see below |

**The split is by ARCHETYPE, not by audience (#2473, supersedes the user-facing-vs-admin split this section used to draw).** The old rule — *"user-facing → the feed; admin/operational management → dedicated route screens"* — licensed a second design language for anyone doing operational work: a toolbar with a «Load» button, a bespoke row, a per-row action button. **One design, one experience** (smith): a list is a list, whoever is looking at it.

| Surface kind | Archetype | Law |
|---|---|---|
| **List / management** (13 admin routes, below) | **feed cell** — a role-scoped cell in the Стрічка ring: the `.fd` drum of `FlowCard` rows, tap-to-open a detail sheet, the per-item next-move as a **dock action** (§6a, component-canon §6/§6b). The route survives as a **redirect**, exactly as `/practitioner/{spaces,payments,trust,calendar}` already do. | this section |
| **Create / edit form** | **form** — flat line-fields + action dock. Unchanged. | component-canon §4a |
| **Settings** | **settings** — ring of inline-saving line-rows, no dock. Unchanged. | §5a |
| **Anything a feed would misrepresent** | stays as it is. "Everything is a feed" is a claim about **lists**, not about every route — a surface it would be *inadequate* to project (smith) is not forced into the ring to satisfy a slogan. | its own spec, with the reason stated |

**The 13 list routes** (route inventory of `Components/Pages/Admin`, 31 routes total): `/admin/bookings` · `/admin/bookings/waitlist` · `/admin/attendance` · `/admin/crm` · `/admin/memberships` · `/admin/payments` · `/admin/practitioners` · `/admin/schedule` · `/admin/shop/products` · `/admin/shop/orders` · `/admin/content` · `/admin/notifications` · `/admin/gamification`. Each folds in **its own PR** — every surface carries real per-item behaviour (accept · cancel · refund · publish · mark-present) that needs a considered mapping onto tap-row-then-dock-action, never a mechanical find-replace. This is the discipline #2416 used to fold «Учні» · «Простори» · «Оплати», and for the same reason. **Amended by rule C (#6941):** three of these are OFFERING catalogues, not occurrence lists, and move to the **settings tree** instead of the feed ring — `/admin/shop/products` → «Магазин», the plan-catalogue half of `/admin/memberships` → «Абонементи» (the issued-membership half stays a feed cell), and `/admin/content` → «Сторінки студії». They redirect to `/settings?active=…`, not to a feed cell. The occurrence routes above (`/admin/shop/orders`, bookings, attendance, CRM, payments, notifications) are unaffected.

**`/admin/attendance`'s exception is a superseded write model** (its own spec's reasoning); **`/admin/analytics`'s (proposed, #4628/#4688) is a different reason for the same escape hatch** — a `Dashboard` archetype: aggregate counts over a time window (registrations, bookings, cancellations, payment funnel per provider, notifications sent, read from #4148's rollup tables), with no individual row to tap into and act on. A feed row is one item with one next-move; a count is neither, so projecting it into a `FlowCard` would invent a fake next-move rather than simplify anything. It still obeys the two laws that generalise past "list vs. not-a-list": component-canon §3 (lines and tone — flat tonal-hairline groups of line-rows, never stat-tile cards) and this section's own *Volume* law (a bound window, never an unbounded read). See `docs/ui/pages/admin/analytics/spec.md` for the full reasoning.

**Retiring this exception retires its vocabulary too.** `FlowAdminList` (5 consumer pages) and `FlowDataGrid` (7) exist only to render admin lists; when the last consumer folds, they are dead code and must be removed, not left as zombie primitives for someone to "reuse" (see #2469).

#### Bulk actions — a selection mode on the drum, not a screen (#2473, smith)

The old rule named bulk operations as the reason admin screens must exist. They are **not** a reason to leave the ring: bulk lives **inside the feed**, behind a **selection-mode toggle**.

- The cell offers a **toggle** into selection mode (off by default — the drum's normal law is one item, one next-move).
- In selection mode a row **toggles** rather than opens, and the **dock morphs to act on the SET** — the same mechanism the dock already uses for item-open (`ShellDockState`), applied to a selection instead of a single item. No new surface, no modal, no per-row checkbox column bolted onto a card.
- Leaving selection mode restores the drum's ordinary behaviour; an empty selection is not a state that needs its own dock.

**A cell without a real bulk operation does not get the toggle.** The toggle exists to serve an operation that is genuinely set-shaped (cancel 30 bookings, mark 20 present) — not as decoration on every list.

#### Volume — bound the window, don't scale the filter (#2473, smith)

The feed's search is a **client-side filter over a loaded window** (`FeedPage.Visible`). That is honest for a practitioner's dozen rows and dishonest for thousands of CRM clients or payments. The answer is **not** to bolt a server-side query language onto the feed; it is to **bound the data**:

- A cell declares its **window** — the range of time it loads (Актуальне is «running now → now + 7d», nearest-first, since #6833 — the past half was removed by owner ruling 2026-10-02, with one row per repeated tracked series; other cells already declare 90-day forward windows).
- For a high-volume cell the window is **narrowed by the user through a date range** (calendar-driven; a small range at a time), and search filters *within* it. **An admin list is not an unbounded table you search — it is a window over time you narrow.** That is what a feed already is; the fold makes the admin lists honest about it rather than pretending an unbounded table was ever viable.
- A cell whose items are **not time-shaped** (a product catalogue, a practitioner roster, a curriculum) declares that, and states what bounds it instead — that is a per-cell design question its own spec must answer, not a gap to leave silent. A **document with a lifecycle** (a page, a learning path) is the STATUS-axis variant of this: it carries no instant to place it on a clock, but Draft/Published/Archived still orders it exactly as a payment's own status does (`docs/ui/pages/admin/content/spec.md`'s precedent, extended by `docs/ui/components/LearningPathDetail/spec.md` — #5241). A step **inside** such a document (`PathStep`) carrying no timestamp of its own is not a gap either: it is one more item this rule already covers, one level down.

#### Ring composition — explicitly deferred (#2473, smith)

Thirteen more cells is a real crowding problem, and it is **not a gate**. Fold all thirteen, live with the ring, then optimize **with evidence**. Do not re-open this as a blocker before the folds; do not pre-solve it with speculative grouping.

**The evidence arrived (#6263, owner 2026-09-25):** client feedback — Host and Teacher each resolved 19 cells. The cells had been created one per retired `/admin/*` screen, so a screen's sub-views became sibling cells, and facet membership was read as *"who might have the data"*. Two rules now govern what the ring may hold:

- **A — one cell per JOB of the facet.** A facet shows a cell only if that work is the facet's job, not merely because it could read the data. A Host provides space; it does not teach (so learning plans are a Teacher cell, not a Host one).
- **B — a sub-view is a FILTER inside its parent cell, never a sibling cell.** A status axis of the same subject (bookings vs. waitlist, issued memberships vs. their lifecycle, classes vs. drafts) lives on the parent's plate as a sub-view axis — component-canon §6a-subview. A retired cell id keeps working as `?group=<parent>&view=<sub-view>`. *(Narrowed by rule C: an OFFERING catalogue is not a sub-view of its occurrences — it leaves the ring entirely.)*
- **C — a catalogue of what a role OFFERS lives in SETTINGS, not the ring; an occurrence stays a feed cell (owner 2026-10-04, epic #6941).** The split that matters is **offering vs. occurrence**, not list-vs-not-a-list. A *catalogue* — the kinds of membership a space sells («Види»), its learning plans, its content pages, its product shop — is authored configuration and belongs in the **settings tree** (`docs/ui/pages/settings/spec.md`: the «Викладач»/«Простір» sections), not a feed cell. An *occurrence* — a booking, an enrollment, an issued membership, an order, a payment — is time-shaped and stays a feed cell. This is **one decision, not four exceptions**: it reverses the catalogue half of rule A/B's #2473 fold (membership plans → «Абонементи», products → «Магазин», learning-plan catalogue → «Плани навчання»), **#6267** («Види» sub-view of «Абонементи» — M1′), and **#2510** («Контент» cell → «Сторінки»). #2473 is **not** reversed for the occurrence lists (bookings · waitlist · attendance · CRM · enrollments · issued memberships · orders · payments · notifications), which remain feed cells; the editor forms and the public render routes are unchanged. A retired catalogue cell id resolves to a **`/settings?active=<id>` redirect** (not a sibling cell), kept as a permanent alias (`FeedGroupPolicy.ResolveAlias`). The dock/home half of the same owner session (Актуальне · Меню · Календар; Профіль + Налаштування in the account menu, reversing #6368) is specified in §1 (navdock task #6944).

The **launcher grid is not the ring** (#6264, owner sketch 2026-09-25 — «без груп и линий»; a sheet since #6368): it takes explicit rows read top-down, work first and the consumer lenses (Актуальне · Обране · Сторінки) last, with no section headers or hairlines — `docs/ui/pages/workspace/spec.md` → *Rows*. The ring keeps its fan-out and its sections.

#### A narrowing names itself (#2500, #2724, #6382 — owner 2026-09-27)

**A list narrowed below what its cell holds says so, on screen, in words, and offers the way back.** Narrowings include a declared filter (the student's practices on Discover, the practices a studio welcomes on «Викладачі») and a chosen scope (the period «Сьогодні · Тиждень»). Otherwise the narrowed list reads as the whole truth: an empty one as "nothing exists", a short one as "this is all there is". Three cases, one rule:

- **Empty because of the narrowing:** its own message names the narrowing and carries the move that widens it. That is Discover/«Викладачі» (#2500, #2724: which declaration, and a link to where it is changed) and period-filtered-empty (#6172: «За цей період нічого немає.» + «Усе»).
- **Not empty, and the narrowing's control does not show its state:** a line at the list's **«зараз» end** (where the feed lands, #6388) names it and carries the same widening move. The case is the period behind the §6a-subview key: «Період: Тиждень · Усе» (#6382).
- **Not empty, and the control already shows its state** (the period segmented on a plain timeline cell; the header search field holding its query): nothing is added. A second statement of the same state is noise.

**A sub-view is not a narrowing** (component-canon §6a-subview): it is a part of the cell, named by its own selected segment, and it gets no line. Where each case renders: `pages/me/feed/spec.md` → state table.

### Practitioner orphan-route resolutions (#2311 audit → #2315 canon decision)

Five practitioner routes were found reachable only by typed URL (zero inbound links from any nav/shell/ring), plus `/practitioner/payments` as a named canon violation. Ratified resolutions (spec-first per this section; each links a follow-up implementation issue — all six are shipped: `schedule`/`calendar`/`spaces`/`trust`/`media-library`/`collaborations*`/`payments`):

| Route | Resolution | Follow-up |
|---|---|---|
| `/practitioner/schedule` (day/week/month calendar of every booking-open session at every collaborating studio, any instructor) | **Ratified (#2329): kept as its own dedicated route, canon-fixed in place.** A prior pass assumed this duplicated `HostCalendarPage`/`/calendar` and planned to retire it as a redirect; verified against its actual query (`GetPractitionerCalendarQuery`, tenant-scoped with **no instructor filter**), it is a third, genuinely distinct dataset (strict superset of `/calendar`'s own-commitments and `#2322`'s unclaimed-only «Простори») that exists nowhere else — not a duplicate, not folded into either. Copy renamed "My schedule" → "Studio schedule" / «Розклад студій» to match the query's actual scope. Long-term possibility of becoming a `/calendar` layer instead of a separate route is explicitly deferred pending ADR-level work on the feed/calendar projection contract's handling of non-actionable items (§7) — see `pages/practitioner/schedule/spec.md`. | #2329 |
| `/practitioner/calendar` (`HostCalendarPage` — tenant-scoped studio calendar) | **Resolved live (#2321).** Newly-discovered orphan, not part of #2315's original audit — a prior audit had wrongly recorded this as "the dock destination itself" without checking `FlowDock.razor`'s actual href (hardcoded to `/calendar` for every facet). Its exact data source (`HostCommitmentFeedSource`) is a strict subset of `/calendar`'s aggregate (verified, and a real pre-existing bug in that aggregate's Host/Teacher-facet handling was fixed in the same pass; the tracked-content strip that fix concerned was itself removed by #5943), so retiring it as a deep-link fallback to `/calendar` is safe and shipped. | #2321 |
| `/practitioner/spaces` (per-collaboration tiles, stubbed "Take slot") | **Resolved live (#2322).** Became a new «Простори» feed group — each unclaimed open slot across active collaborations is a feed item with **«Зайняти»** (claim) as its next-move action, matching the projection model exactly (a time-bound event + next move) instead of a card grid with a dead button. Real studio names (not the prior anonymised letter). Route retired as a deep-link fallback to `/me/feed?group=spaces`. | #2322 |
| `/practitioner/trust` (own Довіра ledger) | **Resolved (#6948, reversing #2323).** #2323 folded it into the practitioner Settings ring as «Довіра» (`TrustLedgerSettingsBody`) on the reasoning that private, non-time-relevant depth data does not fit a feed. The unified settings tree (epic #6941, owner 2026-10-04) holds settings — things you change — and the ledger is something you read, so it is now a **private cell of the Teacher feed ring** («Довіра», sub-views «Підсумок» · «Історія актів», §6a-subview; `pages/me/feed/spec.md` → «Довіра», mockup `pages/me/feed/trust-cell.mockup.html`). **§5a is unchanged and still binds the cell:** owner-only, never public, never a number — direction words only; the hero still never shows it. The opt-in «Відкрити реєстр довіри» is the empty cell's CTA. `/practitioner/trust` and `/practitioner/settings?active=trust` redirect permanently to `/me/feed?group=trust`. | #2323, #6948 |
| `/practitioner/media-library` (gallery CRUD) | **Resolved live (#2324).** Absorbed into Profile's own §4a edit-form drum as a new «Галерея» category (`ProfileGalleryEditBody`, §5a; `docs/ui/components/Profile/spec.md` — inline editing at `/practitioner/profile/edit?active=gallery`, not a navigated-to top-level route). The gallery IS shown on the hero (unlike Практика/Довіра), so this stays a Profile concern, not Settings or the feed. `Фото`/`Основне`/`Дисципліни` (the drum's other spec'd categories) remain unbuilt — out of this task's scope. Route retired as a deep-link fallback. | #2324 |
| `/practitioner/collaborations` (+`/new`) (invite lifecycle) | **Resolved live (#2325).** An invite raises a `NotificationRequest` (existing Notifications module — the first cross-module trigger in this codebase, direct Web-composition pattern per #1904) instead of a bespoke feed source. Channel is `Email` (not `Telegram` — a practitioner isn't a CRM client, so `Telegram`'s client-id-keyed identity binding can't resolve them; `Email`'s own dispatcher doesn't exist yet either, #1967, so the request rests `Pending` — recording the intent now, not full delivery), via a new `"actor:<guid>"` `RecipientRef` scheme (`#1967`'s eventual dispatcher must resolve this prefix, not just `"client:<guid>"`). The full lifecycle-management surface (pause/resume/end, vouching) stays a dedicated route — not folded into the feed, ongoing relationship management isn't a time-relevant feed item — but is now a **documented, linked destination** from the Settings ring's «Роль і студії» category (`RolesSettingsBody`, gated on holding the Teacher facet) rather than an orphan. Gated on the **active** Teacher facet, not on merely holding it (corrected #2762 — see §1's gate rule: the Колаборації link is a teacher's working surface, so a Student-active teacher must not see it on their own settings). Once #2143 ships a real in-app notification surface, revisit surfacing the pending invite there directly as a next-move item — not built now. | #2325 |
| `/practitioner/payments` (named violation — page-canon explicitly forbids a standalone payments table screen) | **Resolved live (#2326).** Became a new «Оплати» feed group (already named above as a canonical example separate subscription) using the existing `PaymentFeedItem`/`FlowCard` building blocks (already proven read-only in `Admin/Payments/PaymentListPage`). Sourced from `GetPendingPaymentsForHost` (pending payments only), so the item next-move is **Accept only** — «Записати» (Record) is a group-level trigger (no specific payment backs it until submitted), not per-item. **Refund is deliberately not carried over**: it was already dead/unreachable code in the retired page (no live UI ever set `_refundPayment`; a payment must be accepted/completed before a refund is meaningful, and this group's source never returns one) — a genuinely new "which payments are refundable" feed/lens is out of this task's scope, not silently dropped. Route retired as a deep-link fallback to `/me/feed?group=payments`. **Superseded #3444**: the settled half of the window (#2479) can carry a `RefundOwed` row, and that is exactly "which payments are refundable" — `PaymentDetail` now offers a «Повернути» settle action on it (see `docs/ui/components/PaymentDetail/spec.md`). | #2326 |

#### A sixth practitioner route, new rather than resolved (#6479)

`/practitioner/events/new` is not an orphan-audit resolution like the six above — it is a genuinely
new create surface, reusing the same §4a form shell (`FlowCreatePanel`, flat line-fields, bottom
action dock) `/admin/schedule/new` already established, for the one case that page cannot serve: a
`CreateScheduleSlotCommand` with `TenantId: null` (a venue-less slot, DEC-107/DEC-109). Reached from
the Teacher-facet creator feed's own empty-state assist (`RoleBasedFeedAssistProvider`), never from
`/practitioner/schedule`'s `NoCollaborations` panel — that panel is a `FlowEmptyState` and component-
canon §4 caps a state panel at one action, which it already spends on `/practitioner/collaborations`.
Full rationale: `pages/practitioner/events/new/spec.md`.
**Since #6615 there is one «Додати подію» entry per person; a person with a studio tenant AND the Teacher role chooses the **organiser** («Організатор»: the studio's name | the person's own name) inside the form** (a `FlowSegmented` at the top of both create pages, #7208), not through a second entry.

#### A seventh practitioner route, new (#6652)

`/practitioner/students/invite` is the teacher-side personal invitation — a §4a form (`FlowCreatePanel`,
two flat line-fields, bottom action dock) plus a «Очікують відповіді» list with «Відкликати». It is the
teacher's counterpart of the Host-only `/admin/crm/new` «Запросити як учня» and, unlike it, is actor-scoped
(no tenant): a studio-less teacher is the reason it exists. Nothing is sent — the teacher passes the link on.
Spec: `pages/practitioner/students/invite/spec.md`.

### Content Hub: hosted pages (teacher/studio)

There is no separate "public profile" concept. The **Profile** (§5a) is a role-projection rendered by viewing angle. The anonymous public page — `/p/{slug}` for practitioners, `/s/{slug}` for studios — is the **Content Hub hosted page**: the rendered output of what the role owner published via their Content Hub. It follows the same profile-projection shape (nebula aura hero, FlowPlate actions, gallery) but is served on `LandingLayout`, anonymous, without the authenticated shell. Visual canon: `pages/p/[slug]/mockup.html` — the practitioner route, shipped as `PractitionerPublicProfilePage.razor`. The studio half **shipped in #3629** as `StudioPublicHomePage.razor` (`pages/s/[Slug]/spec.md` + `mockup.html`); the line that stood here until #3720 — *"no bare `/s/{slug}` studio route exists in code … the studio-hosted-page half of this design is unbuilt (#3604)"* — is retired.

**Cross-navigation:** a teacher's hosted page links to the studios where they hold slots; a studio's page lists its teachers — and back. This is the public discovery graph (person ↔ place) that lets anonymous users find related practitioners without an account.

#### The graph is the canon; the individual page specs are not (#3720)

Every storefront page is a **landing page** — a visitor arrives from Instagram, from search, or from
`/practitioners`, never by walking inward from a home. So a storefront page that cannot hand the
visitor onward is a dead end for whoever landed on it, and *which* page is the dead end depends only
on where the visitor came from. The graph below is one design decision, ratified as a whole; a page
spec may say how an edge is drawn, never whether it exists.

| from | to | edge |
|---|---|---|
| `/practitioners` (studio row) | `/s/{slug}` | the row leads to the **front door**, not to the schedule |
| `/s/{slug}` | `/s/{slug}/classes` | the primary CTA |
| `/s/{slug}` | `/pages/{slug}/{page}` | the **Сторінки** region (published pages only) |
| `/s/{slug}` | `/p/{slug}` | the **Викладачі** region, where a teacher has a public page (#3728) |
| `/s/{slug}/classes` | `/s/{slug}` | studio name in the header is a back-link |
| `/pages/{tenant}/{page}` | `/s/{tenant}` | the tenant-name eyebrow is a back-link |
| `/practitioners` (practitioner row) | `/p/{slug}` | the row |
| `/p/{slug}` | `/p/{slug}/pages/{page}` | the **Сторінки** region (published pages only) |
| `/p/{slug}/pages/{page}` | `/p/{slug}` | the back-to-author link, labelled with the author's **display name** — same rule as the tenant-name eyebrow above (#3780): the slug is the link's address, never its label |
| `/s/{slug}` | `/s/{slug}/buy/{PlanId}` | the **Абонементи** region row (active plans only) — #3730, below |
| `/s/{slug}/buy/{PlanId}` | `/s/{slug}` | the studio-name back-link, the same back-edge `/s/{slug}/classes` carries |

#### App ↔ public edges (#6696)

The graph above is public-to-public. The app and the public surface are two shells (`MainLayout` and
`LandingLayout`) that a signed-in person moves between, and until #6696 the only edges between them were
incidental (a teacher's name inside an open class, the wordmark). Owner, 2026-09-30: it is hard to get
from the app to the public pages of teachers — after creating a class, to see how it looks publicly, or,
for a newly registered student, to reach a teacher they already know. The edges are ratified as a set:

| from | to | edge |
|---|---|---|
| `EventDetail` (the viewer owns the class: the host of its studio, its instructor, or a venue-less slot's owning practitioner) | the class's public page | **«Переглянути публічно»**, below |
| `/practitioner/profile` | `/p/{slug}` | **«Переглянути публічно»** on the own-mode profile, when the profile is public (Active) |
| the launcher sheet (Student) | `/practitioners` | the **«Викладачі»** tile (`pages/workspace/spec.md`) |
| any `LandingLayout` page, signed in | `/me/feed` | the **«У застосунок»** key in the public header |
| `EventDetail` (any viewer) | `/p/{slug}` · `/s/{slug}` | the teacher name and the studio name, unchanged (#4801) |

**The public view of a class is the class's own booking page, and a venue-less slot has one (#6523).**
A tenant-scoped class is `/s/{studioSlug}/book/{slotId}` (`pages/s/[Slug]/book/[SlotId]/spec.md`); a
venue-less class (`TenantId` null, no studio, so no `{studioSlug}`) is `/events/{slotId}/book`
(`pages/events/[SlotId]/book/spec.md`, `VenuelessBookingPage`). Both are what a client who was handed the
link sees, which is exactly the question «як це виглядає публічно» asks; no new route and no anchor on
`/p/{slug}` is needed. If a studio has no usable public slug (`StudioSlug` null: no slug, or the tenant is
not Active — the same gate `StudioPublicHomePage` applies), the key is **absent** rather than pointing at a
page that would answer not-found, mirroring how the teacher and studio names already degrade (#4801).

**«Переглянути публічно» is a link, not a dock key.** The contextual dock carries «Назад» and the state
action (§6b); a teacher's owner keys (Редагувати · Дублювати · Провести заняття…) already crowd it, and
this is navigation, not a step in the class's lifecycle. It is a quiet text link in the detail body, on
its own line directly under the class description and above the price group, in the `--sumi-2` tone the
studio name uses (`ev-public-link`; underline on hover-capable pointers and on focus-visible, the #4801
link treatment), and opens the public page in the **same tab** (the person is going somewhere and returns with «Назад», the browser
back, or the new «У застосунок»). Owner-only: a viewer who is not the owner never sees it, because for
them the page they are looking at IS the public one.

**A student's route to a teacher they know is the public directory, reached from the launcher, not a
bespoke list.** The student's known teachers are already reachable one tap from wherever they met them
(the teacher name in `EventDetail`, `PractitionerDetail`'s profile link); what a *newly registered*
student lacked was an entrance that needs no prior class. «Викладачі» in the launcher opens
`/practitioners`, where any teacher is found by name. A per-student «Мої викладачі» list (from bookings
and accepted invitations) would be a new read model and its own spec; it is deliberately not built here.

**`/sitemap.xml` is this graph's other half, not a separate concern (#3726).** The table above answers
*"a visitor who landed here can get anywhere"*; it says nothing about how they landed, and the two fail
apart. When the graph above was completed and accepted live, the sitemap advertised three URLs — the
home page, one studio's class list, one practitioner — so four of the six public routes were, to a
search engine, unreachable. Every edge was correct and the front door was not on the map.

So the same rule applies one layer out: **whether a route is advertised is a property of the surface,
not of a page**, and it is ratified here rather than in each page's spec.

| route | advertised | enumerated by |
|---|---|---|
| `/` , `/practitioners` , `/privacy` , `/terms` , `/pricing` | yes | static |
| `/s/{slug}` , `/s/{slug}/classes` | yes | one per **listable** studio — the catalog's own predicate, shared in code |
| `/pages/{tenant}/{page}` | yes | one per **Published** page whose tenant is listable |
| `/p/{slug}` | yes | one per **Active** profile |
| `/p/{slug}/pages/{page}` | yes | one per **Published** page whose author has an Active profile |
| `/bring-flowos` | **no** | public status unresolved — see #3727 |
| `/s/{slug}/book/{id}` | **no** | a conversion endpoint, not a landing page; also disallowed in `robots.txt`. *(This cell read `[Authorize]` until #3730. That is no longer true — #3794 made the route `[AllowAnonymous]` and moved the wall to the bookable branch — but the verdict is unchanged, because what disqualifies it is being an endpoint of the funnel rather than an entrance to it.)* |
| `/s/{slug}/buy/{PlanId}` | **no** | same posture and same reason as the row above: its content — plan name, terms, price — is already advertised inside `/s/{slug}`. **`RobotsTxtEndpoints` emits `Disallow: /s/*/book/` and nothing for `buy`; #3739 adds the second line.** Written as an instruction and not as a fact, because "same as book, robots included" is exactly the sentence that ships a crawlable conversion endpoint — the reader checks the claim against the sibling, not against the file. **The "already advertised inside `/s/{slug}`" half is likewise an instruction to #3739, not a description of today (#3963):** the Абонементи region is spec-and-mockup only, so the front door currently carries no plan prices in either its body or its structured data, and this row's whole justification for not advertising `buy` is unmet until #3739 ships both |
| `/account/*` (6 routes) | **no** | anonymous so they are reachable without a session, which is not the same as wanting them indexed — a credential flow is not a landing page |
| `/error/{403,404,500}` | **no** | asking a crawler to index, as content, a page whose purpose is to report that there is none |

The predicate column is the load-bearing part. An advertised URL that renders "not found" is a
**soft-404**, and because a missing slug still answers HTTP 200 (#3719), a crawler indexes it as a real
page instead of discarding it — so advertising too much is not a gentler error than advertising too
little, it is a worse one. Each predicate above is therefore the same one the page itself applies.
`StorefrontDiscoveryGraphCoverageTests` guards the edges; `SitemapCoverageTests` guards this table.

**A sixth edge, found by the sweep that verified the other five, and now closed (#3728).** `/s/{slug}`
→ `/p/{slug}` is written in `pages/s/[Slug]/spec.md` (*Page regions* — Викладачі, "each row leading to
`/p/{slug}` where one exists") but was not built: `StudioPublicHomePage.razor` rendered every teacher
as a plain `<span>`, never an `<a>`, although `StudioPublicTeacher` carried `LinkedActorId` with no
profile *slug* to build the link from. It was left open inside #3720 because closing it needed a
read-model change, not a template one — `StudioPublicHomeClient.GetAsync` now resolves each linked
teacher's `PractitionerProfile` (same repository `/p/{slug}` itself reads) and carries the slug through
only when the profile is `Active` — a Draft or Suspended one stays a plain row, same rule the unlinked
case already followed.

Note **why the live sweep could not have found it**: `/s/demo-studio` renders no Викладачі region at
all (that studio has zero instructors), so its empty link list is explained by the fixture, not by the
code. Measured again on `/s/demo-flow-kyiv` — 4 teacher rows, one with a linked actor, **zero** links
to `/p/` — which is what made this a claim about the code, not the fixture. An absence read off the
first studio would have been true by accident.

**Why this table exists at all.** Five of those nine edges were missing simultaneously (#3720), on
pages that each rendered correctly and each passed their own review. Four were missing **from the
specs too** — only the directory row contradicted something written down. A per-page spec cannot
catch a missing edge, because an edge is not a property of a page: nothing about `/pages/{tenant}/{page}`
in isolation looks incomplete, and the same page is a dead end or not depending on a *different*
page's link list. The measurement that found them read the **rendered link list of every storefront
page in one sweep** — which is also how to check this table has not decayed again.

#### The membership OFFER folds into the front door; only the PURCHASE gets a route (#3730)

`/s/{slug}/memberships` was the obvious shape — a sibling of `/s/{slug}/classes`, one route per kind
of thing a studio sells — and it is deliberately **not** built. The catalog is a **region on the front
door** (`pages/s/[Slug]/spec.md` → *Абонементи*); the only new route is the **purchase** step,
`/s/{slug}/buy/{PlanId}`, the twin of `/s/{slug}/book/{SlotId}`. The either/or in #3730 had no single
answer because its two halves are settled by different facts:

- **The catalog is a list of three rows, and #3720 already ruled on a list that size.** The lineup is
  the market's — «абонементы на 4, 8 и 12 занятий» (#3642) — plus perhaps an unlimited month, and
  `GetMembershipPlansQuery(TenantId, ActiveOnly: true)` is **unpaged**, so nothing about the read
  forces a bound the way the paged content-page list did. When the **Сторінки** region faced this
  choice it rejected "a new route that does not exist, to hold a list that is typically two or three
  rows", and that reasoning transfers whole: a route the visitor must pass *through* to read three
  prices costs a step and buys nothing. The price of the studio's main product belongs on the page
  where the visitor is deciding, not one navigation away from it.
- **`/s/{slug}/classes` earns its route on a property a price list does not have.** A schedule is
  unbounded in time and needs windows, paging and three views (§*Views*); a plan catalog is authored,
  small, and static. That both are "things the studio sells" is a resemblance, not a shared
  requirement — and it is the whole of the case for symmetry.
- **A purchase is not a list at all.** It carries a payment state machine — PayRedirect, resume on
  reload, Returned (#3739) — and it is persisted as the payment provider's **return URL**, which is
  exactly why `/s/{slug}/book/{SlotId}` is a route rather than a sheet (see §*slug renamed*, where that
  persistence is what forces a rename to answer 301). That is a route requirement, and it is met with
  a route.

**The tiebreaker is that being wrong costs asymmetrically.** Adding the index route later is two rows
in the tables above plus a page whose content already exists. Removing one after studios have put it
in an Instagram bio is a redirect we owe forever. Revisit on evidence — a studio that authors more
plans than the front door carries, or a measured failure to rank for the price query a studio cares
about — not on the intuition that a sellable thing ought to have its own address.

## 6c. Discipline → space → event: the qualification chain (#2498)

**The discipline is the root.** It already gates the first run (§5, the hard gate) and role activation. This section carries the rest of the chain onto the UI — it **records** decisions already ratified in the domain docs and by the owner; it does not re-open them. Where this section and a domain doc disagree, the domain doc wins.

**A. The discipline decides what you see** (owner, 2026-07-11 — see #2498, #2500).

- The student's disciplines are a **hard filter** on discovery, not a rank. A practice you did not choose does not appear.
- The **unit of the projection is the person, not the slot.** The Discover card is already person-focused (#1987), but the projection is keyed by `SlotId` — so a teacher with five open classes is five rows, and a teacher with none is invisible however exactly they match. Discover projects **practitioners of your disciplines**, with their upcoming classes beneath. A matching practitioner with an empty schedule still reaches you — their next move is **«стежити»**, not «записатися».
- **Discovery only.** A discipline change **never** retroactively hides an event you have already booked: «Актуальне» is commitment, and commitment is trust-bearing. `FeedGroupPolicy` already separates the cells; the filter must not cross that line.
- **Cold start is part of the design.** A hard filter means one discipline can yield a near-empty ring on day one. The empty state must **never** silently fall back to unfiltered results — that restores the very lie this change removes, only quieter. It names the cause and offers the one action that resolves it (add a discipline → `Дисципліни` settings). Only then does the feed's own line — «Змінити дисципліни, щоб побачити тих, хто підходить» — become true.

**A consequence that has to be said out loud: Discover stops being a time axis.**

The drum's «зараз» axis assumes each row is *an event in time*. A **person is not an event** — and a practitioner of your practice with an empty schedule must still reach you (that is the whole point of A), yet they have no time to be placed at. So Discover becomes a **relationship feed**, the same nature «Учні» already has (§6 — "a relationship feed, not a time-axis"), not a third kind of thing:

- **Order = relevance, not the clock.** Practitioners with a class coming soonest first; those with nothing scheduled after them, not omitted. No `data-fd-now` marker, no history below — there is no «зараз» for a person.
- **The row is the practitioner's soonest upcoming class, when they have one** (#2696, owner ruling live on staging 2026-07-13 — reverses this paragraph's original "no change to FlowCard" reading). Rendered by the same `FlowCard`, but the slots it fills changed: the class's **studio is the eyebrow**, the **class title is the essence line** (`InstructorName` is left unset for exactly this case, so FlowCard's own teacher-or-title fallback picks Title up — the teacher's name is not repeated on the row), the right-hand slot shows the **class's real time and fill** (`CapacityTotal`/`CapacityBooked`, resolved once per Discover cell — `PractitionerDiscoveryFeedSource` — since neither a studio display name nor a booking count exists in `GetPublicOpenSlotsHandler`'s own projection). **A practitioner with no upcoming class keeps the original person-summary row**: their own name as the essence line, disciplines as the eyebrow, «Поки без занять» as the sub-line, no time shown — there is no event to lead with, so #2519's original reasoning for this one case is unchanged. `IFeedItem.HasTime` still governs exactly this (#2512 — "an item that does not know *when* may not pretend"). **The discipline eyebrow here is intentionally NOT bounded (FlowOS#5318).** `FlowCard`'s `.fc-studio` already carries `white-space: nowrap; overflow: hidden; text-overflow: ellipsis`, so an unbounded join here renders as a clean single-line ellipsis, never a wall of text — this string also feeds `FeedPage`'s search predicate, so truncating it would silently break search past the cap on a grandfathered profile for no display benefit. The reported wall-of-text bug is a different surface: see [`PractitionerDetail`](components/PractitionerDetail/spec.md), whose `.prd-hero-ctx` has no such guard.
- **Item-open is the practitioner's detail** (§6b — one detail per feed-item kind; it joins `EventDetail` · `PaymentDetail` · `SpaceDetail` · `StudentDetail`): who they are, then their upcoming classes as rows beneath. **The dock's next-move is «Стежити»** — following a person is the move Discover exists for; booking is a move on a *class*, so a class row **navigates** to that event (forward navigation, §3), never opens a second sheet on top of the first (§6b).
- **A practitioner with no classes is a first-class row**, not a degraded one. They are exactly the person you have not met yet, and «Стежити» is a complete answer to meeting them.

**B. A practice happens in a space, and the space is a person's responsibility** (RES-005, `docs/product/trust-mechanism-spec.md`).

> *"Host = responsible person for the space (ownership-agnostic)… the person is responsible; the contribution is the space."*

So **Host is not "studio owner"** — it is *responsibility for a place*. On the UI:

- A **space** has a responsible human, a location, a capacity, and a **declared set of welcomed disciplines** — the host's statement of which practices belong there. It is the space's condition, distinct from the practitioner's discipline (what they teach) and the student's preference (what they seek).
- A studio human may have **several** spaces (`human-first-model-spec.md`). A **teacher registers their own place** — a park, a rented room — and is its **temporary host**. That is not a lesser case; it is the same law with no studio behind it.
- **Retire "зал"/"venue" from the language.** One word: **простір / space**. A studio hall is a space that happens to sit inside a studio.
- The place a class happens in must be **visible in the feed and in the event detail**. Today `IEventFeedItem.Location` is hardcoded to `null` — events happen *nowhere*, which is why the space half never reached the surface.

**C. A mismatch is surfaced, never blocked** (`docs/domain/place-characteristics-schema.md` — *"matching is a read-model concern… not a hard constraint"*; *"the system surfaces matches and mismatches; humans decide"*).

Scheduling a practice into a space that does not welcome it shows a **mismatch**, it does not refuse the save. The host's declaration conditions the space; it does not police it. **This is deliberately the opposite of A** — a student's own choice filters *for* them; a host's declaration only *informs* another human. Do not "fix" the asymmetry.

**D. Staging (owner, 2026-07-11): an outdoor space is presence-and-trust, not booking — for now.**

A park space is discoverable, discipline-qualified and geo-located, and the act there is proven by mutual confirmation — but it carries **no booking and no payment** yet, because the whole event spine is tenant-scoped. This is a **staging decision, not the target**: the target is a first-class park event. Do not render "you cannot book this" as a permanent product truth in copy or in canon.

## 6d. Seats / capacity wording — polarity by surface family (#5794)

Found on staging 2026-09-17: the same class (11 of 12 seats free) read as «11 / 12 місць» on the
public class list, «1/12» on Discover, «12 місць» on the workspace widget, «залишилось місць: 11» on
the studio home page, and «Вільно 12 з 12»/«0 / 12» on event detail. Two polarities were already
ratified separately and never reconciled against each other — `component-canon.md` §*Person-focus row
law* (line ~193) ratifies `FlowCard`'s occupancy dots as **booked/total**, while
`pages/s/[Slug]/classes/spec.md` §*Capacity / status states*
ratifies the public schedule's **free-count** states (`StudioClasses.SpotsAvailable`/
`SpotsLeftPlural`/`SpotLeftSingular`). This section names the split instead of erasing it — collapsing
the two into one convention is a bigger product decision than the propagation bug this closes.

- **Public/student-facing surfaces** (class list, studio home, event detail, booking page) state
  **FREE seats** — a visitor is asking "how many can I still take". Format:
  `{free} / {capacity} місць` (`StudioClasses.SpotsAvailable`) above the filling-up threshold;
  `залишилось місць: {free}` / singular `залишилось {free} місце` (`StudioClasses.SpotsLeftPlural`/
  `SpotLeftSingular`) at or below it; `Немає місць · черга` (`StudioClasses.FullJoinWaitlist`) at
  zero. Every surface in this family binds to the same three resource keys and the same
  `FillingUpThreshold` constant `StudioClassesPage` already defines — a surface does not own a
  parallel copy of this branch.
- **Operator/feed surfaces built on `FlowCard`** (Discover, the workspace widget, `/me/feed`) state
  **BOOKED/total** — `component-canon.md` §*Person-focus row law*'s existing ratified convention,
  unchanged.
- **A surface may not invent a third format or show a number the booking count never touched.**
  A card built on `IEventFeedItem.CapacityBooked` must source that value from a real booking-aware
  read (batch `IBookingRepository.CountConfirmedForSlotsAsync`, the pattern
  `DefaultActiveFeedStore.EnrichBookedCountsAsync` and `WorkspaceUpcomingSource` use) — never a
  hardcoded `null` that silently degrades `FlowCard` to a total-only fallback.

## 7. The projection contract (as implemented — verified against code)

The projection lives in the **Web layer** (the composition root — the only layer that sees every module; modules stay isolated and are never referenced by siblings). The feed/calendar host renders projections without knowing the source module.

- **Contract:** `IFeedItem` (`src/Web/FlowOS.Web/Components/Shared/IFeedItem.cs`) — base shape `Id · Title · FeedTime · AccentElement`; **`IEventFeedItem`** extends it with event fields (`StartUtc/EndUtc · Instructor/Studio · Location · Capacity · BookingId`). `FeedTime` is the item's own presentation time (an event item maps `FeedTime = StartUtc`).
- **Per-module adapters:** `Web/<Module>/*FeedItem.cs` adapt a module's Application-query DTO to `IFeedItem` (`ScheduleSlotFeedItem(ScheduleSlotDto) : IEventFeedItem`, plus `ContentPageFeedItem`, `MembershipFeedItem`, `PaymentFeedItem`). The adapter (Web) is where module data becomes a feed-item — modules expose DTOs, never feed-items.
- **Feed sources:** `Web/Feed/*FeedSource.cs` (`StudentFeedSource`, `DiscoveryFeedSource`) fetch via a client and return `IReadOnlyList<IEventFeedItem>`; the active feed is held by `DefaultActiveFeedStore`.
- **Host:** the **Стрічка list** in `FeedPage` (`Components/Pages/Student/FeedPage.razor`) — the scroll-driven flat list, no 3D (component-canon §6a, #2382): lazy window load, «зараз»-focused rows via `FlowCard`, and a «в календар» terminus (end-of-feed is terminus-only, #1955). Detail = the same item expanded. (A former generic `FlowFeed<TItem>` host — flat day-grouped list with prev/next chevrons — was removed in #1865: it had zero production callers and implemented none of §6a.)

**Gaps vs the full "feed = projection" vision (forward work, not yet built):**
- The drum consumes `IEventFeedItem` — event-centric. Generalising so non-event sources (CRM contact, payment, membership) are first-class **non-event** feed-items needs the drum + adapters to accept `IFeedItem`, not only `IEventFeedItem`.
- **Status** and **next-move / primary-action** are carried ad-hoc today (e.g. `ScheduleSlotFeedItem` stuffs status into `StudioName`); formalising them as `IFeedItem` members is pending.
- The **relevance predicate** (deferred "surface when apt") and **per-facet availability read-models** are conceptual — current loading is date-range lazy via `LoadItems`, not predicate-driven.

> The contract exists and is sound (base vs event-flavoured, Web-layer adapters, generic host), but it is **event-centric**; the "any source → assisting next-move, surfaced when relevant" model is the next increment. Formalising it is domain/architecture work (ADR + `flowos-domain-designer`), not a UI-only change.

## 8. Page archetypes & required states

- **Archetypes:** Tenant-Mobile (375px+, single column, sticky CTA in thumb-zone) · Tenant-Desktop (same content, wider, master-detail) · Admin (tablet/laptop-first, must not break mobile) · Public-Marketing (landing, generous rhythm).
- **Tenant-Desktop for a self-contained list/record surface with no detail pane (2026-09-02, #4970).** §2's "Wider → MASTER-DETAIL" describes the feed/calendar shape: a fixed narrow list beside an elastic pane showing ONE selected item's fuller state. It presumes a genuine detail. The `/practitioner/*` management-list family (`CollaborationsPage`, `RentChargesPage`, `HostLeasesPage`, `InstructorsPage`, `VenuesPage`) had none — every row already carries its full record (status, dates/amounts, and every available transition, inline); editing where it exists is a bottom-sheet/dialog overlay, never a navigated or paneled detail. Measured 2026-09-02: all five hard-coded a 560px container on every viewport, never implementing the desktop half of the archetype their specs claimed. Inventing a detail pane for this family would put a pane on screen with nothing of substance for it to show, so "wider" here is answered by row shape, not by forcing master-detail:
  - **Uniform, independent short cards, no per-row inline-expanding content** (`InstructorsPage`, `VenuesPage`): reflow into a responsive grid at the wider container width — the same idiom `FindSpacePage.razor.css`'s `.fsp-grid` already ships (`grid-template-columns: repeat(auto-fill, minmax(280px, 1fr))`), not a new pattern.
  - **Variable-height record rows** (`CollaborationsPage`, `RentChargesPage`, `HostLeasesPage` — a row can grow in place for an inline destructive-confirm form or a mutation status banner): stay single column — a grid would jump siblings around an expanding row — but the container widens to **900px**, the width the family's other Tenant-Desktop pages already use (`SchedulePage`, `FindSpacePage`), rather than the mobile 560px carried onto every viewport.
  - Nav-dock is unchanged (§1): it stays the bottom floating pill, centered on the viewport independent of the content column's own width.
- **Auth default:** all pages require authentication (`_Imports.razor [Authorize]`); public pages declare `[AllowAnonymous]`. Navigation visibility is **not** authorization — direct routes still hit server-side policy.

### Required states (every implemented page)

Every page must handle all of the following states. No raw status text, no exposed GUIDs/ISO datetimes.

| State | Description |
|---|---|
| **initial loading** | Skeleton layout — zero layout shift while data is in flight. |
| **background refresh** | Data updating without a full skeleton re-render (e.g. polling, SignalR push). |
| **empty data** | Friendly empty-state message + the one relevant next action (never just a blank list). |
| **partial failure** | Some data loaded, some failed — show what's available; indicate the gap inline. |
| **validation failure** | Per-field inline errors; form stays editable; no page navigation. |
| **unauthorized (401)** | Redirect to sign-in preserving return URL; do not expose resource details. |
| **forbidden (403)** | Explain missing permission without leaking resource data; offer a support/contact action. |
| **tenant missing / suspended** | Explain the tenant state (setup incomplete · suspended); offer a support contact. |
| **mutation pending** | Disable the triggering action; show in-flight indicator; prevent double-submit. |
| **mutation success** | Confirm the outcome inline or via toast; no mandatory full-page reload. |
| **mutation failure** | Explain what failed; keep state so the user can retry without re-entering data. |

### Layout-selection matrix

| Area | Layout |
|---|---|
| `/` , public `/p` `/s` `/pages` | `LandingLayout` |
| Account auth funnel (`/account/sign-in`, `/register`, `/forgot-password`, `/reset-password`, `/verify-email`, …) / errors / onboarding | `AccountLayout` |
| `/account/settings/*` (appearance, security) | `MainLayout` — app-shell settings, not the auth funnel; back-link goes to `/me/settings` |
| Top-level authenticated (feed home, calendar, discover) | `MainLayout` |
| `/me/*` (student) | `StudentMeLayout` |
| `/practitioner/*` | `PractitionerGateLayout` (discipline-gated) |
| `/admin/*` | `AdminDisciplineGateLayout` (settings pages override to `MainLayout`) |

> The public funnel (`/p`, `/s/{slug}/classes`, `/s/{slug}/book`, `/s/{slug}/buy`, `/pages/…`) is served on `LandingLayout` — enforced by `PublicFunnelLandingLayoutGuardTests`. Auth stance: browsing is anonymous; the **conversion points** — booking (`/s/.../book/...`) and membership purchase (`/s/.../buy/...`) — require a signed-in actor, with the sign-in `ReturnUrl` returning to the exact surface after login. Both carry `[AllowAnonymous]` and redirect themselves at the branch that actually converts (#3794): this app's default policy demands an authenticated user unless a page opts out, so a route left without `[AllowAnonymous]` never reaches its own code to decide anything.

> **`LandingLayout` owns the public surface's chrome — the skip link, one `<header>` banner, the `<main id="lp-main">` landmark around `@Body`, and one `<footer>`** (#3612; the footer joined the layout in #6975). A public page authors its **content**, never the chrome above or below it. The banner carries, left to right: the **wordmark linking to `/`** (identity and the way home — the gap #3612 was filed for: a visitor arriving on `/p/{slug}` or `/practitioners` from search saw a bare page with neither), the **Викладачі** link, and — for an **anonymous** visitor only — **Увійти** and **Почати**, then `FlowLanguageSwitcher`. An authenticated visitor on a public page (mid-booking, say) is offered neither sign-in nor register, because both are nonsense to them; in that slot the bar shows one **«У застосунок»** key to `/me/feed` («Актуальне», the home for every facet, §1), so it reads wordmark · locale · Викладачі · У застосунок (#6730 put Викладачі beside the entry key; the live order is stated in `pages/index/spec.md` → *Header*) (#6696 — the wordmark goes to `/`, the marketing landing, and was the only way back). It is the same primary key «Почати» is for an anonymous visitor: one key in that slot, chosen by who is looking, never both.
>
> **This supersedes the per-page nav.** `/` authored its own `.lp-nav` and every other public page had nothing, which is precisely the parallel pattern the canon forbids — so the landing's bar was not copied into the layout, it *moved* there, and `Home.razor` no longer renders a header at all (owner ruling, 2026-08-05: one chrome for the whole public funnel, superseding the §8a *Landing* bullet's top-bar description below).
>
> **The public footer is layout chrome too (#6975).** It carries the four link clusters — product, community, legal, contact — with the **`/feedback`** entry in *contact*, plus the configured social word-marks and acquirer trust-mark (rendered from config, omitted when unset — never a placeholder) and the copyright line. `Home.razor` authored it until #6975, so it lived on `/` alone while every other public page had none — the same oversight #3612 fixed for the header, left behind for the footer. Moving it to the layout is what makes the feedback entry **findable in every public page, not just the marketing landing** (#6975's AC). The **authenticated** shell's feedback entry is separate and already ratified: the `FlowAccountMenu` «Зворотній зв'язок» row (`components/FlowAccountMenu/spec.md` #5404 → `/me/feedback`), rendered for every authenticated facet through `MainLayout`. Between the two, a findable feedback entry is present on every shell without a fourth nav-dock key or a third top-bar icon (both forbidden — §1).
>
> **The locale switcher lives in that bar** (#3600 put it in a fixed corner tray because most public pages had no header to hold it; #3612 gives them one, so the tray is retired). Two rules the tray taught, kept because they generalise to anything the layout floats over page content: page content lives inside `@Body` and therefore paints **later**, so layout chrome needs a *strictly* higher `z-index`, not an equal one — an equal index made `/` the one page where the shared control could not be tapped (#3614) — and layout chrome must not park on top of a page's own controls. Neither failure is visible to a component test (bUnit has no layout engine) nor to a screenshot, where an absent control reads as a design choice; the live guard is the `locale-switcher-reachable-on-every-public-page` claim, which hit-tests the switcher's own centre and checks it overlaps no header control.

## 8a. Transactional, management & marketing surfaces (visual canon)
> **D13 (DEC-206) — public teacher page `/p/<slug>` v3.1.** A full-screen hero photo with page dots; a transparent header over it with **only wordmark + search + share** (the search is global — teachers and spaces, aria-label «Пошук викладачів і просторів»; EN|UA, theme, «Увійти» and the «Викладачі» chip are removed); round 48px glass section buttons on the right with plates (Розклад · Про мене · Галерея · Зв'язок); bottom-left avatar 52, eyebrow «ВИКЛАДАЧ · МІСТО · N РОКІВ», name in Cormorant 40, meta, followers; at the bottom the pill «Записатися / найближче — <день>, <час>» (tinted glass) + the bell «Стежити». A guest gets language and theme from the device; sign-in appears **only on an action**, as a sheet «Записатися до <імʼя>» (Google · Телефон або e-mail · Ключ доступу; UA/EN at the bottom). From 1024: the photo left (46%), name and section tabs right, the schedule at once.


Patterns locked from the ratified per-page/per-component mockups (illustrations, not the law; where an эталон disagrees it wins). All obey §0–§4a (lines/tone, no card-fills, editing-surface = drum + contextual dock + Guide).

- **Event detail + registration** (`pages/me/event/[SlotId]/mockup.html`): the «детальніше»/«записатися» destination — two mirrored identity rows (a primary teacher row, the studio as its right-aligned mirror image) · a divider · the event itself (an 88px thumbnail beside a four-row column: class title, day · time, duration, and the fill as the feed's six dots — no hall line — then the description) · a second divider · the price-and-payment group (price and discount, a status line, a labelled pay-choice group of radio rows or one fact line, one cancellation-terms line) · a contextual dock with «Назад» and exactly one short Primary key by state (#6611, revised #6668 — was «hero photo · info line-rows · capacity meter»). «Стежити» is not on this surface: it lives on `/p/{slug}` and `/s/{slug}`. **Booking ≠ payment** (presence constitutes the act): «Записатися» creates a Booking; the pay-timing choice is **on screen from the start** — **візит з абонемента / оплатити зараз / оплатити після**, whichever the studio can honour — and the dock key stays «Записатися», so a booking is one tap and an online payment one more. **From registration the student is a trust actor**: the cancel step warns that cancelling without a reason may affect trust and requires one, and the warning names where that reason is KEPT rather than a message it sends. It offers **no** notify-the-teacher control — removed by #3683 as consent for a delivery that did not exist, and kept out by owner ruling 2026-08-27 (#4496) now that the delivery does: `BookingHostCancellationNotificationHandler` (#3871) is the studio's only signal that a seat came back, so a switch on it would not withhold a courtesy, it would hide the cancellation from the studio. States: free → Записатися · booked → Оплатити/Скасувати · full → waitlist.
- **Membership purchase** (`pages/s/[Slug]/buy/[PlanId]/mockup.html`, #3730): the storefront twin of *Event detail + registration*, for the thing a studio actually lives on. A plan card (name · terms · price) → one key «Придбати» → the same PayRedirect / resume-on-reload / Returned state machine the booking page runs. **Terms are read once and frozen** — the card states what the client is buying and the purchase carries that snapshot to settlement, so a re-price mid-checkout cannot change what they agreed to (`MembershipPurchase.Request`). Unlike booking, **there is no un-paid resting state**: a booking without payment is still a seat, a membership without payment is nothing, so the purchase stays `Requested` and the membership does not exist until money lands. The offer itself is **not** a route — it is the front door's Абонементи region (§6).
- **Payment & accept**: studio client payment, **separate from platform billing** (platform holds no funds — records a fact). Student pays **now (card)** or **after (terminal/cash)**; payment is not required to book. Host accepts via **Термінал (POS) / Онлайн-посилання / Готівка** (recorded-fact) → проведено. **Refund** only for a completed payment, with a reason, same method. UAH (kopecks storage); status = dot+text.
- **§8a-DEC-094 — who the seller is (#4553).** *Event detail + registration*'s booking step and *Payment & accept* both name a payer and an amount but neither names a **seller**: DEC-094 rule 6 makes the event's OWNER the seller of record, never the venue and never FlowOS — each owner connects their own payment-provider credential, and that owner's public offer and ПРРО obligation apply to the charge, not FlowOS's own subscription offer (`pages/pricing/spec.md`). Today every event's owner is the studio (no temporary-host-role grant exists yet — DEC-094 rule 2), so this resolves to the studio for every booking that ships; the create-event canon (`pages/admin/schedule/new/spec.md`) is where the owner actually resolves, and the booking page's own spec carries the full statement. Rule 5 (hall rent) has **no UI surface** — stated, not left open, in `blueprints/calendar-hoteling-spec.md`'s scope note.
- **Closing form** (`pages/me/close/[OccurrenceId]`, redirect from `/me/reflection`; #3144; **replaced by the sheet «Як пройшло?» — D20, DEC-245**): the single post-class visit where a participant **confirms they were there AND moves trust**. Reached after the class is sealed (auto-seal on the clock, #3142), inside the ~24h window. An **event recap window** (time · teacher · space · «Присутні», with the event photo) → **two gates, in order**: (1) **presence** — «Ви були на цьому занятті?» (retroactive self-attest). **Shown only when presence is the participant's to settle** (a Pending part, or a **timeout**-recorded non-fulfilment); **skipped straight to trust when the host already recorded them present** — the host is the arbiter (Danylo 2026-07-21). Self-attest raises only a timeout non-fulfilment, never a host-recorded absence. Declining ends the visit — **no trust on a class you were not at**. (2) **trust** — reached after presence is settled present: an **unobtrusive** «Чи змінила ця подія вашу довіру?» → only after «Так», a per-role choice **«Зміцнила / Послабила»** on the triad edges (→ teacher, → space/host; **never** student↔student). Direction only — weight is system config. **Never numeric, never stars/reviews, one-sided & private** (recipient never sees it). Neutral = not answering. Supersedes the reflection-only surface this section named before #3144 (presence was assumed settled by the host beforehand); it is now settled here.
- **Content Hub management** (`pages/practitioner/content/mockup.html`): role-specific (teacher and above). **Its entry point is the «Сторінки» feed cell, subject chosen by the ACTIVE FACET (Host → the studio's tenant pages, Teacher → the actor's own platform pages) — resolved in FlowOS#5013 after the route sat unreachable in-product; Host ⟺ has a tenant, so the facet rule orphans no one.** This bullet said "via gear → «Контент-хаб»" until then, which contradicted §5a *in this same file* («Контент-хаб is removed from settings — it's a content destination, not a setting»); #2132 removed the gear entry and nothing replaced it. Self-presentation; optional assist (templates/hints). Pages list (status Чернетка/Опубліковано/Архів) → **block editor** (editing-surface §4a: ordered blocks Heading·Text·CTA·Embed·Image·Gallery + «Додати блок» bottom-sheet) + slug (change = URL-change warning) + **edit-live** notice (no draft-of-published). Web master-detail. Not a feed. **Admin's own editor** (`pages/admin/content/[Id]/mockup.html`) folds an **SEO preview** (`SeoPreviewCard`, #2270) into the SEO fields disclosure — a Google-style search-result + social-share-card rendering that mirrors the public page's real MetaTitle/MetaDescription/OgImageUrl fallback logic, updating on field commit (not per-keystroke), edit-only (not on the create route, which has no SEO fields yet).
- **Host calendar** (`pages/calendar/mockup.html`): host-scoped FlowCalendar — **space/staff filter**; day grouped **by space**; web day-detail = **per-space timetable lanes** (time · discipline · instructor). Sees studio load + who teaches where.
- **CRM client card**: the studio's record of a person (where «Учні» leads). Header + stat strip + **FlowPlate actions on top** (Написати · Записати ▸ Заняття/Навчання · Оплата ▸ Внести/Абонемент/Чек — grouped by intent, #6433; `components/CrmClientDetail/`) + line-row sections (membership · activity · contact · **private note**). **Довіра is never shown.** Web master-detail.
- **Spaces** (was "Studio venues" — renamed per §6c B: one word, *простір*): the places a human is responsible for. List with **space photos** → editing-surface (photo «Замінити фото» + Назва + Місткість slider + Обладнання + **Локація** + **Дисципліни, які тут вітаються**) + contextual dock. A **teacher's own place** (a park, a rented room) is authored on the same surface — it is a space with no studio behind it, not a lesser thing. Feeds the space picker on session-create; capacity caps class capacity; the welcomed-discipline list produces a **mismatch hint** on session-create, never a blocked save (§6c C).
- **«Учні»**: a **relationship feed** (not a time-axis) — newest joiners on top; next action «Привітати»; welcomed sink with ✓.
- **Role profile hero** (`pages/me/profile/mockup.html` · `pages/practitioner/profile/mockup.html`, §5a): centred hero — nebula aura (discipline-colour radial clouds, blur), nebula avatar ring, name, role badge, discipline list; gallery drum. **No button row** — ratified #2131 (smith, 2026-07-07): the profile is identity + a role-scoped event list, not an action surface (the former per-role FlowPlate actions are retired). **Довіра never shown.** The authenticated surface is the ratified `pages/{me,practitioner}/profile`; the anonymous hosted surface (`/p/{slug}`, `/s/{slug}`) follows the same hero shape.
- **Content Hub hosted page** (`pages/p/[slug]/mockup.html`): anonymous render of a teacher's Content Hub content (`/p/{slug}`, LandingLayout). Same profile-hero shape + cross-navigation (teacher → studios; studio → teachers) + book action. Discovery graph entry point; see §6 — including the **edge table** that governs which links a storefront page owes its visitor. The studio-side `/s/{slug}` equivalent shipped in #3629 (`pages/s/[Slug]/mockup.html`).
- **Feed projections** (`pages/me/feed/mockup.html`): illustrates the projection contract — domain events (booking · payment · new-student · CRM) rendered as Стрічка cards in the z2 grid (Контекст · Суть · Подробиці), with «next move» assist actions. Modules are projection providers, not standalone screens (§6, §7).
- **Landing** (`pages/index/mockup.html`, Public-Marketing): hero = the **enlarged barrel** cycling the three-role promise (гостинність · знання · допитливість); a **zoomed/cropped event-wheel** block (focus card sharp, periphery blurred — studios/teachers showing through) + side text; a **per-role value** block; on narrow the wheel/devices collapse to one phone. **The top bar is not page-owned content and no longer lives here** — the wordmark, the nav links, the auth keys and the language switcher are all `LandingLayout`'s banner, shared with every public page (#3612, owner ruling 2026-08-05; see the `LandingLayout` note in §8). This bullet described that bar as the landing's own until then, which is exactly how `/` came to be the only public page with identity and a way home. What remains page-owned here is the hero downward.

- **Legal document** (`pages/privacy/mockup.html`, Public-Marketing): the platform's Privacy Policy and Terms of Service, served anonymously at the stable top-level routes **`/privacy`** and **`/terms`** on LandingLayout — one component, the route choosing the document. A **reading surface**: header (title + **version + effective date**) → sanitised Markdown body (`ContentMarkdown.ToSafeHtml`) → sibling-document link. No dock, no primary action. The copy is **platform-owned content** (`blueprints/privacy-consent-legal-ux.md`), never hard-coded in the component and never a resx string; it is a `LegalDocument` aggregate, distinct from the actor-scoped `PlatformContentPage` because a legal document is owned by the platform, addressed top-level, and **versioned** — consent is recorded against a version and a material change re-prompts. The version + effective date are therefore load-bearing, not decoration. Shipped for #3540, where the auth screen asserted acceptance of documents that existed nowhere in the product and the sentence was not even a link: **a consent sentence must link to something a user can read before accepting it.**

- **Legal document authoring** (`pages/platform/legal/mockup.html`, #3553): the authoring twin of the bullet above, at **`/platform/legal`** (+ `/platform/legal/{Id}`) — the in-product path to amend the two instruments, which until #3567 required editing a Markdown file and redeploying. Web master-detail, same shape as *Content Hub management*, and **not a feed cell**: `PlatformAdmin` is authorization, not a facet (DEC-075, #2583), so there is no ring to project a cell into — the case §6 reserves for stating a reason. A version ledger per kind (flat divided rows, status dot+text, version + effective date load-bearing, **a superseded row is still a link**) → a §4a form with a field pair per locale. The one inversion against *Content Hub management*: that surface edits a **live** page and warns about it; here **a published version is immutable** — its fields render read-only and fully readable, because editing text somebody consented to would silently rewrite what they agreed to. There is no «Зберегти» key (locale fields commit on blur) and amending is «+ Нова версія» → «Опублікувати», which supersedes. The permission-denied state says the platform, not the studio, owns these documents — it must not read as an error the user can fix, which is why the policy is evaluated in-page rather than as a route attribute (`pages/platform/legal/spec.md`).
- **Platform users — lookup and duplicate identities** (`pages/platform/users/mockup.html`, #5879 / epic #5878): at **`/platform/users`**, a **read-only** operator surface, same family and same reason as *Legal document authoring* — `PlatformAdmin` is authorization, not a facet (DEC-075), so there is no ring to project a cell into. One §4a line-field (phone, email or account key — submitted on Enter, **never per keystroke**, because every lookup is audited) over flat divided account rows, then an always-present «Дублікати» report (numbers held by more than one account; Telegram users with an ACTIVE platform binding under more than one actor). Each account row states facts in words — key shape, password, email, number confirmed, active Telegram bindings — and a tri-state emptiness indicator «Порожній» · «Має дані» · «Невідомо». **Unknown is not a claim:** «Порожній» is asserted only when every registered probe answered, every one returned zero, and a control run passed; otherwise it is «Невідомо» (own hollow dot). A failed duplicates report is an error state, never «дублікатів немає». Phone and Telegram id are masked; the raw lookup term is never written to the audit record. **Repair (#5975, DEC-136/DEC-137):** exactly two per-row actions, reached only from a duplicate group — «Об'єднати акаунти» (merge the phone pair into the phone-keyed account; DEC-137 withdrew the earlier retire-only rule the same day, so «Має дані» is no longer a refusal — the merge moves it. Disabled *with its reason* on «Невідомо», on a practitioner-profile conflict, or on a role/tenant-owner conflict; never offered on a guess) and «Відкликати Telegram-привʼязку». Both open one confirmation sheet (bottom sheet on a phone) with both accounts, what moves, **that a merge cannot be undone**, and a **required reason**; each writes one operator audit entry with per-module moved-row counts. No action dock, no delete (`pages/platform/users/spec.md` → *Repair actions*).
- **Platform studios — directory and studio detail** (`pages/platform/studios/mockup.html`, #5978 / parent #5965): at **`/platform/studios`** and **`/platform/studios/{StudioId}`**, a **read-only** operator surface, same family and reason as *Platform users* — `PlatformAdmin` is authorization, not a facet (DEC-075), so there is no ring. One §4a line-field (studio name, address or owner — submitted on Enter, **never per keystroke**) over flat divided studio rows **grouped by status** (Призупинені first, empty groups omitted; grouping, not filter pills). The detail is a heading over plain rows per section — status **with its history from the operator audit trail**, owners, subscription, client-payment connection, integrations, Telegram bot — each fetched from **its own module's** `PlatformAdmin/` query, so a failing section says «Не вдалося отримати» and never renders as empty or healthy. Health is only what was recorded («Збоїв не записано», not «працює»). **Read-audit is fail-closed** (ADR-0022): a search with a term and each opening write an entry before data is returned; a failed write shows no data. **Status actions (#5979):** the detail's Статус section carries inline text keys — «Призупинити» / «Відновити» / «Деактивувати», by state; a deactivated studio gets none and says why (the aggregate refuses to leave that state). No dock, no full-width key; the directory has no action at all. One confirmation surface (bottom sheet on a phone, centred dialog ≤ 640px from tablet) states what changes and what does not, takes a **required reason ≥ 10 characters** for suspend and deactivate (none for reactivate — the command carries none), and for the irreversible **deactivate** also the studio's name typed. The primary is destructive, never pre-focused, never the Enter default. The result line reports the status read back, never the click's intent; a repeat by a second operator says «змін немає». The status change and its audit entry are one transaction (`pages/platform/studios/spec.md` → *Status actions*).
- **Platform audit log — the operator trail, read** (`pages/platform/audit/mockup.html`, #5973 / epic #5961, ADR-0022): at **`/platform/audit`**, a **read-only** operator surface, same family and same reason as *Platform users* (`PlatformAdmin` is authorization, not a facet, DEC-075, so no ring to project a cell into). Flat divided rows, newest first: the action **in words** (a key the page has no phrase for shows as the raw key, never blank) and a studio-local time, then a facts line — **Оператор · Обʼєкт · Студія** — each fact a link that narrows the list to it, then the reason and, for a search, the term **as stored, i.e. already masked**. Filters are §4a line-fields (action · subject kind · period) applied by **one** key, never per change, because **viewing the log is itself audited** — the handler writes a `platform.audit.view` entry before it reads a row and, if that write fails, returns no data. **A truncated list says so:** the query fetches one row past the page, and that extra row is what says «далі є ще»; the last page says the list is **complete for these conditions**. Sentinel actors are words («Система»; an actor recorded only as a string is shown as recorded, «(до журналу)»). No subject person is resolved — the trail holds less personal data than what it audits and the page must not undo that. No edit, delete or export: the trail is append-only. A failed read is an error, a refused audit write is its own message, and neither is «записів немає».
- **Platform practitioners — directory** (`pages/platform/practitioners/mockup.html`, #5980 / parent #5966): at **`/platform/practitioners`**, a **read-only** operator surface, same family and reason as *Platform studios* (`PlatformAdmin` is authorization, not a facet, DEC-075, so no ring). One §4a line-field (name or public address — submitted on Enter, **never per keystroke**) over flat divided rows **grouped by status** (Призупинені first, empty groups omitted; grouping, not filter pills). A row is a public identity — name, `/p/{slug}`, status **in words** — and links to the public profile; a platform's own account is marked «службовий» rather than hidden, because the operator directory must show what the public one excludes. **No action, no dock:** DEC-139 §5 retires `PractitionerProfile.Suspend()` from the operator flow and the hide mechanism that replaces it is separate work. A search with a term writes an audit entry **before** rows are returned and a failed write shows no data; a failed read is an error, never «практиків немає» (`pages/platform/practitioners/spec.md`).
- **Platform metrics — aggregate counts, first graded-role page** (`pages/platform/metrics/mockup.html`, #5990 / parent #5970): at **`/platform/metrics`**, a **read-only** operator surface, same family and reason as *Platform studios* (`PlatformAdmin` is authorization, not a facet, DEC-075, so no ring). Flat divided rows grouped by section heading — studios by status and subscriptions by status (current-state `GROUP BY`, no window), new practitioners and the payment funnel (`EventRollup`/`PaymentFunnelRollup`, a fixed 30-day window, «дані станом на …» from `AnalyticsCursor.UpdatedAtUtc`). **Unknown is not zero**: a section whose read failed renders its own «Невідомо» row with Retry, never a silent 0 — the same mechanism as *Platform home*. **Gated at the graded `PlatformSupport` policy for the page and `PlatformAdmin` for the payment-funnel section alone** — the first `/platform/*` page to use the DEC-138 level policies rather than the flat `platform.admin` check, enforced at the client (a Support/Operator caller never receives the funnel data, not merely a UI that hides it) (`pages/platform/metrics/spec.md`).
- **Platform roles — who may act on the platform** (`pages/platform/roles/mockup.html`, #5977 / parent #5964, DEC-138): at **`/platform/roles`**, an operator surface, same family and reason as *Platform users* (`PlatformAdmin` is authorization, not a facet, DEC-075, so no ring). Flat divided rows, one **per role held** (a person still holding two roles from before the model was graded shows both): the person (email in full, else phone masked to its last four digits), the role **in words** — Підтримка · Оператор · Адміністратор · Власник — and, **only where the caller may act** (DEC-138 §4: Admin manages Support and Operator, Owner manages all), «Зняти роль». A row the caller may not act on carries no key and says so; **the last Owner's key is present but disabled with its reason** — never hidden, because a missing key reads as "not allowed" when the truth is "not yet". «Надати роль» is one §4a line-field (phone, email or account key, submitted, **never per keystroke**, every lookup audited) over at most five account rows, each with a role select limited to what the caller may grant; an account that already holds a role shows it instead of a select, because **a person holds exactly one** and changing it is a revoke and a grant. Both verbs open one confirmation sheet (bottom sheet on a phone) that names the person, the role and what changes, with a **required reason** — the confirming key stays disabled while it is empty. A failed read is an error and a refused audit write its own message, never «ролей немає»; the list is re-read from the store after every change. No action dock, no «change role», no BillingAdmin (`pages/platform/roles/spec.md`).
- **Platform notifications & SMS — cross-tenant operability** (`pages/platform/notifications/mockup.html`, #5988 / parent #5969): at **`/platform/notifications`**, a **read-only** operator surface gated at the graded `PlatformSupport` policy (DEC-138, same level `/platform/metrics` uses — #5990), not the flat `platform.admin` check the pages above this one ship with. Flat divided rows grouped by section heading — **delivery failures**, currently-`Failed` `NotificationRequest` rows over 30 days, grouped by **studio sub-heading** then channel + failure code, each row a count with no recipient, no template, no message body (a queue-list count, ADR-0022 §2: "not audited: queue lists that carry no personal data"); and **SMS**, the count of `PhoneVerificationCode` rows issued over the same window, across every purpose. **Unknown is not zero**: a section whose read failed renders its own «Невідомо» row with Retry, same mechanism as `/platform/metrics` and `/platform/home`. **SMS spend is a documented gap, not a fabricated number**: no code anywhere records a per-message cost, so the SMS section states plainly that spend is not tracked rather than inventing a price (`pages/platform/notifications/spec.md` → *Discrepancy*).
- **Platform outbox — stuck events, requeue** (`pages/platform/outbox/mockup.html`, #5987 / parent #5969,
  canon only, implementation not yet shipped): at **`/platform/outbox`**, an operator surface gated at the
  graded `PlatformSupport` policy for the list and `PlatformAdmin` for requeue (DEC-138, same
  read/act split `/platform/metrics`' payment-funnel section established). Flat divided rows grouped by
  `EventType`, most-attempts-first: a best-effort GUID-shaped subject id read out of the stored payload
  (never the raw payload, never a non-Guid field — see the spec's *What is rendered*), attempts over
  `MaxAttempts`, age and the last error. Tapping a row opens a subscriber sheet naming every handler a
  requeue would re-invoke, per the idempotency census in
  `docs/architecture/domain-event-outbox.md` (#6019/#6053/#6054, both shipped); **Requeue** lives only in
  that sheet, Admin only, no reason field — a requeue changes no one's access. Requeue is audited
  (`platform.outbox.requeue`); the list read is not (ADR-0022 §2, same reasoning
  `/platform/notifications` states). **Unknown is not zero**: a failed read renders «Невідомо» with
  Retry (`pages/platform/outbox/spec.md`).
- **Platform integrations — cross-tenant integration failures, worker heartbeats**
  (`pages/platform/integrations/mockup.html`, #5989 / parent #5969): at **`/platform/integrations`**, a
  **read-only** operator surface gated at the graded `PlatformSupport` policy (DEC-138, same level
  `/platform/notifications` uses). Flat divided rows grouped by section heading — **integration failures**,
  `IntegrationEventLog` rows with `ErrorCode != null` over 30 days, grouped by **studio sub-heading** then
  provider + error code, each row a count with no idempotency key, no free-text detail (a queue-list count,
  ADR-0022 §2); and **worker heartbeats**, every registered `PeriodicWorker`'s liveness in **this process**
  from `IWorkerHeartbeatRegistry.Snapshot()` — name, last-tick age, and a stale marker conveyed by icon and
  text, never colour alone. **The page states its environment by name** (`IHostEnvironment.EnvironmentName`)
  because the heartbeat section describes one process, not a fleet, and staging/production are separate
  machines (`AGENTS.md` → *Production*). **Unknown is not zero**: a section whose read failed renders its
  own «Невідомо» row with Retry, same mechanism as `/platform/metrics` and `/platform/notifications`.
  Deep telemetry stays in Grafana — this page links out rather than duplicating traces/logs
  (`pages/platform/integrations/spec.md`).
- **Platform home — work queues** (`pages/platform/home/mockup.html`, #5972 / epic #5878): at **`/platform`**, the one door into the operator surface and an **overview, not a workspace** — same family and same reason as *Platform users* (`PlatformAdmin` is authorization, not a facet, DEC-075, so no ring to project a cell into). Flat divided rows, one per work queue that **exists today**: the name, the count **in words** («відкритих: 3 · прострочених: 1», never a bare badge number), and a status dot + text — «Потребує уваги» · «Є що робити» · «Порожньо» · «Невідомо» (own hollow dot). The whole row is the link to the queue's page; nothing is done on this page, so there is no action dock. **Unknown is not zero, and absent is not zero:** a count that could not be computed renders «Невідомо» and degrades only its own row, and a queue whose feature is not built yet has **no row at all** — a «0» there would assert someone looked. «Прострочений» reads `PrivacyResponseDeadlines.FulfilmentPromise`, the constant the queue page and its escalation sweep already read, so the home and the queue cannot disagree. Below the queues, plain «Розділи» rows for non-queue platform pages; every platform page links back here, and `FlowAccountMenu`'s platform group collapses to the single entry «Платформа» (`pages/platform/home/spec.md`).

**Brand mark / favicon** (`components/FlowWordmark/brand/favicon/*`): the **triskelion** (triad — three roles, one flow; three eyes), **take-on-washi** with a dark pair; sizes 16/32/180/512 + transparent mark.

## 9. Themes, motion, accessibility

light + dark one law; one component per form-factor (overflow → bottom-sheet on mobile); `prefers-reduced-motion` → static; `prefers-contrast` → deepen tone, no lines. AA contrast on content/actions in both themes.

## 10. Enforcement

`tests/Architecture/.../Web/` guards the markup-checkable rules (auth chooser, touch targets, CSP). Shell/layout-law rules now guarded: **dock = 3** (`NavDockThreeKeysGuardTests` — exactly three keys to the canonical destinations) and **layout by CSS not C#** (`CanonNoIsMobileGuardTests` — no `if (IsMobile)` in `src/Web/**`). Still a **convention** (no guard yet): **navigation-toward**. A rule without a guard is a convention; mark it so.
