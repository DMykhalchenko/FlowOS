# Venues / halls (`/practitioner/venues`) — page spec

> **D28 (DEC-284, owner 2026-10-13):** step 5 shows the quota of halls for rent with «Без оренди»; the evening tariff is a window «від–до», counted by the rental step.

| field | value |
|---|---|
| **Route** | `/practitioner/venues` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/VenuesPage.razor` |
| **Layout** | `MainLayout` — the page declares its own `@layout`, outside the folder's `PractitionerGateLayout` discipline gate (#9075: hosting a place is not teaching) |
| **Auth** | auth (gate) — `AuthorizationPolicies.Practitioner` |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — card list + bottom-sheet form; at desktop width the list reflows into a responsive grid (page-canon §8 "Tenant-Desktop for a self-contained list/record surface", #4970) — no master-detail, no invented detail pane |
| **Board** | `canvas/Venues.html`, `canvas/VenuesEmpty.html`, `canvas/DeskVenues.html`, `canvas/HallRules.html`, `canvas/HallEvening.html`, `canvas/HallDay.html`, `canvas/AmenEdit.html`, `canvas/AmenDetail.html`, `canvas/AmenCustom.html`, `canvas/AmenTaxonomy.html` — via [`board-index.md`](../../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | none dedicated |
| **Status** | scaffolded — spec pending → this pass |

## The page by the boards — layers of #8392 (2026-10-26)

Boards `Venues` (390), `VenuesEmpty` and `DeskVenues` (1440), ratified in #8591. `Halls` / `DeskHalls` are the schedule's «Зали» of a space (D16-R1), not this route (owner 2026-10-26); the first plan of this issue (a day strip and time bars) was drawn from them and is cancelled. Three layers, each its own PR; the last one closes the issue.

- **1/3 — the edges (#8589, merged).** The content sits 16 px from the screen edge, as drawn: `main.flow-content` already insets every page by 16 px, so the page's own shell carries **no side padding**.
- **2/3 — the list, the title block, the empty state.** At 390 a flat divided row per hall (a 64 px thumb with a 12 px radius, name 15/600, «N місць» 13, the equipment line 12, the two 44 px keys); at 1024+ a three-column grid of cards (16 px gap, a 120 px photo on top, the block 1180 px at most). The title is 32 px Cormorant, the subtitle 13, «Додати» a 36 px pill; the eyebrow 11 px / 700 / 0.12em. With no halls the title block stands alone and «Додати приміщення» sits in the middle (`VenuesEmpty`). The seats read as «1 місце / 3 місця / 14 місць» (`Venues.Seats.*`).
- **3/3 — «Правила оренди».** The row under the list (`вручну · від 1 год`, the terms the studio sets for all halls) and its sheet `HallRules`; the edit and delete sheets have no boards and wait for the owner.

**«Правила оренди» (#8392 layer 7/8, `HallRulesSheet`).** The row under the list reads `вручну · від 1 год` and opens the sheet; `?rules` opens it too, and a link with no row of rules opens nothing. The row is absent while the studio has no row of its own — the wizard writes it with the first hall (DEC-381), so there is nothing to edit before that. The sheet edits the studio's ONE row (`HallId = null`) for every hall and keeps what it does not edit (hours, «Безкоштовно для», `IsRentable`): the two tiles open the stacked sheets `HallRulesPrice` (one key «Зберегти») and `HallEvening` («Від / До» as `FlowTimeField`, the evening price, «Вихідні — увесь день за вечірнім», the example line from the evening's own start); the confirmation is a segment, «Мінімум» and «Скасування без оплати» are `OptionPicker`s, «Свій розклад має пріоритет» a switch. Every «Зберегти» writes the whole row and reads it back. «Крок» is the domain's fixed 30 minutes, so it is a line of text with no chevron (the board draws one; there is nothing behind it). Boards `HallRules`, `HallEvening`, `HallRulesPrice`; a desktop board for these sheets does not exist, so at 1440 they are the same centred dialog every `FlowSheet` becomes.

## Purpose

**The places a human is responsible for** (page-canon §6c B, RES-005 — *"the person is responsible; the contribution is the space"*). A space carries a responsible human, a location, a capacity, and a **declared set of welcomed disciplines** — the host's statement of which practices belong there.

This is **not** "studio hall management". A studio hall is one kind of space — the kind that happens to sit inside a studio. A **teacher's own place** (a park, a rented room) is authored on this same surface and makes that teacher its **temporary host**: the same law, with no studio behind it. That is why the page belongs to the practitioner facet and not to `/admin`.

The welcomed-discipline list **conditions** the space; it does not police it. A class scheduled into a space that does not welcome its practice shows a **mismatch hint** on session-create — never a blocked save (page-canon §6c C, `docs/domain/place-characteristics-schema.md`: *"the system surfaces matches and mismatches; humans decide"*).

**Rename in flight:** canon retires the words *зал* / *venue* in favour of one word — **простір / space** (§6c B). The route, the page file and the code below still say `venues`/`Hall`; that is divergence, not law. Tracked in #2498.

**Entry point moved (#2564).** The calendar's `cal-nav-link` pill used to be the only in-app link to this route; it is retired (`docs/ui/pages/calendar/spec.md` — a category error, space authoring is not a scheduling question). The Settings ring's **«Простори»** category (`docs/ui/pages/admin/settings/spec.md`, page-canon §5a) is the new, documented entry point — the same "settings category as a link out to a dedicated management route" shape as «Роль і студії»'s Collaborations link (#2325). This page's own route, layout, and behaviour are unchanged; only who links to it changed.

**Instructors key repointed (#3335).** The hero's second action was «Додати інструктора» → `/practitioner/instructors/new` (the create form). It became **«Інструктори» → `/practitioner/instructors`** — the instructor roster (`docs/ui/pages/practitioner/instructors/spec.md`), which carries its own «Додати». This is symmetric with how halls are managed here (a management surface, then create from it), and it closed the #3335 loop where a created instructor was previously invisible because nothing listed instructors.

**Instructors moved out of the header (#5509).** The hero carries exactly one action now: **«Додати»** (create a space) — a page action on this page's own resource. «Інструктори» was sitting beside it at the same visual weight despite being a **navigation to a sibling surface**, not a thing this page does; that is the concrete form of the owner's "overloaded with controls" complaint (Telegram, 2026-09-09). It now renders as a plain text-and-chevron row (`ven-next`, deliberately unstyled as a button — no pill, no border, matching neither `.ven-add` nor the per-card icon buttons) below the spaces list, in the "what next" position rather than the header. Its role: **next step, not page action.** *(Superseded by #4764 below — the row is removed.)*

**Way back (#5596).** This route carried no way back at all — not even the generic public-page
header this facet's other authenticated surfaces lack too, since `PractitionerGateLayout` renders no
breadcrumb (page-canon §1 — "Header path / breadcrumb: removed"). On a phone the browser back
gesture was the only escape from a deep link. Page-canon §3 rules out a bare "← Назад": navigation
must move **toward a named destination**. The documented parent of this route is the Settings ring's
own «Простори» entry point (`docs/ui/pages/admin/settings/spec.md`, above) — so the fix is an eyebrow
link reading **"← Налаштування"** (reusing `Settings.Title`, not a new synonym), the same
named-destination-with-a-leading-arrow shape `PublicContentPage`'s tenant-name eyebrow already
established (`← @Page.TenantName`, #3720) for exactly this purpose: the arrow is the affordance that
makes the row read as a link rather than a static label, the name is what makes it correct navigation
rather than a bare back-arrow.

**Not the navdock (#5596, in reply to the issue's own DoD wording).** The issue asked for the back
affordance "placed per the navdock canon", citing #3353's contextual «Назад» on `EventDetail`'s
`ShellDockState` dock. That idiom is for a surface **drilled into** from a list the dock can spring
back to (a feed item opened as a detail, e.g.) — this route is a standalone destination reached from
the Settings ring or a bookmark/deep-link, not a state a dock is already tracking, so there is no
`ShellDockState` for a "← Налаштування" key to close back into. The eyebrow — a static, always-present
link rather than a dock key that only exists while something is open — is component-canon §6b's other
named shape, and the right one here.

**Facet-gated destination (#5596 review — flowos-devops, then Zenbook).** `VenuesPage` is reachable by
BOTH facets (`PractitionerOrHost`, the `Practitioner/_Imports.razor` folder default — a space is
authored by a studio host or by a teacher hosting their own place, per *Purpose* above), but
`/admin/settings` is `StudioStaff` (Host-only) and `/practitioner/settings` is `Practitioner`
(Teacher-only, `FlowOSAuthorizationPolicies.cs`) — each 403s the OTHER facet. A first pass picked
between only those two (Host active → `/admin/settings?active=spaces`, else →
`/practitioner/settings`), which flips the same defect onto a Host-only account: `MainLayout` restores
the stored facet asynchronously (#2583), so there is a genuine THIRD state — Active still `null` — in
which neither `IsActiveAsync` call is true yet, and the "else" branch pointed a not-yet-resolved Host
account at a Teacher-only route it does not hold. Live verification never caught this because the demo
account (`s7.host@demo.flowos.ua`) holds both facets. The fix mirrors `MainLayout.SettingsRouteFor`'s
own three-way switch: `IsActiveAsync(Teacher)` → `/practitioner/settings`, else `IsActiveAsync(Host)` →
`/admin/settings?active=spaces`, else (unresolved, or a facet this route's own policy would never admit)
→ `/me/settings` — `[Authorize]`, no role required, exactly the route `MainLayout` itself falls back to
for the same reason. Same visible copy, same leading-arrow shape, in all three cases.

**Header contents, and why each is there (#5509, +eyebrow #5596):**

| Element | Role | Why it's in the header |
|---|---|---|
| «← Налаштування» eyebrow | Toward-parent navigation | The route has no breadcrumb and no other way back to where it's entered from; names the actual parent (page-canon §3). |
| Title + subtitle | Identity | Names the surface. |
| «Додати» | Page action, primary | The one thing this page's own resource (a space) needs a header affordance for — creating one. |

**Control density, measured (#5509) — before any control moved:**

| Control | Scope |
|---|---|
| «Додати» (header) | per-page — creates a new space |
| Edit (per card) | per-row — opens the edit sheet for that space |
| Delete (per card) | per-row — opens the delete-confirm sheet for that space |
| «Інструктори» (below list) | navigation — leaves this page for a sibling surface |

So each space card carries exactly **two** per-row controls (edit, delete) — the density complaint is not about row clutter; the header was the overloaded element, mixing one page action with one navigation link at equal weight. Nothing is removed: «Інструктори» keeps its exact destination and label, only its position and visual weight change.

**Instructors row removed (#4764).** The «Інструктори» text-and-chevron row (#5509) is gone. It was the only in-app way to reach the roster, which is exactly why creating an instructor read as part of setting up a room (owner, 2026-09-06: «інструктор створюється там де створюється зал»). The roster's entry point is now the Settings ring's own **«Інструктори»** category (`docs/ui/pages/admin/settings/spec.md`), sibling to «Простори». This page carries spaces only and has no link to a sibling surface.

## After creating a hall (D52-C8, #8849; boards `VenuesCreated`, `DeskVenuesCreated`)

The flat form `/practitioner/venues/new` returns here as `?created=<hall id>` (a form it came from, such as the event form, takes the person back with `returnUrl`: the hall wizard leaves for it on «Створити» and «Скасувати», #10828 layer 6h). The hall's card is drawn with a take bar and tint on the phone's flat row and a 2 px take ring in the desktop grid (`.ven-card--created`), and one toast says «Створено · Відкрити»; «Відкрити» opens the hall's edit sheet.

## Component inventory

`FlowIcon` (add/settings/remove/image/save/close) · `FlowPlate` (wraps the create/edit sheet's Close/Save dock — the **only** place in this facet batch that already uses `FlowPlate`) · plain `<div class="ven-card">` cards (not `FlowFeedItem`) · native `<input type="range">` capacity slider · native `<InputFile>` photo uploader.

## Behaviour

Loads the tenant's halls on init. Each card shows a photo (or a placeholder icon), name, capacity, and equipment string. Edit/Delete are icon-only buttons per card. The create/edit sheet: photo upload (5 MB cap, client-side size check before reading into memory), name (required), capacity (1–500 range slider with marked steps), and a free-form equipment tag composer (Enter/comma commits a tag, chip removal via ×). Delete requires a confirmation sheet with an explicit warning that past-event hall references survive without a hall link.

## Required states (page-canon §8)

| State | Handling |
|---|---|
| initial loading | Two `ven-skel` skeleton blocks |
| empty data | "Залів ще немає." + a dedicated "Додати зал" CTA (distinct from the header's add button) |
| populated | Card grid |
| validation (client-side only) | Save button `disabled` while name is blank or capacity < 1 — no per-field inline validation messages, just a disabled affordance |
| mutation failure (domain) | `ven-notice role="alert"` inside the open sheet |
| mutation in-flight | Save/Delete buttons show "…" and disable |
| photo upload failure | `ven-notice` inline message ("couldn't upload photo, try another file") |

## Premises wizard (#7359, DEC-224, owner answers 2026-10-18)

Creating a premises is a five-step wizard on the shell of `FlowWizardShell` (#7317), a draft on every step (DEC-204; the boards draw no «Чернетка» key, so the dock has none — 5b-5), the last dock key «Створити». «Правила оренди» is the sheet that edits the same terms later.

| Step | Title | Writes |
|---|---|---|
| 1 | Ваше приміщення | kind, «Хто проводить заняття» (`PremisesKind`, `OperatingMode`, #7343) |
| 2 | Як вас знайти | logo, name, the address page with «вільна ✓», city (studio-wide) |
| 3 | Умови | amenities and nearby, two sets (`PlaceCharacteristics`, studio-wide) |
| 4 | Під час тривоги | shelter, rule, threshold (studio-wide) |
| 5 | Умови оренди | hourly model as a line, the quota row, hours, hour and evening price, «Безкоштовно для», confirmation, free cancellation |

**A second hall of the same studio (owner, #7359 Q1; DEC-229 item 9; owner 2026-10-18 11:05).** One address per space: a further hall takes the address, shelter and conditions of its space, so «Додати зал» shows **the hall step (name, capacity, photo; kind and mode read-only) and step 5**; steps 2–4 are not shown, and are edited in settings. A different address is a different space. A draft or a stale tab of the second hall therefore cannot rewrite the first hall's studio-wide data.

**Step 5 of «Додати зал» keeps only the hall's prices (#8392 layer 8/8, board `NewSpaceQuota`, DEC-381).** The rules — «Години для оренди», «Безкоштовно для», «Підтвердження», «Скасування без оплати» — are the studio row's, written once, so a hall's step 5 shows the model line, the quota row, the hour and evening price (the evening window is the studio's own, «Вечір · 19–23», and the default 18–22 only while the studio has no row), the row **«Правила оренди ›»** (`вручну · від 1 год`) and the caption without its «Змінити — Простір → Правила оренди» tail. The row leaves for `/practitioner/venues?rules=1` and keeps what was typed in the circuit exactly as «Активувати Pro» does; it is absent while the studio has no row of rules. A space's own step 5 (the «Новий простір» path, where the studio row is being made) keeps all four rules.

**«Години для оренди» (owner, B-2; the place is step 5 and «Правила оренди»).** The control is **presets**, not a free grid:

| Preset | Hours |
|---|---|
| «Щодня 8–22» | every day 08:00–22:00 |
| «Будні 9–21» | Monday to Friday 09:00–21:00, weekends not offered |
| «Свої» | opens seven rows, one per weekday, each with its own from–to |

A window does not cross midnight (B-2): a row's end is later than its start on the same day.

**The evening (DEC-284 D28-E1…E3).** In «Правила оренди» → «Вечір» the evening is a window «Від – До» (18:00–22:00 by default), counted by the 30-minute rental step at the tariff of each step's hour; «Вихідні — увесь день за вечірнім» is off by default. The domain part (`RentalTerms`) is built **before** the price row of the wizard; until it is, step 5 shows no evening row. The order is the domain first — a window instead of the single 17:00 threshold, with tests — and the UI after it (owner, 2026-10-18, DEC-368 item 28).

**Order of work.** (1) the platform fields of DEC-229 item 1 (#7343), (2) the evening window in `RentalTerms`, (3) the wizard in slices behind a default-off release flag, the price step last.

**Slices of steps 3–4 (owner, 2026-10-18 14:20, DEC-368).** «4a» the condition pills (D48, the top 8) → «4b» the detail sheet and «+ Додати своє» → «4c» «Поруч» → «4d» «Під час тривоги» (D16-S4). It is the order the work is built in, not a renumbering of the steps above; everything is behind `Release.Spaces.PremisesWizard`.

**«Додати зал» — the hall mode and the hall step (slice 5b-1, #8136).** The host takes a mode: `Space` (the five steps, mounted at `/practitioner/spaces/new`) or `Hall` — **two steps**: the hall step, then step 5. The hall mode is mounted at **`/practitioner/venues/new`** (#10644, slice 5b-5): «Додати зал» opens the two-step wizard (the flag `Release.Spaces.PremisesWizard` and the flat form are gone, layers 6g–6h of #10828). A form that sends the person there with a `returnUrl` (the create-class page's space-onboarding gate, #2763) gets them back: the wizard leaves for that address on «Створити» and «Скасувати», and the address rides in the draft across the detours to the rules and to the tariff; only an address of this app is followed (owner 2026-11-19, option Б). The extra address `/practitioner/spaces/new-hall` is removed — it had been linked from nowhere. The hall step asks **«Назва» (required), «Місткість» (1–500) and an optional photo** (the same `FlowUpload` + wide crop as the flat form; held in the host until «Створити»), and shows the space's **kind and mode as read-only lines** with the note that they belong to the space and change in its settings (#7343). The equipment line of the flat form is **not** on the hall step (the board has none); it is not lost — the hall's page edits it. Nothing is saved on this step: «Створити» of step 5 saves (slice 5b-5, below). The tenant is the viewer's claim, never a route or a form value.

**Step 5 «Умови оренди» — the first rows (slice 5b-2, #8140; board W3-03e / NewSpace5, NewSpaceQuota).** Top to bottom: **«Модель»** as a LINE — «Погодинна оренда · без комісії», no choice, no share or mixed option (D16-S5); in the **hall mode** the **quota row** «Залів для оренди · {N} з {M} · Pro — без ліміту», **absent for Pro** (the limit is null); **«Година»** and **«Вечір · 18–22»**, two price fields in whole hryvnias; and the caption «Викладач платить вам напряму. FlowOS не бере відсоток — лише тариф. Змінити — Простір → Правила оренди.». The evening window is shown as the default **18:00–22:00** and is not editable here — its editor is «Правила оренди» (DEC-284 D28-E1); «Години для оренди» (5b-3), «Безкоштовно для», the confirmation and the free cancellation (5b-4) and «Створити» (5b-5) are not on the step yet.

- **The quota row counts the hall being created.** `N = used + 1` (the studio's rentable halls, read for the viewer's own tenant through `IRentalTermsClient.GetQuotaAsync`, plus this one), `M` = the plan's limit. Past the limit it reads «{N} з {M} · понад ліміт» in the alert tone with the board's line (`NewSpaceQuota`): «Без Pro в оренду здається один зал — зараз це «{назва}». Активуйте Pro або створіть «{новий}» без оренди: свій розклад працює й так.» — the two names come from the data (the hall that is for rent now, `GetRentableHallIdsQuery` joined with the hall list; the hall being created). For a limit other than 1, or when a name cannot be read, the general text «Без Pro в оренду здається обмежена кількість залів ({M}). Активуйте Pro або створіть зал без оренди: свій розклад працює й так.» stays — a draft for the owner. The dock keys «Без оренди» / «Активувати Pro» that go with it are 5b-5 (below). A read that fails shows **no row**, never a made-up count.
- **The «Новий простір» path shows the same row (#8649, board `NewSpace5`; owner 2026-10-21: yes).** Its tenant does not exist and the signed-in studio's count would be the wrong one, so the row is the free plan's own limit (`PlanQuotaOptions.FreeRentableHalls`, read through `IPlanQuotaQuery.NewStudioLimit`) and the one hall being created: «Залів для оренди · 1 з 1 · Pro — без ліміту». It does not follow the viewer's plan — a new studio starts on the free one. A failed read shows no row.
- **Prices** are whole hryvnias, **at least 1 each** (a rentable hall must say what it costs — the domain's `rental_terms.rentable_needs_hour_price` — and the wizard asks for the evening too, so the line «Вечір» is never a silent zero), at most 1 000 000. They are held in the host until «Створити» as hryvnias and become kopecks only at the save.

**Step 5 — «Години для оренди» (slice 5b-3, #8146).** Under the model line and the quota row, **before the prices**: the control is the three **presets** the owner ruled (B-2), a segmented control — **«Щодня 8–22»** (every day 08:00–22:00), **«Будні 9–21»** (Monday to Friday 09:00–21:00, the weekend not offered) and **«Свої»**, which opens seven rows in the week's order, each with an open/closed key and a from–to (`FlowTimeField`, half-hour grid, the rental's own). **«Щодня 8–22» is selected when the step opens** (the blueprint's «the wizard pre-fills the hours», the owner's presets being the choices): a hall without hours is not rented, and the step must never hand «Створити» a hall nobody can request. Choosing «Свої» starts from the preset that was selected, so nothing typed is lost by looking. A span ends after it starts, on the same day (a window does not cross midnight — B-2; **24:00 is not offered**, the time field has no 24); at least one day must be open; a row that breaks this says so under itself and the hours are not valid.

**The evening follows the hours.** The domain refuses an evening that sticks out of the hours of ANY open day (`rental_terms.evening_outside_rental_hours`), and the default evening is 18–22 — so «Будні 9–21» cannot carry it. The label of the evening price therefore shows the default CLIPPED to the open days (`RentalTerms.EveningWindowWithin`: the latest open start, the earliest open end, inward onto the half-hour grid): «Вечір · 18–21» for «Будні 9–21». When the hours leave **no evening** (the hall closes before 18:00, or opens after 22:00) the evening price field is **not shown** and a line says why — «Години закінчуються до вечора — вечірньої ціни немає»; the finale (5b-5) then saves the evening price equal to the hour price over a window the hours contain, which changes nothing a teacher pays.

**Step 5 — «Безкоштовно для», the confirmation and the free cancellation (slice 5b-4, #8160; board NewSpace5).** After the hours and the prices, three rows. **«Безкоштовно для»** — the teachers who rent the hall free: the **multiple choice of `OptionPicker`** (boards `SelectPhoneMulti` on a phone, `SelectDesk` on a desktop, `PickerRules`; D47) — the picked colleagues are chips with × in the field (first name and the initial of the surname, «Марія Б.»), ticks in the list, «Готово» applies on a phone and «Скасувати» leaves it; empty reads **«за погодженням»**; at most 200 (`RentalTerms.MaxFreeForTeachers`, the picker's `MaxValues`). The candidates are **the studio's own collaborators**, read for the viewer's own tenant (`IHostLeaseClient.GetLeaseCandidatesAsync`, ADR-0014); with none, or when the read fails, the field is inert and says «за погодженням» — **never an invented list**. The «Новий простір» path has no tenant yet, so it shows the same inert field. The role under the name that `SelectPhoneMulti` draws («викладач» / «інструктор») is not shown: the lease candidates carry no role. **«Підтвердження броні»** — a segmented control «Автоматично | Вручну»; **«Вручну» is selected** (the domain's own default, `ConfirmationMode.Manual`: the host answers every request); «Автоматично» confirms a request that fits the hours and clashes with nothing, without the host; the one-line explanation under the control follows the choice. **«Скасування без оплати»** — whole hours before the rental inside which a cancellation is free, **0–720** (`RentalTerms.MaxFreeCancelHours`), **24 by default** (the board); a value outside says so under the field. The over-quota keys «Без оренди» / «Активувати Pro» are variants of «Створити» (5b-5, below).

**Step 3, «Черга відключень» (#10379 layer 3, DEC-409; board `AmenEditQueue`).** Under the condition pills, a row of 52 px: the label «Черга відключень», the hint «з сайту вашого обленерго; без черги графік світла не показуємо» and, on the right, a 64 px field with the chosen queue («3.1», or «не вказано») and a chevron. **Empty by default; drawn only when the typed city resolves to a region the platform reads (Київ, Дніпро, Одеса) and that region's schedule is held — no data, no field.** The flag `Release.Integrations.PowerSchedule` gates it. A tap opens a sheet of the region's queues in numeric order with «Не вказувати» on top, one tap chooses and closes — **the board draws the closed row only; the sheet is this slice's decision** (the vocabulary of the «Поруч» sheet) and awaits the owner's board. The queue is held in the host until «Створити» and saved with the space (`SetPlacePowerOutageQueueCommand`, in the same transaction as the conditions); a queue chosen for one city is **dropped** if the city is then changed to one that has no such queue. The key is the source's own (`GPV3.1`), shown without the prefix.

**Step 3, «Поруч» (slice 4c, #8128; D16-S3, board W3-03c / NewSpace3).** Under the condition pills of step 3 a second group «Поруч» — **two rows**, not pills: «Метро» and «Укриття». A row is a 52 px button: the label, its value on the right («400 м», «у дворі», or the hint «Не вказано» when empty) and a chevron. A tap opens a sheet, the same pattern as the hours sheet of a condition (D48-A3) — **nothing is set until «Готово»**, «Прибрати» clears a row that is set.

**Step 3, «Поруч» (slice 4c, #8128; narrowed by #8162, owner 2026-10-21; D16-S3, board W3-03c / NewSpace3).** Under the condition pills of step 3 a second group «Поруч» — **one row**, not pills: **«Метро»**. A row is a 52 px button: the label, its value on the right («400 м», or the hint «Не вказано» when empty) and a chevron. A tap opens a sheet, the same pattern as the hours sheet of a condition (D48-A3) — **nothing is set until «Готово»**, «Прибрати» clears a row that is set. The sheet asks **a distance in metres, 1–20 000** (the domain's, `PlaceNearby`, #7344). **«Укриття» is not a row here: the owner ruled it is entered ONCE, on step 4 «Під час тривоги» (D16-S4, minutes on foot, DEC-359)**, and «Поруч» takes only external places at input; the card's line «Поруч: укриття 3 хв · метро …» (D16-A1) is composed from both. **Parking is not a row either** — it is the D48 amenity «Парковка — безкоштовна / платна». Both rulings are DEC-371; the board's rows for them (W3-03c / NewSpace3) are superseded. «Поруч» is optional — an empty group is «no opinion», and «Далі» never waits for it. Held in the wizard host until «Створити»; saving is the finale's job (`SetPlaceNearbyCommand`). The board draws the rows and no sheet, so the sheet is **this slice's decision** (source: D48-A3, the same «tap → sheet» for a detail); the row «Під назвою на сторінці · до 2» that the board shows below them (D19-S3) is a separate slice and is not built here.

| Row | The sheet asks | Bound |
|---|---|---|
| Метро | a distance in metres | 1–20 000 (the domain's, `PlaceNearby`, #7344) |
| Укриття | one of three: «Відстань» (then the number), «У будівлі», «У дворі» — never both a word and a number | the same bound; the place word answers only for the shelter |

The shelter row says WHERE it is (a distance or a place word); its walking minutes and the alarm rule are step 4 (DEC-359). «Поруч» is optional — an empty group is «no opinion», and «Далі» never waits for it. Held in the wizard host until «Створити»; saving is the finale's job (`SetPlaceNearbyCommand`). The board draws the rows and no sheet, so the sheet is **this slice's decision** (source: D48-A3, the same «tap → sheet» for a detail). **The board's parking row is not built, by the owner's word (2026-10-20, DEC-371):** parking is the D48 amenity «Парковка — безкоштовна / платна», and «Поруч» holds only external places — the metro and the shelter; the row «Під назвою на сторінці · до 2» that the board shows below them (D19-S3) is a separate slice and is not built here.

**The texts «Свій розклад» / «Обидва» (owner, 2026-10-18 14:20).** The author's drafts go into the PR as a block «Тексти на погодження» and the owner edits them; until then the drafts stay behind the flag.

### «Створити» — two entries, what each saves, in which order, and what a failure leaves (#7359, owner rulings 2026-10-18)

**One wizard, two entries (owner 11:05).** «Новий простір» creates the **Tenant**, its first hall and the hall's `RentalTerms`; «Додати зал» creates **only a hall and its `RentalTerms`**. Replacing `/onboarding/host` is a separate, last slice behind the flag, as with the event wizard; the old onboarding lives until the new one is checked on staging. Steps 1–4 hold their values in the host until «Створити» (nothing is saved before it).

| | «Новий простір» | «Додати зал» |
|---|---|---|
| Steps | 1 «Ваше приміщення» · 2 «Як вас знайти» · 3 «Умови» · 4 «Під час тривоги» · 5 «Умови оренди» | the hall step — **name, capacity, photo**; kind and mode shown **read-only** (they belong to the space, #7343) — then 5 |
| Saves | the Tenant (name, page address, city), kind and mode, the conditions and shelter, the hall, the terms | the hall, the terms |
| Mounted at | its own entry (until it replaces `/onboarding/host`) | `/practitioner/venues/new` |

The Tenant is **new** in «Новий простір»: its name and page address are set when it is created (`Tenant.Create`), so there is no rename, no `ChangeSlug`, and no old address to redirect; the slug check of step 2 (`IsStudioSlugAvailableQuery`, #7999) is advisory and the unique index decides. There are no stored values to prefill or to restore. **A taken slug does not block «Далі»** (owner, 2026-10-18 14:20): the warning sits under the field (D45), and only at «Створити» does the error come back at the field, with a return to step 2. `Tenant.Rename` / `ChangeSlug` (#8020) belong to the «редагувати» entry only, so #8020 is **not a blocker of the final slice** (the owner's condition of 2026-10-18 21:40; the measurement is the paragraph above).

**A failure never undoes (owner 2026-10-22, DEC-376).** A server draft (DEC-204 item 7) is not built, and a rollback run from the Web layer across modules is not built either: everything the domain can refuse is **asked before the first write** (the same bounds the aggregates enforce: slug free, minutes 0–30, threshold 1–240, own conditions ≤ 10, the rentable-halls quota); a refusal creates nothing and the person returns to the step that owns the refused value. After the first write a failure of a later one leaves what was made without that part — a legal state, not damage: a space without halls is board `SpaceEmpty`, a hall without rent is board `NewSpaceNoRent`.

**What «Створити» writes (DEC-381, #8392 6/7).** The rules of renting live once, on the studio's row; a hall's row carries its two prices and whether it is for rent. So: a studio with no row of its own gets one from step 5 — its rules and prices, **not for rent itself** (a studio row that were would turn on every hall that has no row of its own, past the quota) — and the hall gets a row of its own **when it is for rent** (its prices and its rentability); a hall «Без оренди» follows the studio's row and gets none — the studio's row never makes a hall rentable. A studio that already has its row **keeps it**: in the hall mode the rows of step 5 that are rules («Години», «Безкоштовно для», «Підтвердження», «Скасування») are not written over the studio's row, and are edited in «Правила оренди». *Open — a board, not code:* the board `NewSpaceQuota` still draws those rules in the hall mode, where they now change nothing for a studio that has its row; the hall mode of step 5 wants a board with the prices only and a pointer to «Правила оренди».

**«Додати зал» (slice 5b-5, #8274, DEC-376).** The hall (Scheduling) and its terms (Leasing) are two stores. **Order:** (1) the terms are *checked* — `CheckNewHallRentalTermsQuery` builds them through the domain's factory for a hall that does not exist yet (every bound) and compares the plan's rentable-halls limit with the studio's count plus this hall; it writes nothing; a refusal **creates no hall** (board `NewSpaceError`: under the rows of step 5 a status line «Не вдалося створити зал. Нічого не збережено — спробуйте ще раз.» in the error tone, and the finish key reads «Спробувати ще»; any failure of the call is the same line); (2) the photo, if any, is uploaded and the hall is created; (3) the terms are saved with the hall's id. If another hall took the quota between (1) and (3), the hall stays and its terms are not saved — **«hall without rent»**, the state «Без оренди» already is, now reached without the person choosing it (board `NewSpaceNoRent`: the venues list shows once, above «Зали», «Зал створено. Оренду не ввімкнено: без Pro в оренду здається один зал.» with «Активувати Pro» — the second action of the board, «Правила оренди ›», leaves for the rules sheet (`/practitioner/venues?rules=1`, #8287) and is drawn only while the studio has a row of rules, no link to nowhere; for a reason other than the quota only «Зал створено.» is shown). **The dock:** `Назад · Створити` (no «Чернетка» — the premises boards draw none, on any step); over the limit (`N > M` on the quota row) `Без оренди · Активувати Pro` in place of those, nothing else. «Створити» is **offered only for a form the domain would not send back** (an hour price 1–1 000 000, an evening price empty or in range, valid hours, a free-cancel window 0–720) and a hall that was made is not made twice. «Без оренди» still saves an own terms row with `IsRentable = false` (a hall with no row follows the studio's default, which may be for rent) and needs no prices. «Активувати Pro» goes to the tariff (`/practitioner/settings`, board `Tariff`); **what was typed is kept in the circuit** (`PremisesWizardSession`) and put back when the wizard opens again, on step 5 with the quota read afresh — after the activation «Створити» is offered without «понад ліміт» (owner 2026-10-22). The outbox variant (a `HallCreated` handler in Leasing) is rejected in DEC-376: the wizard reads the terms back right after saving.

| # | Write | Module | Command (today) |
|---|---|---|---|
| 1 | the Tenant, kind and mode (**«Новий простір» only**) | Platform | **none for a person who already has an account** — see gaps |
| 2 | amenities, own conditions, shelter and rule (**«Новий простір» only**) | Platform | `SetPlaceAmenitiesCommand` |
| 3 | the hall (name, capacity, photo) | Scheduling | `CreateHallAsync` (`IHostCalendarClient`) |
| 4 | the terms of the hall | Leasing | `SetRentalTermsCommand` (checked before 3 by `CheckNewHallRentalTermsQuery`) |

**Gaps found while writing this — each needs a decision or a Task before «Створити» can be built:**

1. **No Application command creates a Tenant for an existing person.** `Tenant.Create` is called by registration, seeding and `StudioProvisioning`; `/onboarding/host` is what makes a space today. The «Новий простір» entry reuses what onboarding does, and has to settle **what the signed-in person's context is afterwards** (the `tenant_id` claim names one tenant).
   **Settled by the owner 2026-10-26 and built as layer 1/3 of #8552:** `HostProvisioning` (`src/Web/FlowOS.Web/Studios/`) is the one command both `/account/complete-host-onboarding` and the wizard's «Створити» call — the tenant with the address the person saw, kind and mode, address and city, disciplines, the first hall, the Host role and the `studio_name` claim. A taken address, an undefined kind or mode and a blank name are refused before the first write; the caller reissues the auth cookie (it holds the HTTP response). Until layers 2/3 and 3/3 land the wizard's finale and the replacement of `/onboarding/host` are not built.
2. **There is no way to remove a Tenant.** Platform offers `Suspend`, `Activate` and `Deactivate` to an operator only, so the undo of step 1 does not exist; a Tenant created by a failed «Створити» would stay. Either the creating command is atomic with its Platform writes (so a failure before step 3 leaves nothing), or a removal for an unreleased Tenant is added.
3. **The first hall's name, capacity and photo** — «Додати зал» has a place for them; «Новий простір» does not (the board's step 5 shows «Зал «Світло»» as if it already had a name). Recommendation: the first hall takes the name of the space, capacity is asked as one number, the photo is optional.
4. **The logo** commits on upload (`SetTenantLogoCommand`); held in the model until «Створити» (owner), a lost circuit means uploading again, with no orphan left in storage.
5. **What is built is the «Новий простір» path.** Steps 1–4 (#8004, #8011, #8016, #8018) and their components are that path, but the host is mounted on `/practitioner/venues/new`, which is «Додати зал». The host takes a mode (space or hall); `/practitioner/venues/new` shows the hall path, and the five-step path waits for its own entry.

   **Built as layer 2/3 of #8552 (owner 2026-10-26):** the five-step path has its entry (`/practitioner/spaces/new`, behind the flag), it opens for a person with no studio, and its «Створити» is `IPremisesSpaceCreator`: `HostProvisioning` lays the tenant (the address the person saw, kind and mode, city, Host role, claim) and the first hall; then the conditions with the shelter (`SetPlaceAmenitiesCommand`, the shelter as the one amenity `safety.shelter`), «Поруч» and the hall's `RentalTerms`. A taken address returns the person to step 2, where the check at the field says so; any other refusal is the board `NewSpaceError`, nothing saved; a failure after the first write leaves the space without that part (a hall without terms goes to the venues list, board `NewSpaceNoRent`). The circuit cannot reissue the auth cookie, so a created space leaves through `/account/refresh-claims`. A person who already has a studio is refused (`tenant.already_exists`): the claim names one tenant. The entry page `NewSpacePage` sits in `Components/Pages/Onboarding/` (namespace unchanged), not in `Practitioner/`: that folder gates every page on `PractitionerOrHost`, which a person with no studio does not satisfy (live: `/error/403`). **The folder's layout goes with its policy:** `_Imports.razor` also sets `@layout PractitionerGateLayout`, the gate that sends a teacher whose disciplines are not declared to `/settings?active=teach-disciplines`; the page now sits in the default layout, so that gate does not run on this route. That is intended — hosting a place is not teaching, and `/onboarding/host`, which this wizard replaces, never ran that gate either. **Atomicity (owner 2026-10-26, 1б):** the tenant, the person's tenant id, the Host role and claim, kind and mode, the address, the conditions with the shelter and «Поруч» are one Platform transaction (`HostProvisioning`); a taken address — asked up front or lost to `ix_tenants_slug` in a race — is `SlugTaken`; the first hall (Scheduling) and the terms (Leasing) are separate stores. The first hall takes the space's name and the default capacity (the board asks for neither).

## Rent for an existing hall (#13162, D16-S7, D16-M9; boards `VenuesEditRent`, `VenuesEditRentOn`, `VenuesEditRentMode`, `VenuesEditRentQuota`, `DeskVenuesEditRent`)

A hall made without rent stays «не здається» until its owner turns rent on **in the same sheet that edits the hall** — no other route.

- The sheet gains a block «Оренда» under the equipment: the switch «Здавати погодинно» (off for a hall that is not for rent, with one line saying what that means).
- **On:** the quota row «Залів для оренди · без підписки» (only when the plan has a limit, D16-M7; Pro has no row), the hour price and the evening price (whole hryvnias; the window shown is the studio's), and the row «Правила оренди ›» (the studio's rules, DEC-381 — the hall's sheet does not repeat them). The caption of D16-S5 stays: «Викладач платить вам напряму. FlowOS не бере відсоток — лише тариф.»
- **First turn-on, a space with no rental rules yet (board `VenuesEditRentFirst`):** the prices are empty and «Зберегти» is disabled (dashed, never `opacity`) with the reason in words «Вкажіть ціну години, щоб зберегти.» The hall gets the wizard's defaults — hours every day, confirmation by hand, free cancel 24 h, minimum 1 hour — and the studio's rules row is written with it (it never makes a hall rentable itself, DEC-381), so the hall is offered in «Знайти зал» at once. The sheet has no row «Правила оренди ›» yet (there is nothing to open); a caption says what the hall gets and that the rules are edited from the page's row «Правила оренди» afterwards. An empty evening price is the hour price, as in the wizard.
- **Mode (D16-M9):** in a space whose mode is «Свій розклад», turning rent on makes the mode «Обидва»; the sheet says so under the switch before it is saved. In «Оренда погодинно» and «Обидва» nothing changes, and turning rent off never changes the mode.
- **Limit reached (D16-M7):** the switch is disabled (dashed, never `opacity`), the reason is in words (the rented hall is named), and «Активувати Pro ›» leads to the tariff. The server still refuses a turn-on past the limit.
- **Desktop:** the hall edit is the right side panel of D52-D1; the one save key lives inside the panel.
- Not drawn, and not decided here: a rent chip on the hall card of this page; what happens to a confirmed rental when rent is turned off (the set-terms command does not touch existing rental requests).

## Discrepancies / backlog

**Canon (§6c) vs code — the space half is entirely unbuilt (#2498):**

- **No welcomed disciplines.** `Hall` is (Name, Capacity, Equipment, PhotoUrl) — it carries no disciplines at all. The only place disciplines reach a "space" today is `PlaceCharacteristics`, which is keyed by `TenantId` **alone** (no `Id`) — one implicit space per studio. So a studio literally **cannot** express "hall A is for yoga, hall B is for capoeira". This is the gap that makes the whole chain (discipline → space → event) impossible to state, and it is why the canon's welcomed-discipline field has no code behind it.
- **No location.** A hall has no coordinates; `Tenant` carries free-text street/city strings and nothing more. A park therefore cannot exist: it is a place that is *only* a location.
- **No teacher-authored space.** A teacher cannot register their own place. The temporary-host primitive exists (`HostFacetActivation`, with a `Location`) but it is a per-event trust activation, never linked to a slot and never discoverable — so the teacher's park is invisible to everyone.
- **The place never reaches the feed.** `IEventFeedItem.Location` is hardcoded to `null` — every event in the feed happens *nowhere*.

**Existing UI backlog:**

- **Ratified dock language across both sheets (#2942):** BOTH the create/edit sheet (Close/Save) and the delete-confirmation sheet (Cancel/Delete) now wrap their actions in the same `FlowPlate` (`ven-dock`) with `ven-dk-btn` keys — the delete-confirm used to be plain plate-less `<button>`s. Destructive key = `ven-dk-btn--danger` (`--ouchre-ink` on its own `--ouchre` plane, matching the canon danger key of §4a — it carried the `--fire` element tone until #3595, which is a *discipline identity* colour and 3.52:1 as text on paper in light), same dock shape as `--save`. **Remaining minor divergence:** the per-card Edit/Delete **icon** buttons (`ven-card-btn`) are still plain icon `<button>`s (they carry hover/focus states but no plate) — left as-is (inline card affordances, not a dock); align if/when a canonical card-action pattern lands. This page stays the internal dock-language reference for the facet.
- No per-field validation messages (name/capacity) — only a disabled submit button communicates the requirement, which doesn't tell the user *why* until they guess.
- Equipment is a raw comma-joined string round-tripped through the API (`Client.CreateHallAsync(..., equipment, ...)`), not a structured list — tag parsing/serialization happens entirely client-side on every load/save.

**Back-link target unified (#6951, epic #6941).** The eyebrow's three-way facet switch above (Teacher → `/practitioner/settings`, Host → `/admin/settings?active=spaces`, unresolved → `/me/settings`) existed only because the three settings rings 403'd each other's facet. With the one `/settings` tree (`docs/ui/pages/settings/spec.md`) there is nothing to choose between: the eyebrow is **`/settings?active=rooms`** for the Host facet (the «Приміщення» category, #7052) and plain **`/settings`** for anyone else, including the window before the facet resolves — no role-specific route left to 403 on.

**Entry point is now a card grid; `?edit=` deep link (#7063, epic #6941).** The settings category «Приміщення» (`?active=rooms`) is no longer a single link-out row — `RoomsSettingsBody` (`docs/ui/components/RoomsSettingsBody/spec.md`) lists the halls as cards with the one «Додати» action, and each card links here as **`/practitioner/venues?edit={hallId}`**. The page honours that parameter after the halls load: it opens the edit sheet for that hall. An id that matches no hall (deleted in another tab, or a stale link) opens the page with **no** sheet and no error. The parameter is read on **every** parameter change, not only at mount (#7074): while the page is mounted, a changed `?edit=` opens that hall's sheet; closing or saving the sheet **removes `edit` from the URL** (replacing the history entry), so reload or back does not reopen it. **A changed `?edit=` never discards typing (#7112):** while the sheet is open and its form differs from the hall it was opened on (name, capacity, tags, a tag being typed, or a picked photo), a `?edit=` naming a *different* hall is ignored and the URL is put back on the hall being edited (replacing the entry); a clean form switches to the new hall; the same hall is a no-op. Closing or saving the sheet lifts the guard. Loads are sequenced — a double-clicked Retry, or a Retry racing the reload after a save, lets only the newest load write the list, so it is never duplicated or half-filled. A failed hall load, or a signed-in user with no tenant, shows the shared retry error state (`FlowErrorState`, «Не вдалося завантажити приміщення») and is logged — never the empty state, which means «no halls». The page's own title, subtitle, empty state, delete confirmation and the hall create form read **«Приміщення»** (the lexical part of #6943 — «Кімнати» — superseded by #7052, owner 2026-10-06).

**Remaining «кімнат…» strings (#7063 — recorded, not changed).** The class create/edit forms, the «Мої кімнати» (collaborations) surfaces and `PublicResource` still say «кімната/кімнат…». They are a separate, gender- and case-bearing replace across ~30 strings (e.g. «Оберіть кімнату» → «Оберіть приміщення» changes the noun's gender in the sentence) and sit on surfaces this task does not touch, so they are left for their own change rather than half-renamed here.

## The head stays, the rows scroll (#9462, page-canon §2)

A list page on the shared mechanism: the way back and the hero (title, subtitle, «Додати») stay under the app header; the rent notice and the halls are the one scroller (`flow-list-scroll`). The column keeps the position it had (16 / 70 on a phone, 78 from 768).
