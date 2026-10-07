# PeopleSettingsBody — spec

| field | value |
|---|---|
| **Type** | `PeopleSettingsBody` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/Settings/PeopleSettingsBody.razor` · client `src/Web/FlowOS.Web/People/PeopleClient.cs` (`IPeopleClient`, ADR-0014 scope-isolated) |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6a (`AssistRow` — the shared row law) · §4a (settings: no page-level primary action, no dock) · §2 (`FlowSegmented`) · §6b (a row action that needs a step lives in a sheet body, never a nested sheet) |
| **Page canon** | [`../../pages/settings/spec.md`](../../pages/settings/spec.md) — the `people` category of the Викладач / Простір / Учень sections; page-canon §5a |
| **Domain design** | [`docs/architecture/domain/people-read-model-blueprint.md`](../../../architecture/domain/people-read-model-blueprint.md) · DEC-162 (placement + rulings) · DEC-097 (chain vs edge) · DEC-153 (contact disclosure) |
| **Retires** | `ClientRelationshipsSettingsBody` · `FollowersSettingsBody` · `TeacherChannelSettingsBody` — all three deleted (their specs with them); the consent control lives on as [`TeacherContactConsent`](../TeacherContactConsent/spec.md) |
| **Primitives** | `AssistRow` · `FlowSegmented` · `FlowIcon` · `FlowAvatar` · `FlowEmptyState` / `FlowErrorState` · `FlowSkeleton` |
| **Mockup** | [`./mockup.html`](./mockup.html) |
| **Issue** | #6950 (refined by #7056: student lens) · parent epic #6941 · domain design #6949 · spec table #6942 |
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
2. **Filter row (Teacher and Space lenses; the Student lens has none, #7056)** — `FlowSegmented` of the relation filters with a count in each label («Клієнти 14»). Teacher lens adds a second `FlowSegmented` for state («Усі · Приховані · Заблоковані»). Never a filled pill (§2). *Open question 1.* **The two controls are one filter, not two:** «Приховані» and «Заблоковані» each name a set of their own (a blocked actor who severed their follow has no relation left), so while one is chosen the relation segment shows **nothing selected — no ticked item and no underline** (#7124: `FlowSegmented` hides its sliding line when `ActiveIndex` is outside the items; before, the line stayed parked under «Клієнти» and read as that relation being chosen while the list held every relation's hidden/blocked people), and tapping it returns the state to «Усі». Intersecting them would make «Учні + Приховані» a permanently empty combination.
3. **List** — one `AssistRow` per person. Server-side paged; a trailing «Показати ще» row, not infinite scroll, so the list stays a finite, countable object.
4. **Links** — below the list, one `AssistRow` each: «Запросити учня» → `/practitioner/students/invite`, «Співпраці» → `/practitioner/collaborations*` (Teacher lens only; blueprint, *Kept UI*).

No dock and no page-level primary action (§4a): every row's menu is self-contained.

## Row content

`AssistRow`, `Icon` by the strongest relation (`clients` · `role-teacher` · `followers`), `FlowAvatar` when the person has one.

- **Title** — the person's name **from the row's own source** (PEOPLE-003). A person who is both Client and Student of the same teacher: `StudentProfile.DisplayName`, else the chain label (ruling 7); teacher's private view only. A chain client with no label keeps the #4577 fallback «N контактів від ⟨дата⟩».
- **Detail** — `⟨relation⟩ · ⟨since⟩ · ⟨last act⟩`. **No contact data in rows** (PEOPLE-002): phone / e-mail appear only through the gated `StudentDetail` read.
- **Indicators** (icon + text, never colour alone), at most three, in this order:
  «Абонемент ⟨план⟩ до ⟨дата⟩» (Space lens only — absent for a studio-less teacher, ruling 6) · «Канал відкрито» · «Приховано» · «Заблоковано» · «Не привʼязано» (CRM client without an account).
- **Student lens card (#7118).** The same item as a «Сповіщення» channel row — `AssistRow` with the indicators in the detail slot (dot + text, the `ns-ch` shape; scoped CSS cannot be shared, so `ppl-ch` mirrors it) and the ⋯ trailing: **name**, indicator «Канал відкрито», menu «Закрити канал». No relation detail line (every row is a teacher). No new component.
- **Trailing** — a ⋯ icon button, 44 × 44 hit area, `aria-label` «Дії для ⟨ім'я⟩», `aria-haspopup`. No inline checkbox any more: the old per-row hide toggle becomes a menu action.

## Actions menu

The server computes the allowed set per row (`PersonAction`, blueprint) and the menu draws only that set — an action that does not apply is absent, not disabled. The menu is a **bottom sheet on a phone, an anchored popover from tablet up**, and a row action that needs a second step (a confirm) shows it **inside the same sheet body** — never a nested sheet (§6b).

| Action | Filter / lens | Handler it delegates to (PEOPLE-004) | Confirm |
|---|---|---|---|
| Приховати / Показати | Teacher · Клієнти (chain clients only, ruling 8) | `SetTeacherClientVisibilityHandler` | no — reversible, instant |
| Заблокувати підписника / Розблокувати | Teacher · Підписники, Заблоковані · Student · Підписники | `BlockFollowerHandler` / `UnblockFollowerHandler` | block: yes — «більше не бачитиме ваших подій»; unblock: no |
| Закрити канал | Student · Вчителі | `RevokeChannel` (one-way) | yes — one-way door, states there is no way back |
| Видалити з учнів | Teacher · Учні (edge-only students) | `SeverTeacherEdgeHandler` | yes |
| Деактивувати / Активувати · Заблокувати клієнта | Space · Клієнти | CRM `Client` commands | block: yes |
| Відкрити | any row with a detail | opens the existing `*Detail` sheet | — |

**Three blocks, never collapsed (PEOPLE-005):** «Заблокувати підписника» (stops a follower), «Заблокувати клієнта» (CRM) and «Закрити канал» (student's own, one-way) are three distinct menu items with three distinct labels and three distinct confirm texts. A single «Заблокувати» is a defect.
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

## Vocabulary

«Абонемент» = Membership (the indicator), never «підписка» (platform billing). «Підписник» = `FollowEdge` follower. «Учень» = `TeacherStudentEdge` target, not a Client. Interface words follow #6943 as amended by #7052 (Простір, Викладач — #7052 superseded #6943's Ведучий); no domain-type rename.

## Delivery order (inside #6950)

1. **Teacher lens — built.** Клієнти · Учні · Підписники · Приховані · Заблоковані; retired `ClientRelationshipsSettingsBody` (and `IClientRelationshipsClient`). The practitioner `followers` id now lands here; the *student's* `followers` category stays until step 2. «Учні» needed no new query: `GetNewStudentsForTeacherHandler` already returns edge facts (`EstablishedAt`, `IsChannelOpen`), called with an unbounded take because this is a management list, not a feed window. Names are resolved for the visible page only, never the whole list.
2. **Student lens — built; narrowed by #7056.** Teachers with an open channel only: **no «Підписники» filter, no state filter, no numeric count suffixes** — the student is not a publisher, so their followers are not theirs to manage here, and a one-item filter row is noise. The consent above the list as `TeacherContactConsent`; retired `FollowersSettingsBody` and `TeacherChannelSettingsBody` (and `FollowerRowDto`, `TeacherChannelRowDto`, and the client methods that served only them). A student has nothing to hide — hiding is a teacher's private view of a client — so «Приховані» is not offered. The only row action is «Закрити канал» (the student's own one-way safety valve, DEC-153): it stays because removing it would leave a student no way to withdraw channel-right; no teacher-seat action (hide, sever, block follower) is ever computed for a student row. Consequence: the student lens no longer reads followers or the student's blocks, so «Заблокувати/Розблокувати підписника» is gone from it (rows S5 below). The student list has no «від» date: the open-channel query returns ids only, and the edge's `EstablishedAt` is not read. «Закрити канал» is one-way and confirms inside the sheet.
3. **Space lens — built, in part.** CRM clients (`SearchClientsQuery` is paged, counted and tenant-scoped, so the *Not verified* item of the blueprint is answered: no new list query was needed) · a follower **count** (`CountStudioFollowersQuery`). The relation filter is Клієнти · Підписники; there is **no state filter** (a studio hides nobody). «Підписники» renders the count and nothing else — no rows, no menu (ruling 3/4, #7024). Actions: «Деактивувати» / «Активувати» (both reversible, no confirm) and «Заблокувати клієнта» / «Розблокувати клієнта» (block confirms), re-derived server-side at execute time like the person lenses. Rows are keyed by the CRM client's own id (`PersonRowDto.ClientId`), because a walk-in has no platform actor; indicators «Неактивний», «Не привʼязано до акаунта», «Заблоковано».
   **Deferred, deliberately:**
   - ~~«Заблокувати клієнта»~~ — shipped (#7057): `Client.Unblock` + `ClientBlocked`/`ClientUnblocked` exist; the menu offers «Заблокувати клієнта» (with its own confirm, PEOPLE-005) on an active or inactive client and only «Розблокувати клієнта» on a blocked one, which returns the client to Active.
   - ~~The «Абонемент ⟨план⟩ до ⟨дата⟩» indicator~~ — shipped (#7058): `GetUsableMembershipsForClientsQuery` reads the usable membership of the whole page of clients in one tenant-scoped query (same filter and ordering as `GetUsableMembershipsQuery`: valid on StudioToday, soonest expiry first), and the row's eyebrow shows it.

Each step removes the category it replaces in the same change and updates `SettingsTree`, `SettingsDeepLinks` (`followers`, `teacher-channel`, `clients` → `people`) and the settings spec table (rows S5, S6, T6, T8) — so nothing is unreachable in between.

## «Було → стало» for this task (#6942 rows)

| Row | Was | Now |
|---|---|---|
| S5 | Учень → followers (block/unblock) | Учень → Люди → Підписники, «Заблокувати/Розблокувати» — **removed from the student lens by #7056** |
| S6 | Учень → teacherChannel (+ consent, revoke) | Учень → Люди → Викладачі, з якими встановлено зв'язок; consent = header block; revoke = «Закрити канал» |
| T6 | Викладач → clients (hide toggle) | Викладач → Люди → Клієнти, «Приховати/Показати»; Приховані = filter |
| T8 | Викладач → followers | Викладач → Люди → Підписники |
| — | Простір → «Клієнти» management | Простір → Люди → Клієнти (feed cell stays, ruling 2) |

Nothing is dropped; the deleted ones are the three category ids, with redirects.

## Open design questions (flagged, not decided silently)

1. **Filter control for five filters.** `FlowSegmented` does not fit five labels at 390 px. The mockup splits them: relation (3 segments) + state (3 segments, Teacher only). The alternative is a horizontally scrolling chip row, which has no precedent in canon. Recommendation: the split.
2. **No row-actions-menu primitive exists.** The mockup uses a bottom sheet of `AssistRow` actions, reusing the detail-sheet body law. If a ⋯ menu component is wanted it should be specced as its own component first.
3. **Space · Підписники identities** — carried by #7024; count only until then.

## Known limits (accepted, stated)

- **Whole-set composition.** The teacher lens reads the four relation sets in full on every load, composes and counts them in memory, then pages — names and avatars are resolved for the visible page only. Counts need the whole set anyway; the sets are ids and edge facts, not rows with joins. If a teacher's list ever makes this slow, the answer is the persisted projection the blueprint reserved (own DEC), not a cap.
- **Action allow-list is re-derived at execute time.** The menu is drawn from a snapshot; `ExecuteTeacherActionAsync` recomputes what the person allows now and refuses anything outside it with `people.action_not_available` (a stale menu, or a call no menu offered).
- **A legacy `?active=followers` link opens on «Клієнти».** Both practitioner ids (`clients`, `followers`) land on the one category, and the category carries no sub-filter in the URL. Nothing in the repo emits a practitioner `followers` link today; if one appears, the filter belongs in a query parameter, not a second category.

- **«Усі» includes hidden clients and blocked followers**, each carrying its «Приховано» / «Заблоковано» indicator; the state filters narrow to them. Hiding is a teacher's private view (DEC-097), not a removal, so the person stays findable and reversible in the list they are already looking at.
- **The consent control is its own component.** It moved out of `TeacherChannelSettingsBody` (#6560) and was reshaped by #7152 (DEC-170): no segmented control, both channels at once. Its behaviour is specified in [`TeacherContactConsent`](../TeacherContactConsent/spec.md), not here.

## Not built here

Search over people, bulk actions, export, and the account-merge UI. A `TeacherClientProfile` is **not** provisioned at edge creation (ruling 8).
