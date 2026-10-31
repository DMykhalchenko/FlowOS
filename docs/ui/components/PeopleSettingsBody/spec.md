# PeopleSettingsBody — spec

> **D28 (DEC-283, owner 2026-10-13):** the student's lens is replaced by «Мої викладачі» (Меню → Моє); «Люди» stays for a teacher and a space.
> **#7501:** the student lens (the **Student** row of *Lenses*, its header consent block and its teacher rows with «Закрити доступ») is retired when «Мої викладачі» ships — the new surface is specified in [`TeacherContactConsent`](../TeacherContactConsent/spec.md) → «Мої викладачі». The global consent control moves with it; the teacher and space lenses are unchanged.

| field | value |
|---|---|
| **Type** | `PeopleSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/PeopleSettingsBody.razor` · client `src/Web/FlowOS.Web/People/PeopleClient.cs` (`IPeopleClient`, ADR-0014 scope-isolated) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a (`AssistRow` — the shared row law) · §4a (settings: no page-level primary action, no dock) · §2 (`FlowSegmented`) · §6b (a row action that needs a step lives in a sheet body, never a nested sheet) |
| **Page canon** | [`../../pages/settings/spec.md`](../../pages/settings/spec.md) — the `people` category of the Викладач / Простір / Учень sections; page-canon §5a |
| **Domain design** | [`docs/architecture/domain/people-read-model-blueprint.md`](../../../architecture/domain/people-read-model-blueprint.md) · DEC-162 (placement + rulings) · DEC-097 (chain vs edge) · DEC-153 (contact disclosure) |
| **Retires** | `ClientRelationshipsSettingsBody` · `FollowersSettingsBody` · `TeacherChannelSettingsBody` — all three deleted (their specs with them); the consent control lives on as [`TeacherContactConsent`](../TeacherContactConsent/spec.md) |
| **Primitives** | `AssistRow` · `FlowSegmented` · `FlowIcon` · `FlowAvatar` · `FlowEmptyState` / `FlowErrorState` · `FlowSkeleton` |
| **Board** | `canvas/Access.html`, `canvas/AccessSheet.html`, `canvas/DeskSettings.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Issue** | #6950 (refined by #7056: student lens; #7154: teacher lens — filter key, badges, inline row actions) · parent epic #6941 · domain design #6949 · spec table #6942 |
| **Status** | **all three lenses built (#6950)**; two Space items are deferred — see *Delivery order* step 3. |

## Purpose

**One list of the people who stand in a relationship to me, seen from my own seat** (blueprint, *Organising principle*), with filters, indicators and a per-row actions menu. It replaces three
categories that each showed one slice of it: «Клієнти» (teacher), «Підписники» (teacher and student) and «Канал вчителя» (student).

Reached at `/settings?active=<id>` — a separate category **inside each role section** (owner ruling 1, DEC-162): Викладач → **Контакти** (#7124: the tab label only — the teacher lens is still this component), Простір → Люди, Учень → **Викладачі** (#7118: the student's tab names who is in it — teachers only; the space tab stays «Люди»). Never in «Акаунт». The tree's ids are unique across sections, so the three carry the facet prefix: **`teacher-people`** and **`student-people`** (built), **`space-people`** (built). One component, `Lens="Teacher|Student|Space"`; the Space lens takes the active `Tenant` as a parameter, like the other Space bodies. The old `?active=people` shorthand never existed in code.
«Мої вчителі» / «Мої студії» (outbound follows) stay where they are; they are *who I follow*, this is *who relates to me*.

## Archetype call — Settings category, not a feed cell

Measured against page-canon §6 (a management list is a feed cell) and kept as a Settings category for the reasons ClientRelationshipsSettingsBody recorded, plus one new:
the feed cell «Клієнти» (#2540) stays a **time-axis** feed (owner ruling 2, DEC-162); «Люди» is the **management** list, the all-time set with block / hide / sever. Two views of one fact base, deliberately not merged.
«Люди» matches that cell's «Активні | Усі» sub-view (#6596) so a person who knows one finds the other.

## Lenses — one at a time, never merged

The active facet picks the lens. A person who is both Host and Teacher sees one at a time (blueprint, *Lenses*).

| Lens | Section | Filters | Source of the rows |
|---|---|---|---|
| **Teacher** | Викладач | Клієнти · Учні · Підписники, state: Усі · Приховані · Заблоковані | `TeacherClientAct` chain · `TeacherStudentEdge` · `FollowEdge` · `FollowBlock` |
| **Space** | Простір | Клієнти · Підписники | CRM `Client` (+ membership indicator) · `FollowEdge` on the studio |
| **Student** | Учень | none — teachers only, no filter row (#7056) | `TeacherStudentEdge` (channel open) |

No response mixes tenant and platform sides (PEOPLE-001): the Teacher/Student lenses are keyed only by the claim's `PlatformActorId`, the Space lens only by the active `TenantId` + Host facet. Nothing from a URL.

## Layout (390 px first)

1. **Header block (Student lens only)** — the student's contact-disclosure consent control (two always-visible phone / e-mail fields with an inline «Взяти з профілю» / «Видалити», [`TeacherContactConsent`](../TeacherContactConsent/spec.md), DEC-153 piece 1 as amended by DEC-170, owner ruling 5). Per-STUDENT, not per-row, so it sits above the list. **Below it, a caption — «Викладачі, з якими встановлено зв'язок» (`People.Teachers.Caption`) — heads the teacher list (#7152); shown with the list, not over the empty state**, whose own title already says it.
2. **Filter row (Teacher and Space lenses; the Student lens has none, #7056)** — ONE control at a time, never two stacked (#7154). The main axis is the relation `FlowSegmented` with a count in each label («Клієнти 14»). Beside it, at its left edge, the **filter key** — the feed's period key (`FlowFeedToolbar` spec, #6382 B): `filter` icon, Medium tier, 44px, `aria-expanded`, accessible name «Фільтр: ⟨поточний⟩». Teacher lens only: the key opens the **state** `FlowSegmented` («Усі · Приховані · Заблоковані») **in the same slot**; choosing a state closes it back to the relation axis. **While a state other than «Усі» is chosen the key is lit** (`--take-ink` + a 6px dot, shape as well as colour) and the relation segment shows nothing selected. The Space lens has no state, hence no key. The key is mirrored in this component's scoped CSS (`ppl-filter-key`) rather than shared — scoped CSS cannot be shared, the same reason `ppl-ch` mirrors `ns-ch` — and it must stay visually identical to `ftb-period-key`. Never a filled pill (§2). *Open question 1.* **The two controls are one filter, not two:** «Приховані» and «Заблоковані» each name a set of their own (a blocked actor who severed their follow has no relation left), so while one is chosen the relation segment shows **nothing selected — no ticked item and no underline** (#7124: `FlowSegmented` hides its sliding line when `ActiveIndex` is outside the items), and tapping it returns the state to «Усі». Intersecting them would make «Учні + Приховані» a permanently empty combination. **The count is part of the label and sits on the text baseline** (#7154: it was raised like a superscript).
3. **Assist rows (Teacher lens only)** — directly under the filter row and **above** the list: «Запросити учня» → `/practitioner/students/invite`, «Співпраці» → `/practitioner/collaborations` (#7154; blueprint, *Kept UI*). They are what you do about the list, so they come before it and do not move as it grows or pages.
4. **List** — one `AssistRow` per person. Server-side paged; a trailing «Показати ще» row, not infinite scroll, so the list stays a finite, countable object.

No dock and no page-level primary action (§4a): every row's menu is self-contained.

## Row content

`AssistRow`, the disc carries the person's picture, else their initial, else the strongest-relation icon (`clients` · `role-teacher` · `followers`) for a nameless row.

- **Title** — the person's name **from the row's own source** (PEOPLE-003). A person who is both Client and Student of the same teacher: `StudentProfile.DisplayName`, else the chain label (ruling 7); teacher's private view only. A chain client with no label keeps the #4577 fallback «N контактів від ⟨дата⟩».
- **Avatar (#7154)** — the person's picture in the row's disc (`AssistRow.ImageSrc`, the #7149 shape) when they have one; **otherwise the first letter of their name** (`AssistRow.Initial`, serif, uppercased) — a person with no photo is told by their initial, not by a generic relation icon. A row with no name at all («14 контактів з …», «Невідомо») keeps the relation icon: its first character is a digit, not a person. `PeopleRowDto.AvatarUrl` is filled for every row source that has a platform actor: the two person lenses through `ResolveNamesAsync` (one `GetManyAsync` for the visible page), and the Space lens for CRM clients with a linked account through the same lookup the «Клієнти» feed cell already makes (`ClientsFeedSource`). A walk-in with no account has no actor and shows the initial. The `null` in `Accumulator.ToRow` is a placeholder `ResolveNamesAsync` overwrites.
- **Badges, not a dot-separated line (#7154)** — relation, state and channel are `ctxbadge` pills (the §4a global class the security page uses, #7147/#7148), wrapping under the detail line in the row's detail slot (left-aligned: the right edge belongs to the ⋯, and three pills do not fit beside it at 390px — the issue's «optionally right-aligned» is not taken), at most three: relation («Клієнт» · «Учень» · «Підписник») · state («Приховано» · «Заблоковано» · «Неактивний» · «Не привʼязано») · channel («Можете звʼязатися»). Muted tone (`ppl-badge--muted`: outline, no fill) for the relation, so the stateful ones carry the colour. Each badge is icon-less text — never colour alone. «Абонемент ⟨план⟩ до ⟨дата⟩» (Space lens) stays an eyebrow, it is a sentence.
- **Detail** — the second line tells the teacher something (#7154): «У вас з ⟨дата⟩» and, only when it differs from the start day, «· востаннє ⟨дата⟩» (an absolute date: the app has no relative-time formatter, and a «3 дні тому» that is wrong by midnight is worse than a date). No contact data in rows (PEOPLE-002): phone / e-mail appear only through the gated `StudentDetail` read.
- **Channel wording (#7154, DEC-153).** `IsChannelOpen` means the **teacher** may reach the student and read the contact the student chose to disclose — the right runs *from the student to the teacher*. So the teacher's badge says what the teacher may do — «Можете звʼязатися» — and the student's card says what the teacher may do to *them* — «Може писати вам». The issue's two proposals («Може писати вам» / «Має доступ до ваших контактів») each read in the wrong direction for the teacher's own list. *Wording confirmed by the owner (#7158).*
- **Vocabulary (#7158): «канал» is a domain term, never a UI word.** `IsChannelOpen`, `RevokeChannel`, `TeacherChannel*` and DEC-153's «channel» stay in code and decisions. What a person reads: the student's right → **«доступ до контактів»** (action «Закрити доступ», confirm «Закрити доступ до ваших контактів?»; StudentDetail row «Доступ до контактів»); where a notification is delivered → **«спосіб сповіщення»** (Telegram, Email stay named). A new string must not reintroduce «канал».
- **Student lens card (#7118).** The same item as a «Сповіщення» row — `AssistRow` with the indicators in the detail slot (dot + text, the `ns-ch` shape; scoped CSS cannot be shared, so `ppl-ch` mirrors it) and the ⋯ trailing: **name**, indicator «Може писати вам», action «Закрити доступ». No relation detail line (every row is a teacher). No new component.
- **Trailing** — a ⋯ icon button, 44 × 44 hit area, `aria-label` «Дії для ⟨ім'я⟩», `aria-expanded` + `aria-controls` the row's own actions region (#7154: it opens a collapse, not a dialog). No inline checkbox any more: the old per-row hide toggle becomes a menu action.

## Row actions — an inline collapse (#7154)

The server computes the allowed set per row (`PersonAction`, blueprint) and the row draws only that set — an action that does not apply is absent, not disabled. **The actions open in place, under the row** (owner proposal (b), assumed pending confirmation: a collapse keeps the list where it is, and it is the shape the CRM client detail already uses): the ⋯ toggles a region of full-width `FlowButton`s, one per action, **only one row open at a time**, the open row's ⋯ marked `aria-expanded`. A row action that needs a second step (a confirm) shows it **in the same region** — the region swaps to the confirm text and its «Скасувати» / destructive pair; nothing opens a second surface. This retires the `ppl-sheet` bottom sheet and its popover: no modal for a handful of buttons. A completed action closes the region; an error keeps it closed and says so in the inline `role="alert"` line (States), as before. Alternative (a) — the canon sheet with master-detail — is rejected unless the owner says otherwise: it hides the list the action is about.

| Action | Filter / lens | Handler it delegates to (PEOPLE-004) | Confirm |
|---|---|---|---|
| Приховати / Показати | Teacher · Клієнти (chain clients only, ruling 8) | `SetTeacherClientVisibilityHandler` | no — reversible, instant |
| Заблокувати підписника / Розблокувати | Teacher · Підписники, Заблоковані · Student · Підписники | `BlockFollowerHandler` / `UnblockFollowerHandler` | block: yes — «більше не бачитиме ваших подій»; unblock: no |
| Закрити доступ | Student · Вчителі | `RevokeChannel` (one-way) | yes — one-way door, states there is no way back |
| Видалити з учнів | Teacher · Учні (edge-only students) | `SeverTeacherEdgeHandler` | yes |
| Деактивувати / Активувати · Заблокувати клієнта | Space · Клієнти | CRM `Client` commands | block: yes |
| Відкрити | any row with a detail | opens the existing `*Detail` sheet | — |

**Three blocks, never collapsed (PEOPLE-005):** «Заблокувати підписника» (stops a follower), «Заблокувати клієнта» (CRM) and «Закрити доступ» (student's own, one-way) are three distinct menu items with three distinct labels and three distinct confirm texts. A single «Заблокувати» is a defect.
Space · Підписники is **read-only** — a studio has no will and cannot block (ruling 4); until #7024 is decided it shows a **count only, no identities** (ruling 3).

«Заблоковані» sources rows from `FollowBlock` alone, so a blocked actor who later severed their `FollowEdge` is still findable and unblockable (blueprint, *What happens to FollowBlock*).

## States

| State | Shown |
|---|---|
| **Loading** | skeleton rows with `AssistRow`'s exact dimensions (zero layout shift), 150 ms show-delay |
| **Empty, student lens** | one short line, `FlowEmptyState` title only, no hint: «Немає викладачів, з якими встановлено зв'язок» (`People.Empty.Teachers.Title`, #7152; the hint key is deleted) |
| **Empty, per filter** | `FlowEmptyState` that names what creates the relationship — Клієнти: «з'являються після першого спільного заняття»; Учні: «запросіть учня» + link; Підписники: «підписник зʼявляється, коли хтось стежить за вами»; Заблоковані / Приховані: «немає». Never a bare «немає даних». |
| **Populated** | the row list above |
| **Error (load)** | `FlowErrorState` with retry; filters stay usable |
| **Action error** | inline `role="alert"` line above the list with the typed key's localised text (`follow.cannot_block_self`, `crm.client_blocked`, `relationships.no_client_relationship`, new `people.action_not_available`); the row is **not** optimistically changed — it updates only after the command succeeds |
| **Row busy** | the ⋯ of that row only is disabled (a set of in-flight ids), neighbours stay live |

## Links out — and the way back (#7154)

«Співпраці» opens `/practitioner/collaborations`, a page that used to be a dead end: no control led back to where the person came from. The collaborations page now carries a named toward-parent link «← Контакти» (page-canon §3: movement toward a named destination, not a «Назад» arrow; the same shape as `VenuesPage`'s «← Налаштування» eyebrow) to `/settings?active=teacher-people`. It is unconditional: the page is also reachable from the feed's assist row, but «Контакти» is the page's parent in the settings tree, and a link that returns to a stable parent is better than a browser-history guess. The collaborations page spec records the same change.

## Vocabulary

«Абонемент» = Membership (the indicator), never «підписка» (platform billing). «Підписник» = `FollowEdge` follower. «Учень» = `TeacherStudentEdge` target, not a Client. Interface words follow #6943 as amended by #7052 (Простір, Викладач — #7052 superseded #6943's Ведучий); no domain-type rename.

## Delivery order (inside #6950)

1. **Teacher lens — built.** Клієнти · Учні · Підписники · Приховані · Заблоковані; retired `ClientRelationshipsSettingsBody` (and `IClientRelationshipsClient`). The practitioner `followers` id now lands here; the *student's* `followers` category stays until step 2. «Учні» needed no new query: `GetNewStudentsForTeacherHandler` already returns edge facts (`EstablishedAt`, `IsChannelOpen`), called with an unbounded take because this is a management list, not a feed window. Names are resolved for the visible page only, never the whole list.
2. **Student lens — built; narrowed by #7056.** Teachers with an open channel only: **no «Підписники» filter, no state filter, no numeric count suffixes** — the student is not a publisher, so their followers are not theirs to manage here, and a one-item filter row is noise. The consent above the list as `TeacherContactConsent`; retired `FollowersSettingsBody` and `TeacherChannelSettingsBody` (and `FollowerRowDto`, `TeacherChannelRowDto`, and the client methods that served only them). A student has nothing to hide — hiding is a teacher's private view of a client — so «Приховані» is not offered. The only row action is «Закрити доступ» (the student's own one-way safety valve, DEC-153): it stays because removing it would leave a student no way to withdraw channel-right; no teacher-seat action (hide, sever, block follower) is ever computed for a student row. Consequence: the student lens no longer reads followers or the student's blocks, so «Заблокувати/Розблокувати підписника» is gone from it (rows S5 below). The student list has no «від» date: the open-channel query returns ids only, and the edge's `EstablishedAt` is not read. «Закрити доступ» is one-way and confirms inside the sheet.
3. **Space lens — built, in part.** CRM clients (`SearchClientsQuery` is paged, counted and tenant-scoped, so the *Not verified* item of the blueprint is answered: no new list query was needed) · a follower **count** (`CountStudioFollowersQuery`). The relation filter is Клієнти · Підписники; there is **no state filter** (a studio hides nobody). «Підписники» renders the count and nothing else — no rows, no menu (ruling 3/4, #7024). Actions: «Деактивувати» / «Активувати» (both reversible, no confirm) and «Заблокувати клієнта» / «Розблокувати клієнта» (block confirms), re-derived server-side at execute time like the person lenses. Rows are keyed by the CRM client's own id (`PersonRowDto.ClientId`), because a walk-in has no platform actor; indicators «Неактивний», «Не привʼязано до акаунта», «Заблоковано».
   **Deferred, deliberately:**
   - ~~«Заблокувати клієнта»~~ — shipped (#7057): `Client.Unblock` + `ClientBlocked`/`ClientUnblocked` exist; the menu offers «Заблокувати клієнта» (with its own confirm, PEOPLE-005) on an active or inactive client and only «Розблокувати клієнта» on a blocked one, which returns the client to Active.
   - ~~The «Абонемент ⟨план⟩ до ⟨дата⟩» indicator~~ — shipped (#7058): `GetUsableMembershipsForClientsQuery` reads the usable membership of the whole page of clients in one tenant-scoped query (same filter and ordering as `GetUsableMembershipsQuery`: valid on StudioToday, soonest expiry first), and the row's eyebrow shows it.

Each step removes the category it replaces in the same change and updates `SettingsTree`, `SettingsDeepLinks` (`followers`, `teacher-channel`, `clients` → `people`) and the settings spec table (rows S5, S6, T6, T8) — so nothing is unreachable in between.

## «Було → стало» for this task (#6942 rows)

| Row | Was | Now |
|---|---|---|
| S5 | Учень → followers (block/unblock) | Учень → Люди → Підписники, «Заблокувати/Розблокувати» — **removed from the student lens by #7056** |
| S6 | Учень → teacherChannel (+ consent, revoke) | Учень → Люди → Викладачі, з якими встановлено зв'язок; consent = header block; revoke = «Закрити доступ» |
| T6 | Викладач → clients (hide toggle) | Викладач → Люди → Клієнти, «Приховати/Показати»; Приховані = filter |
| T8 | Викладач → followers | Викладач → Люди → Підписники |
| — | Простір → «Клієнти» management | Простір → Люди → Клієнти (feed cell stays, ruling 2) |

Nothing is dropped; the deleted ones are the three category ids, with redirects.

## Open design questions (flagged, not decided silently)

1. **Filter control for five filters.** `FlowSegmented` does not fit five labels at 390 px. The mockup splits them: relation (3 segments) + state (3 segments, Teacher only). The alternative is a horizontally scrolling chip row, which has no precedent in canon. Recommendation: the split.
2. **Row actions** — *settled by #7154 (assumed (b), owner to confirm)*: an inline collapse of `FlowButton`s under the row, not a sheet. The earlier bottom-sheet answer is gone.
3. **Space · Підписники identities** — carried by #7024; count only until then.

## Known limits (accepted, stated)

- **Whole-set composition.** The teacher lens reads the four relation sets in full on every load, composes and counts them in memory, then pages — names and avatars are resolved for the visible page only. Counts need the whole set anyway; the sets are ids and edge facts, not rows with joins. If a teacher's list ever makes this slow, the answer is the persisted projection the blueprint reserved (own DEC), not a cap.
- **Action allow-list is re-derived at execute time.** The menu is drawn from a snapshot; `ExecuteTeacherActionAsync` recomputes what the person allows now and refuses anything outside it with `people.action_not_available` (a stale menu, or a call no menu offered).
- **A legacy `?active=followers` link opens on «Клієнти».** Both practitioner ids (`clients`, `followers`) land on the one category, and the category carries no sub-filter in the URL. Nothing in the repo emits a practitioner `followers` link today; if one appears, the filter belongs in a query parameter, not a second category.

- **«Усі» includes hidden clients and blocked followers**, each carrying its «Приховано» / «Заблоковано» indicator; the state filters narrow to them. Hiding is a teacher's private view (DEC-097), not a removal, so the person stays findable and reversible in the list they are already looking at.
- **The consent control is its own component.** It moved out of `TeacherChannelSettingsBody` (#6560) and was reshaped by #7152 (DEC-170): no segmented control, both channels at once. Its behaviour is specified in [`TeacherContactConsent`](../TeacherContactConsent/spec.md), not here.

## Not built here

Search over people, bulk actions, export, and the account-merge UI. A `TeacherClientProfile` is **not** provisioned at edge creation (ruling 8).
