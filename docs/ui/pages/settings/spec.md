# Unified settings tree (`/settings`) — page spec

> **The app (#13890, boards `Settings`, `SettingsProfile`, `SettingsFieldMissing`, `NotifSettings`, `QuietHours`)** has its own `/settings` with the rows «Профіль і вхід», «Безпека», «Приватність» and «Відгук про FlowOS», and «Сповіщення» behind the bell of the person's card (`?active=profile`, `?active=notifications`). The photo (#14123, boards `SettingsAvatar`, `SettingsAvatarEmpty`, `UploadCropAvatar`), the name, the city, the channels and the quiet hours are kept in the app; «Безпека», «Приватність» and «Що нового» open on the web. The push row is this phone's own: what the system allows, and the way to the system's screen.

> **#9134 (owner 2026-10-29, boards `Settings`, `DeskSettings`, `MenuPlacesSpaceAll` … via PR #9139):** the role groups «Учень», «Викладач» and «Простір · Синтез» left the list and live as buttons in the blocks of the «Меню» panel (`LauncherSheet`: four buttons per block, the rest under «Показати все»). The list holds «Акаунт» only — «Профіль і вхід», «Безпека», «Приватність» and the route row «Що нового». Every category of the three groups keeps its `?active=<id>` and its body; the button opens exactly that address, and «‹ Назад» leads back to «Меню». Old and merged ids: [`settings-redirect-table.md`](../../redesign/settings-redirect-table.md). Where this note and the sections below disagree about the list, this note wins; the tree of categories below is unchanged.

> **D52-P9 (owner 2026-11-09, boards `SettingsPlaceTeach`, `DeskSettingsPlaceTeach`, #9865):** the first row of «Налаштування · Викладання» (`?place=teach`) is **«Галерея»** — the first three photos of the teacher's gallery as 28 px thumbnails (20 px from 768), how many there are (no count and no thumbnails for an empty gallery), then the chevron. It is a route row, not a category: it opens the gallery editor (`/practitioner/profile/edit?active=gallery`, the sheet `GalleryEdit*`, a panel from 1024). The first photo is the hero of `/p/{slug}`.

> **#13632 (boards `SettingsPlaceSpace`, `SettingsPlaceTeach`, `DeskSettingsPlace*`):** the lists of «Простір» and «Викладання» are **cards** — one per group (Простір: «Простір», «Заняття», «Гроші», «Підключення»; Викладання: «Сторінка», «Заняття», «Гроші», «Підключення»), each row with an icon, the label and one second line (a measured state, a short description, or nothing when nothing was read). The gallery thumbnails are 28 px at every width and its count is the second line. From 768 px with no category chosen the cards take the page in two columns and no body is shown; with one chosen they are a 320 px column beside the panel (760 px from 1366), headed by the place's name. «Навчання» and the account list are unchanged. Rows and groups: `SettingsList.Cards`.

> **D43 (DEC-340, owner 2026-10-13):** a new section «Поділитися й вбудувати» in «Сторінка» — the link, the QR, the A5 poster (every plan) and the button on a site (Pro); the group «Віджет запису» moves there from «Інтеграції».
>
> **#10874 (boards ShareEmbed, DeskShareEmbed, SettingsPlaceTeach):** «Карти та соцмережі» has one copyable link per platform (Google, Facebook, Instagram, Visicom; marks `maps`, `facebook`, `instagram`, `visicom`; no Apple — owner 28.12), one per space. Teaching's «Сторінка» ends with «Посилання для біо»: `/p/{slug}`, copied with the mark `link` (the visit is judged by the site it came from). «Скопійовано» holds two seconds, here and on the share page.

> **#13976 (DEC-456; boards `IntegrationsMore`, `IntegrationsAds*`, `TeachAds`, `DeskTeachAds`):** behind `Release.Integrations.AdsConversions`, «Конверсії реклами» is a row of a space's «Інші підключення» (its owner and administrators) and of Teaching's «Підключення» after «Instagram»; both open `AdsConversionsSheet`. States and rules: `docs/ui/pages/admin/settings/spec.md` → «Конверсії реклами».

> **D27 (DEC-279, owner 2026-10-13):** «Доступи» — the owner and the administrators; a role policy protects the lists.

> **D23 (DEC-256…DEC-261, owner 2026-10-13):** the order of the groups is unchanged; the categories of «Простір» are composed as in DEC-256 (профіль і сторінка · ведучі · зали й оренда · оплата · інтеграції · сповіщення учням · доступи · тариф і рахунки); the tariff is the owner's own.

> **D13 (DEC-205, DEC-207, owner 2026-10-12):** no subtitle on the screen; list + detail from **768px** (was 880); theme and language moved to «Профіль» — the row «Вигляд» is removed.

| field | value |
|---|---|
| **Route** | `/settings` (new). Deep-link `/settings?active=<id>`. Supersedes the three rings `/me/settings`, `/practitioner/settings`, `/admin/settings`, which become redirects (closes the #1890 route-unification tracker). |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Settings/SettingsPage.razor` (built, #6951); the three retired routes are served by `Settings/LegacySettingsRoutes.razor`. |
| **Layout** | **MainLayout** — explicit `@layout MainLayout` override, same as the three legacy settings pages (page-canon §8 layout matrix). |
| **Auth** | auth (base `[Authorize]`, no policy). Per-section visibility: a section shows when its facet is active **or** the person holds the role (§ Visibility below) — nothing in the shell switches the facet any more (DEC-203, #8337), so «Викладач» and «Простір» follow held roles (#8458). |
| **Archetype** | Tenant-Mobile / Tenant-Desktop — the canon **editing surface** (layout discipline = **page-canon §5b**), drawn by the boards `Settings` (phone) and `DeskSettings` (1440): a **list of groups** — Акаунт · Учень · Викладач · Простір · name — each row a link with a chevron; on narrow the list is the screen and a row opens its body in its place with «‹ Назад» to the list; on wide (≥768px) a master-detail (`FlowMasterDetail`, §6b) with the list beside the body. **There is no ring/tab strip** (#8354; it was the ring of component-canon §6a before). No Save/Guide/Close dock — each row saves itself inline (§5b rule 4). |
| **Board** | `canvas/Settings.html`, `canvas/DeskSettings.html`, `canvas/NavProfile.html` — via [`board-index.md`](../../redesign/board-index.md); the old `mockup.html` was removed (#8174) |
| **Эталон** | TRC-IA-NAV-001 (onboarding gate, page-canon §5), TRC-SHELL-001. Layout discipline: page-canon **§5b** (five settings-layout rules); structure: §5a. |
| **Status** | shell built (#6951) — one `/settings` route, four sections, the three hard gates inside it; ratifies the owner design registry of **2026-10-04**. The rest of the tree lands with the other epic #6941 children (security accordion #6952 **done**, billing #6953 **done**, catalogs: #6955 «Абонементи» + #6956 «Магазин» **done**, #6954 «Сторінки/Плани» in progress, classes #6957, teacher profile #6958 **done** — handle/«про себе»/practice-since/соцмережі absorbed into «Профіль», gallery stays on `/practitioner/profile/edit`, people #6949/#6950); until the rest do, **interim categories** carry what exists today so nothing is lost in the move (see «Interim categories»). |

## Purpose

One settings surface for the whole person, replacing the three independent per-facet rings. It is reached from the header **account menu → Налаштування** (page-canon §1; Профіль and Налаштування moved off the nav-dock, reversing #6368). A single `SettingsShell` renders four owner-boundary sections — **Акаунт · Учень · Викладач · Простір: {name}** — using the `.ss-section` heading mechanism (#2908). The ring is a flat sequence of every *visible* category; the section headings live only in the wide master list.

It continues to implement the three **hard onboarding gates** (page-canon §5), now all inside one tree: the key gate (телефон) lands on **Акаунт → Безпека**; the new-account name gate lands on **Акаунт → Профіль** (`?gate=new-account`); the disciplines gate lands on the active facet's **Дисципліни** category.

### Ratified decision registry (owner, 2026-10-04)

- **Tree:** Акаунт (Профіль · Безпека · Приватність · Сповіщення) → Учень → Викладач → «Простір: {name}». One space per host; the section heading leaves room for a future switcher.
- **Профіль** = імʼя, фото, локація, соцмережі (the label «Публічний профіль» is dropped). Absorbs `/practitioner/profile/edit` main+social (#6958).
- **Безпека** — ONE list «Способи входу»: Телефон · Ключ доступу · Telegram · Google · Facebook · E-mail і пароль, each a state and one action, the account-key rule under it, and the row «Приватність ›»; пароль is the sheet `PasswordSet`, reached from the e-mail sheet's link row (boards `SecurityFull` / `SecurityStates`, #8354 — supersedes the sections of #7116). The number and the e-mail are changed in **sheets** over it (`PhoneChangeNew` → `PhoneChangeCode`, `EmailChange`), never as fields in the list. **Приватність** (cookie · копія даних · видалення) is its own category, `?active=privacy`, back to «Безпека» (board `Privacy`). «Завантажити копію даних» (#12191, DEC-432; boards `PrivacyExportPreparing`, `PrivacyExportReady` and their `DeskSettingsPrivacy*` twins) is a file taken here by every account, whatever its key: before a request the row says «зберемо файл, і він буде тут» and opens its confirm; an open request is a static fact «готуємо файл»; an assembled file in its link's seven days makes the whole row the signed-in download (`/me/privacy/export/{id}/download`), «готова до {дата}» with «Завантажити» where the chevron was; after the seven days the row is back to «Виконано {дата}». E-mail is the extra: a confirmed address also gets the link. **Сповіщення** = incoming only. **#13414 (boards `PrivacyDeleteOwner`, `-Chosen`, `-NoAdmin`, `-Waiting`):** a person who alone owns a space gets a sheet before «Видалити обліковий запис»: the space is named, ownership can be offered to an administrator (or «Доступи» when there is none), a waiting offer can be withdrawn, and the deletion request stays available — it warns, it does not block.
- **Біллінг** = підписка + платежі in one category; the pricing/plan-comparison page stays a separate route, linked from Біллінг.
- Hard-gates open the needed category *inside* settings. The disciplines gate stays; a future feed-discipline-filter will replace it (#6959, backlog).
- **«Практика» is removed** (the PracticeQualities calculation is removed with it — #6946/#6947, DEC-164; the aura is fed by `DisciplineMastery`, DEC-077). **«Довіра» → a private feed cell** (#6948).
- **Principle: a catalog of what a role OFFERS lives in settings; an event/record lives in the feed.** Migrating into settings: learning plans, membership kinds («Види»), pages, product shop (Pro-gate kept). Staying in the feed: enrollments, issued memberships, orders, achievements.
- **«Люди»:** one list across roles with filters (clients · students · subscribers), indicators and an actions menu (block, visibility). Student «Мої вчителі»/«Мої студії» stay. «Канал вчителя» → «Люди». Active membership is an indicator (#6949/#6950).
- **Cancellation window** is separate for teacher and space (venue-less class → teacher window; in-studio → studio window).
- **Online:** format + link, under Pro-gate; the rest goes to plans.
- **GBP** is a field inside «Профіль простору». Cookie stays under Безпека → Приватність.
- **Vocabulary:** Студія → Простір, Зал → **Приміщення**, Інструктор → **Викладач** (interface layer only — no domain-type rename; `Studio`/`Hall`/`Tenant`/`Instructor` are unchanged). **This supersedes the lexical part of #6943** (owner 2026-10-06, review of the whole settings tree, #7052 — [#6943](https://github.com/DMykhalchenko/FlowOS/issues/6943)): #6943 had set Зал → Кімната and Інструктор → Ведучий; those UI words are now **Приміщення** and **Викладач/Викладачі**. «Студія → Простір» and the resx-key / case-gender mechanics #6943 shipped are untouched — only the two words change.
  - **Name-collision ruling (owner 2026-10-06, #7052):** the «Простір» section's facilitators category is «Викладачі» (plural) and the owner-boundary **section** «Викладач» (the teacher-role facet, § Блок «Викладач») both read a «Викладач»-rooted word. They are **not** merged and **not** renamed apart: «Викладачі» stays the facilitators label, **disambiguated by its nesting under «Простір: {name}»** (the section heading is the discriminator — option 1), whereas «Викладач» is a top-level owner-boundary section. The settings ring and the wide master list both carry the section nesting, so the two never read as the same category. This is the **one legitimate exception** to «no repeated label» (page-canon §5b rule 1, which lands with #7050 — a shared word that two *different-section* categories must each carry, told apart by their section, not a tautology within one row).
  - **Feed «Вільні кімнати» (#6943) — moot, recorded explicitly (#7052):** #6943 renamed the feed cell «Простори» → «Вільні кімнати», but **#6295** (owner 2026-09-26) has since folded it into the **«Вільні» sub-view of «Розклад»** (`pages/me/feed/spec.md`), which carries no «кімнати»/«приміщення» word at all. So there is nothing to rename there — «Вільні кімнати» no longer exists as a label; the sub-view is «Вільні». No feed change in this task.
- Pricing-page copy is updated by one final task (#6960).

### Team-decided defaults for owner-open points (2026-10-05, vetoable)

These gaps were not covered by the registry; the epic delegates them to the team (raise in chat, adopt the optimal option). Recorded here as working decisions:

1. **Achievements / gamification placement.** `achievements` stays a feed cell (hidden by #6945); gamification is **not** moved into the settings tree. The DEC-154/#6573 (feed, beside «Записи») vs 2026-10-04 (near learning plans) contradiction is resolved by the model in **#6274**, per #6942 itself.
2. **Saved payment cards (S4).** Акаунт is fixed to exactly four categories, so cards go under **Учень → Оплата** (the buyer role), unconditional (#2571).
3. **Google Calendar (T7)** → **Викладач → Google Календар** (a teacher's working tool), though the connection is platform-scoped.
4. **Booking-time / trial (from H11)** → **Простір → Заняття** (policy); credentials/payouts/fiscal stay under **Біллінг**.
5. **Online «решта».** Format + link live under «Заняття» (Pro); the remainder is owned by #6957/#6978. The default-format/link scope is proposed in DEC-165 (awaiting the owner); no UI before it is ratified.
6. **Membership «Види»** catalog → **Простір** only (matches today's `/admin/memberships`); no independent-teacher mirror until that case is confirmed.
7. **Studio notification defaults (H14)** → new **Простір → Сповіщення студії** category; personal notifications → Акаунт → Сповіщення.
8. **Coverage test.** Propose `SettingsCategoryCoverageTests` (asserts every `*Body` under `Shared/Settings/` and every emitted `?active=` id has a row in this spec's «було→стало» registry) — mirrors `TenantOwnershipCoverageTests`. Not built here; left for ratification.
9. **Route.** One `/settings` route with the three legacy routes as redirects (not deletions), preserving bookmarks and deep-links — closes #1890.

## The unified tree

`active-Teacher` / `Host` = the facet is active **or** the person holds the role (`ActiveFacetRoles.HoldsAsync`, #8458 — the role badge and the facet switch are gone, so the active facet alone hid «Простір» from a Teacher who also hosts); «Простір» additionally needs a space (`TenantId`); `independent-teacher` = `ICollaborationClient.IsIndependentAsync`; `Pro` = `IProEntitlementQuery`.

### Блок «Акаунт» — about the human (platform-scoped, always)

| Category | `?active=` | Body | Hard-gate | Visibility |
|---|---|---|---|---|
| **Профіль** — імʼя · фото · локація · соцмережі | `profile` | `PersonalInfoSettingsBody` extended with photo+location+social; absorbs profile-edit main/social (#6958) | **profile gate** via `?active=profile&gate=new-account` | always |
| **Безпека** — «Способи входу» (телефон · ключ доступу · Telegram · Google · Facebook · e-mail і пароль) · рядок «Приватність ›» | `security` | `SecuritySettingsBody` + `SecurityPhoneChangeSheet` / `SecurityEmailChangeSheet` / `SecurityPasswordSheet` (#8354) | **key gate** (телефон) — forced category, all else locked (page-canon §5) | always |
| **Сповіщення** — incoming only: учнівські сповіщення · блок «Сповіщення від просторів для навчання» (способи Telegram / FB-IG через «⋯») · тихі години · дайджест; **role-scoped** (#7117) | `notifications` | `NotificationsSettingsBody` (`Scope=Account`) | — | always |
| ~~**Вигляд**~~ — **moved to «Профіль» (#7318, D13-N7, DEC-203):** theme and language (the calendar text switch of #7228 was deleted, #10828) live on `/me/account` (`AppearanceSettingsBody`, `Segmented`); the row and the category are gone | `appearance` (redirects to `/me/account`) | `AppearanceSettingsBody` on `AccountPage` | — | — |

### Блок «Учень» — base facet (always)

| Category | `?active=` | Body | Hard-gate | Visibility |
|---|---|---|---|---|
| **Дисципліни** — tab label is the bare word, no «які вивчаю» (#7118), and **no filled-check indicator** on the tab (owner 2026-10-07; the information is not moved) | `disciplines` | `DisciplineMultiSelect` (student) | **disciplines gate** for a blank Student (first-run) | always |
| **Оплата** — saved cards, revoke | `payment-methods` | `StoredPaymentMethodsBody` | — | always |

### Блок «Викладач» — active-Teacher

| Category | `?active=` | Body | Hard-gate | Visibility |
|---|---|---|---|---|
| **Дисципліни** (tab label is just «Дисципліни», no ✓ completeness marker on the tab — #7124; the gate still forces the category) | `teach-disciplines` | `DisciplineMultiSelect` (teach) | **disciplines gate** on Teacher activation | active-Teacher |
| **Заняття** — cancellation window for venue-less classes + **online format/link (Pro)** | `teacher-bookings` | `BookingSettingsBody` — window + default online format/link (#6957, #6978) | — | active-Teacher (online Pro-gated) |
| **Сповіщення** — the teacher's own notifications (#7117): collaboration invites, bookings, class closing; present because the Teacher role is held | `teacher-notifications` | `NotificationsSettingsBody` (`Scope=Teacher`) | — | Teacher |
| **Плани навчання** (catalog) | `learning-paths` | **no category** (#10622, D52-N17): `?active=learning-paths` leaves `/settings` for the page `/practitioner/learning-paths` (`LearningPathsSettingsBody`), reached from «Меню» | — | the page's own access state |
| **Сторінки** (content catalog) | `pages` | **no category** (#10622, D52-N17): `?active=pages` leaves `/settings` for the page `/practitioner/content` (`ContentPagesSettingsBody Studio=false`), reached from «Меню» | — | the page's own access state |
| **Google Календар** | `google-calendar` | `GoogleCalendarSettingsBody` | — | active-Teacher |
| **Публічний фід** | `public-feed` | `PublicCalendarFeedSettingsBody` | — | independent-teacher |
| **Налаштування платежів** — як я отримую гроші | `teacher-payments` | `PaymentsSettingsBody` (practitioner subject) | — | independent-teacher |
| **Підписка і тарифи** — що я плачу FlowOS | `teacher-subscription` | `SubscriptionSettingsBody` (practitioner subject); link to `/pricing` | — | independent-teacher |

### Блок «Простір: {name}» — Host

| Category | `?active=` | Body | Hard-gate | Visibility |
|---|---|---|---|---|
| **Профіль простору** (#7060) — logo · про простір · галерея · **одне поле адреси** (вулиця+місто, автокомпліт з атрибуцією Google/OSM + піктограма мапи в кінці рядка — прискорювач, не ворота) · часовий пояс · телефон · **GBP URL (field)** · соцмережі (`SocialLinks`) · соціальний вхід · «Публікація власних подій» (публічний фід); **без** поля дисциплін — воно лише в категорії «Дисципліни» | `space-profile` | `StudioSettingsBody` (cancellation-window row moves to «Заняття») | — | Host |
| **Дисципліни** | `space-disciplines` | `AdminDisciplinesSettingsBody` | **disciplines gate** (`AdminDisciplineGateState`) | Host |
| **Приміщення** (was «Простори»/venues; «Кімнати» #6943 → «Приміщення» #7052) | `rooms` | **no category** (#10622, D52-N17): `?active=rooms` leaves `/settings` for the page `/practitioner/venues` («Приміщення» in «Меню») | — | Host |
| **Викладачі** (was «Інструктори»; «Ведучі» #6943 → «Викладачі» #7052 — disambiguated from the «Викладач» section by its «Простір» nesting, see Vocabulary) | `facilitators` | **card-grid catalog** ([`InstructorsSettingsBody`](../../components/InstructorsSettingsBody/spec.md), #7061): «Додати» → `/practitioner/instructors/new`, one read-only card per instructor (без профілю / колаборація), «Керувати» → `/practitioner/instructors` | — | Host |
| **Заняття** — studio cancellation window · час оплати бронювання · пробне заняття · online format/link (Pro) | `space-bookings` | `SpaceBookingSettingsBody` — cancellation window (moved out of `StudioSettingsBody`) + час оплати + пробне (moved out of `PaymentsSettingsBody`) since #6957; default online format + link (Pro) since #6957 (DEC-165) | — | Host |
| **Абонементи** (Види catalog) | `membership-plans` | `MembershipPlansSettingsBody` — add-row («Новий вид абонемента» → `/admin/memberships/plans/new`) + one drill-in row per plan (`visits · validity · price`, → `/{id}/edit`; withdrawn plans list after the active ones under a «Знято з продажу» eyebrow); editor stays `/admin/memberships/plans/new\|{id}`. Not Pro-gated. Issued memberships («Видані») stay the «Абонементи» feed cell. | — | Host |
| **Магазин** (каталог товарів) | `shop` | `ShopSettingsBody` — catalog of inline line-rows (#6956); Pro-gate rendered in the body as a locked-but-visible state; editor stays `/admin/shop/products/*` | — | Host + Pro |
| **Сторінки студії** | `space-pages` | **no category** (#10622, D52-N17): `?active=space-pages` leaves `/settings` for the page `/admin/content` (`ContentPagesSettingsBody Studio=true`), reached from «Меню» | — | the page's own access state |
| **Плани навчання студії** (#7034) | `space-learning-paths` | **no category** (#10622, D52-N17): `?active=space-learning-paths` leaves `/settings` for the page `/admin/learning-paths` (`LearningPathsSettingsBody Studio=true`), reached from «Меню» | — | the page's own access state |
| **Telegram** | `telegram` | `TelegramSettingsBody` | — | Host |
| **Messenger** | `messenger` | `MessengerSettingsBody` | — | Host |
| **Інтеграції** | `integrations` | `IntegrationsSettingsBody` — provider connections, **then the block «Тривога» (`AlarmSourceSettingsBody`, #10378, DEC-409, boards `AlarmSource` / `AlarmSourceDown`; behind `Release.Integrations.AirAlarmSource`): one row «Джерело сигналу · Київ · карта тривог ›» between «Канали простору» and «Інші підключення»; its sheet shows the region the address reads against (the city of the address → the provider's oblast; a city with no region says «не визначено» and cannot take the map — not on a board), the choice «Карта тривог» / «Лише вручну» that takes effect at once with no «Зберегти», the state of the source («працює · оновлено о 15:42» / «недоступне з 15:20 · сигнал не надходить» / «ще не перевірено» — the third is not on a board) and «Дані: alerts.in.ua»; the platform's reserve source is never shown; no notification**, then the «Віджет запису» group (#7248: sites, button colour, code for the site; Pro-locked in the body) — [`BookingWidgetSettings`](../../components/BookingWidgetSettings/spec.md) | — | Host (widget group: + Pro) |
| **Налаштування платежів** — email для чеків (фіскал) · термінали · online providers (Pro) · виплати | `space-payments` | `PaymentsSettingsBody` + fiscal group (tenant subject) | — | Host |
| **Підписка і тарифи** — план · спосіб оплати · особа що підписує + КЕП · історія рахунків | `space-subscription` | `SubscriptionSettingsBody` (tenant subject); link to `/admin/settings/billing/plans` | — | Host |
| **Сповіщення студії** — типові налаштування студії + (#7117) the host's own notifications about the space (payment received, closing escalation) | `space-notification-defaults` | `TenantNotificationDefaultsBody` + `NotificationsSettingsBody` (`Scope=Space`) | — | Host |

«Магазин», «Абонементи», «Плани навчання», «Сторінки» are the four catalogs migrating out of the feed (principle below). **Empty catalogue (#7159):** «Сторінки», «Сторінки студії», «Плани навчання» and «Плани навчання студії» render no empty-state sentence — only the create row, which already says what to do next (same call as the passkeys list, #7147). A load failure still shows the error state. The pricing/plan-comparison page stays its own route, linked from Біллінг.

## Component inventory

- **Header** (account menu hosts Профіль + Налаштування, §1)
- **Settings** (`SettingsShell` — ring + master-detail + the `*SettingsBody` bodies)
- **Editor/Form** (link-out to the plan / membership / content / product editors, unchanged)
- No DrumFeed/Feed/Calendar on this page.

## Row captions and small-print paragraphs (#7162, #7172)

A settings row's `Detail` states a fact or a state in at most 40 characters (uk) or is absent; an explanation lives
in the row's own expanded detail or on the page it links to, never in a clipped caption. The rule and its guard are
in `components/AssistRow/spec.md` → *Detail: a fact, not a caption*; the long quiet-hours, digest, public-calendar
and tenant-default captions were deleted under it.

The same rule covers a paragraph in a settings body (#7172): a small-print `<p>` under a section heading or above the
rows is deleted by default, because the heading and the rows already say what the section is. A line stays only when it
carries a fact the person cannot get from the control itself — e.g. Telegram's «токен від @BotFather» (where the token
comes from). Deleted under it: the Messenger, Integrations, Google Calendar and Telegram-announcement-channels intros.
Not covered: state and gate prose (the gate banner §5, `ProLocked…`, load/empty/error messages) — those report a state,
not a caption.

## Required states

`loading` · `empty` · `ready` · `error` · `permission-denied` · **gate-hold** (hard-gate: forced category, all other ring items locked, prominent gate banner) — see page-canon §5 / §8.

## Behaviour

- One route; the active category is driven by `?active=<id>` and persisted per visit. Unknown/role-invisible ids fall back to the first visible category of the active facet.
- **Every `?active=<id>` is globally unique across all four sections** — a deep-link resolves to exactly one category regardless of which facets the person holds. Where a concern recurs per facet it carries a facet-prefixed id: `disciplines`/`teach-disciplines`/`space-disciplines`, `teacher-bookings`/`space-bookings`, `learning-paths`/`space-learning-paths`, `pages`/`space-pages`, `teacher-payments`/`space-payments`, `teacher-subscription`/`space-subscription`. #6951 need not disambiguate by active facet — the id already does.
- Each line-row saves itself inline; there is no page-level Save/Guide/Close dock.
- **The list (#8354, `SettingsGroupList` + `SettingsList`; since #9134 «Акаунт» only — see the note at the top, the rows below that name a role group no longer exist).** `/settings` with no `?active=` is, on narrow, the list alone; with `?active=<id>` (or a held gate) it is the body of that category, under «‹ Назад» to `/settings`. On wide both panes always show, the body defaulting to the first category. A row is a plain link, so the open category lives in the URL. A row is a **view over the tree, not a second tree**: it opens the first category the person can see, and a row that merges several renders them stacked — «Профіль і сторінка» = `space-profile` + `space-pages`; the space «Інтеграції» = `integrations` + `telegram` + `messenger`; the teacher's «Інтеграції» = `google-calendar` + `public-feed`. A category with no row (`notifications`, `appearance`, `security`, `privacy`, the three «Люди», the teacher's `pages` and `teach-disciplines`) keeps its `?active=<id>`: it lives in the avatar sheet or in «Меню» on the boards. «Що нового» is a route row (`/me/whats-new`), not a category. The open row is marked only on wide. Not drawn yet, each for want of data or a category: the right-hand captions of the boards for the account list (`ключ доступу`, `1 картка` …) and ~~«Доступи» (no category in code)~~ — built in #7446: the category `space-access` (`AccessSettingsBody`, [spec](../../components/AccessSettingsBody/spec.md)) with its row in the space place. **Built in #7442 (D23-T2, D23-T4, boards `SettingsPlaceSpace` / `DeskSettingsPlaceSpace` / `SettingsPlaceSpaceAdmin` / `SettingsPlaceLearn` / `DeskSettingsPlaceLearn`, PR #10446):** the space place has eleven rows since the halls left for their own page (#10622; nine for an administrator without «Оплата» and «Тариф і рахунки»): «Абонементи» (`membership-plans`) follows «Заняття й політики»; each row carries a short state on the right — the slug, the number of directions, the cancellation window, the kinds of memberships, leaders, «Pro» on «Магазин» when the plan lacks it, «підключено» / «не підключено» (terracotta) on «Оплата», «Telegram», «типові», the administrators, the tariff. The facts come from `ISpaceSettingsFactsClient`, read one by one after the gate; **a fact that could not be read is no state**, never a «0» or a «не підключено» nobody measured, and the owner-only ones (payments, tariff) are not read for an administrator. «Обране» is the second row of «Навчання» and a route row to the «Обране» cell of the feed (`/me/feed?group=favorites`), with no body of its own; it carries no count — the follow clients give no count of followed people and spaces, a gap the board's «5» shows as example data.
- **Layout discipline (page-canon §5b):** no repeated label (heading ≠ field label ≠ placeholder); no optional help caption under a field (the control is its own explanation — the only prominent prose is the gate banner, §5); the trailing control stays on the row and is never full-width (`AssistRow.Trailing`, component-canon §6); one inline commit per row, grouped atomic fields sharing one commit, never a page-level «Зберегти» outside a held gate.
- Hard-gate hold: while a gate is unmet the shell forces its category and locks every other row of the list and the nav-dock (`ShellGateState.HardGateCategory`), with an imperative banner (why + what releases it).
- «Викладачі» (#7061, `InstructorsSettingsBody`) is a **card-grid catalog**, not a link-out: it reads the offering and routes to the surface that changes it. No category renders a bare link-out `AssistRow` any more.
- Catalog categories render a line-row list with an add-row and a drill-in to the editor form; retired feed-cell ids resolve to a `/settings?active=` redirect (see §6 / sitemap).

## Старі `?active=` → нові (redirects)

The three legacy routes redirect into `/settings`, so every emitter of an old id — notifications, e-mail letters, OAuth/connect return paths, bookmarks — keeps working (epic AC «усі deep-link `?active=` працюють у новому дереві»). The ids changed, and the same old id means different things on different routes, so each route has its own map (`SettingsDeepLinks`). Every OTHER query parameter (`messenger=`, `google=`, `gate=`, …) is carried over untouched; an unknown old id is dropped and `/settings` opens its first visible category — nothing 404s. `SettingsDeepLinksTests` asserts this table against the code, row for row.

| Старий маршрут | Старий `?active=` | Новий `?active=` |
|---|---|---|
| `/me/settings` | `security` | `security` |
| `/me/settings` | `personalInfo` | `profile` |
| `/me/settings` | `disciplines` | `disciplines` |
| `/me/settings` | `payments` | `payment-methods` |
| `/me/settings` | `followers` | `student-people` |
| `/me/settings` | `teacherChannel` | `student-people` |
| `/me/settings` | `notifications` | `notifications` |
| `/me/settings` | `privacy` | `privacy` |
| `/practitioner/settings` | `security` | `security` |
| `/practitioner/settings` | `personalInfo` | `profile` |
| `/practitioner/settings` | `disciplines` | `teach-disciplines` |
| `/practitioner/settings` | `clients` | `teacher-people` |
| `/practitioner/settings` | `followers` | `teacher-people` |
| `/practitioner/settings` | `bookings` | `teacher-bookings` |
| `/practitioner/settings` | `googleCalendar` | `google-calendar` |
| `/practitioner/settings` | `payments` | `teacher-payments` |
| `/practitioner/settings` | `subscription` | `teacher-subscription` |
| `/practitioner/settings` | `publicFeed` | `public-feed` |
| `/practitioner/settings` | `notifications` | `notifications` |
| `/practitioner/settings` | `privacy` | `privacy` |
| `/admin/settings` | `security` | `security` |
| `/admin/settings` | `personalInfo` | `profile` |
| `/admin/settings` | `privacy` | `privacy` |
| `/admin/settings` | `studio` | `space-profile` |
| `/admin/settings` | `spaces` | `rooms` |
| `/admin/settings` | `instructors` | `facilitators` |
| `/admin/settings` | `disciplines` | `space-disciplines` |
| `/admin/settings` | `telegram` | `telegram` |
| `/admin/settings` | `messenger` | `messenger` |
| `/admin/settings` | `payments` | `space-payments` |
| `/admin/settings` | `subscription` | `space-subscription` |
| `/admin/settings` | `integrations` | `integrations` |
| `/admin/settings` | `notifications` | `notifications` |

`disciplines` is the student's own on `/me/settings` and the studio's on `/admin/settings`; `payments` and `subscription` (independent teacher, host) land on their own category each (#7064 — they were one «Білінг» between #6953 and #7064); the new-tree ids `teacher-billing` / `space-billing` that shipped in that window are not in the table above (it covers legacy routes only) but `SettingsTree.Resolve` still maps them to the payments category, so a bookmark does not fall through to the first category; `privacy` is its own category since #8354 (cookie · копія даних · видалення, reached from the «Приватність ›» row of «Безпека»; it was an accordion inside it from #6952 until then).

Retired ids have no row: `appearance` (moved to «Профіль», #7318) redirects every legacy route and `/settings?active=appearance` to `/me/account`; `practice` (removed, #6946) has no entry, so `/practitioner/settings?active=practice` resolves to plain `/settings` and opens the first visible category; `trust` redirects to its feed cell (#6948, row T5 below).

## Interim categories

The tree above is the ratified end state. These existing categories are carried into it **as they are** — each one's removal or move belongs to another child of the epic, and dropping them here would have made the feature they serve unreachable in between:

- `student-people` (Учень, **done #6950**, tab renamed **«Викладачі»** by #7118 — teacher and space lenses keep «Люди»; amends ruling 1 of DEC-162 for the label only) — the student's «Підписники» and «Доступ вчителів» are ONE «Люди» category (`PeopleSettingsBody Lens=Student`): teachers with an open channel only (no filter row, no counters, no follower management — #7056), with the contact-disclosure consent ([`TeacherContactConsent`](../../components/TeacherContactConsent/spec.md)) above them. The student `followers` and `teacherChannel` ids both land on it.
- `space-people` (Простір, **done #6950**) — the host's own «Люди» ([`PeopleSettingsBody`](../../components/PeopleSettingsBody/spec.md), space lens): the studio's CRM clients (paged) · a follower **count** (no identities until #7024). Row actions: «Деактивувати / Активувати клієнта»; «Заблокувати клієнта» and the membership indicator are deferred (see the component spec). Keyed by the active tenant, never by a person. The feed cell «Клієнти» stays a time-axis feed.
- `teacher-people` (Викладач, **done #6950**; tab renamed **«Контакти»** in the teacher lens only by #7124 — student and space keep «Люди») — «Клієнти» and the teacher's «Підписники» are ONE category ([`PeopleSettingsBody`](../../components/PeopleSettingsBody/spec.md), teacher lens); the practitioner `clients` and `followers` ids both land on it. «Практика» is removed (#6946) and «Довіра» became a private feed cell (#6948), so neither is carried.
- «Налаштування платежів» (`teacher-payments`, `space-payments`) and «Підписка і тарифи» (`teacher-subscription`, `space-subscription`) — **two categories, not one «Білінг»** (owner ruling, #7064, **supersedes #6953** and its `BillingSettingsBody`, which is deleted). Acquiring (how the subject receives money) and the platform subscription (what it pays FlowOS) are different payment contexts and were never one task. The subscription tab carries the persistent tariffs link and exists for the independent teacher as well as the Host. The payments tab is a free block (receipt e-mail, terminals) + a paid accordion «Онлайн-оплати», and carries no intro captions (§5b) — see [`PaymentsSettingsBody`](../../components/PaymentsSettingsBody/spec.md) → *Structure* and its mockup.
- «Безпека» — one list «Способи входу» (six rows), the rule under it and the «Приватність ›» row; the password is a sheet — **#8354 (boards `SecurityFull`, `SecurityStates`, `PhoneChangeNew`, `PhoneChangeCode`, `EmailChange`)**; before it: four plain sections and two accordions (#7116, #7054, #6952). See `docs/ui/components/SecuritySettingsBody/spec.md` → *The list (#8354)*. **Not built, and not drawn into the list:** «Інші пристрої» / «Вийти на всіх інших пристроях» (board `LogoutOthers`) — it appears with its backend, #8380; the shipped code channel of the number change is SMS, the boards say Telegram (DEC-116) — #8378 (P1); an account with no password changes its e-mail by a Telegram code — #8379, and until then the server refuses it (#8377).
- «Заняття» (`teacher-bookings`, `space-bookings`) — both exist since #6957. The teacher's holds its cancellation window; the space's holds the studio's window, час оплати бронювання and пробне заняття. The default online format/link is on both since #6957/#6978 (DEC-165).
- **«Мало записів» in `space-bookings` (D52-B1, #10300, board `PoliciesMinBookings`, behind `Release.Scheduling.MinBookingsCancel`)** — the group after «Формат за замовчуванням»: the switch «Скасовувати заняття», and while it is on the minimum (stepper, 1…100; a class holds it to its own seats) and the hours before the start (1·2·3·6·12·24). Every control saves itself and a refusal puts it back to what is stored. Stored on the studio (`Tenant.DefaultMinBookings` / `DefaultMinBookingsHoursBefore`, both or neither; its own `SetTenantMinBookingsDefaultCommand`, so saving the format cannot clear it). It is a pre-fill, never a rule: the wizard for a NEW class opens with the switch on and these values; a class being edited, resumed or cloned is left as it is, and later changes here touch no class. Off (nothing stored) = new classes start with the switch off. **Reminder hours (D52-X90, #7677, board `PoliciesLowAttendance`):** under the same group, always drawn with it (the same flag), the row «Нагадувати, що записів мало, за, год до початку» — segments 3·6·12·24, 6 until chosen — and the sentence «Якщо записаних менше мінімуму, нагадаємо керівнику й господарям простору за цей час до початку.» It saves at once, a refusal puts the segment back and says so. Stored on the space (`Tenant.LowAttendanceWarningHours`; its own `SetTenantLowAttendanceHoursCommand`, so saving the minimum rule cannot touch it), read by `LowAttendanceWarningSweeper` per class: a class in a rented hall takes the hall's hours, a class with no space 6. Only the owner and administrators reach `space-bookings`, so only they see and change it.
- **D52-X104 (#13155, boards `PoliciesMinBookings`, `PoliciesLowAttendance`, `PoliciesMinBookingsNothing`) — the rule is one of three, and the switch «Скасовувати заняття» is gone.** «Мало записів» is a choice «Нічого / Нагадати / Скасувати» (segments, as the hours rows). «Нічого» is the default and draws no further row; «Нагадати» draws the minimum stepper and the reminder hours row of D52-X90 and cancels nothing; «Скасувати» draws the minimum and «Перевіряємо за» of D52-B1 and sends no reminder. Auto-cancel and the reminder are never both on for one class.

## Which cancellation window applies

A booking is cancellable until `class start − window`, and there are two windows because a class has one of two owners. **A class held in a studio answers to the studio's window; a class with no studio answers to its teacher's.** The shape of the class decides — never which of the two numbers is larger, and never who is looking:

| The class | Window | Set in | Resolved by |
|---|---|---|---|
| in a studio (slot has a `TenantId`) | the studio's (`Tenant.CancellationWindowHours`, default 4h) | Простір → Заняття (`space-bookings`) | `BookingAdminClient.GetCancellationWindowAsync` |
| venue-less (slot has no `TenantId`, owned by a practitioner) | the owning teacher's (`PractitionerProfile.CancellationWindowHours`, default 4h) | Викладач → Заняття (`teacher-bookings`) | `BookingAdminClient.GetVenuelessCancelEligibilityAsync` |

A teacher who also leads a class inside a studio is held to the studio's window for that class; their own window never loosens or tightens it. Pinned by `BookingDetailTests.WhichWindowApplies_FollowsWhetherTheClassHasAStudio`, which gives the two windows different values for one class start and varies only whether the class has a studio.

## Hard gates inside the tree

`SettingsPage` resolves the gates before any category mounts (the gate checks and the bodies' own loads share one circuit-scoped DbContext, #2453), in the order MainLayout applies them: **account key** (`ShellGateState` category `security`) → **new-account name** (`?gate=new-account`, category `profile`, the form is `NewAccountGateBody`) → **disciplines** for the ACTIVE facet (`StudentOnboardingState` / `PractitionerGateState` / `AdminDisciplineGateState`; a Teacher or Host is exempt from the student gate, #2687). While a gate holds, every other category is `Locked` and the nav-dock is locked (`ShellGateState`), and a connect-round-trip outcome that the forced category cannot show is stated above the ring (#3978). The first visible category, when nothing is requested, is «Профіль».

A first-load deep link whose `?active=` names a category one facet owns opens on that facet (`MainLayout.ResolveFacetFromRoute`, one-time, #4793); the teacher and host gate layouts switch to their own facet before bouncing into the tree. **#9332 layer 2 (DEC-395):** the facet the gates are resolved for comes from the category in the address (`SettingsTree.OwningFacet`) or, when the address names none, from what the person holds (the space when they own one) — not from `ActiveFacetState`, so `PractitionerGateLayout` / `AdminDisciplineGateLayout` need no switch.

## «Було → стало» — complete inventory mapping

No empty cells: every row has a new home or an explicit "removed because…". Principles: **dedupe** = one of the five cross-ring duplicates collapsed into Акаунт; **moved**; **catalog** = offering→settings; **feed** = occurrence stays a feed cell; **people** = unified «Люди» (#6949); **profile-absorb** = profile-edit absorbed (#6958); **link** = stays its own route, linked; **deleted**.

### Учень (`/me/settings`)

| # | Було | Стало | Principle |
|---|---|---|---|
| S1 | security | Акаунт → Безпека (телефон = key gate) | dedupe |
| S2 | personalInfo (імʼя, соцмережа, місто) | Акаунт → Профіль | dedupe |
| S3 | disciplines (learn) + `/me/settings/disciplines` | Учень → Дисципліни (disciplines gate) | moved |
| S4 | payments «Способи оплати» | Учень → Оплата | moved |
| S5 | followers (block/unblock) | «Люди» → `student-people` → Підписники (done #6950; **removed from the student lens by #7056**) | people |
| S6 | teacherChannel | «Викладачі» (`student-people`, #7118) → teachers; consent = header block (+ «Взяти з профілю», DEC-169); revoke = «Закрити доступ» (done #6950) | people |
| S7 | notifications | Акаунт → Сповіщення — перебудовано (#7055), role-scoped (#7117): фасет-фільтр прибрано; рядки вчителя — у Викладач → Сповіщення (`teacher-notifications`), хоста — у Простір → Сповіщення студії; способи сповіщення з бренд-іконками в «⋯» | dedupe |
| S8 | appearance | Акаунт → Вигляд | dedupe |
| S9 | privacy (cookie, копія, видалення) | Акаунт → Безпека → Приватність | dedupe |
| S0 | `/me/settings/profile` (імʼя нового акаунта) | Акаунт → Профіль via `?active=profile&gate=new-account` | moved (profile gate) |

### Викладач (`/practitioner/settings`)

| # | Було | Стало | Principle |
|---|---|---|---|
| T1 | security | Акаунт → Безпека | dedupe |
| T2 | personalInfo | Акаунт → Профіль | dedupe |
| T3 | disciplines (teach) | Викладач → Дисципліни (gate) | moved |
| T4 | practice (read-only) | **ВИДАЛЕНО** — category removed (#6946); PracticeQualities calc removed (#6947, DEC-164) — the aura reads `DisciplineMastery` | deleted |
| T5 | trust | **ВИДАЛЕНО з налаштувань** → private feed cell «Довіра» in the Teacher ring (#6948 — `pages/me/feed/spec.md`); `?active=trust` redirects to `/me/feed?group=trust` | deleted-as-category |
| T6 | clients | «Люди» → `teacher-people` (done #6950) | people |
| T7 | googleCalendar | Викладач → Google Календар | moved |
| T8 | followers | «Люди» → `teacher-people` (done #6950) | people |
| T9 | bookings (строк скасування) | Викладач → Заняття (venue-less window) | moved |
| T10 | payments (independent) | Викладач → Біллінг | moved |
| T11 | subscription (independent) | Викладач → Біллінг | moved |
| T12 | publicFeed (independent) | Викладач → Публічний фід | moved |
| T13–T15 | notifications, appearance, privacy | Акаунт → Сповіщення / Вигляд / Безпека→Приватність | dedupe |

### Редагування профілю (`/practitioner/profile/edit`)

| # | Було | Стало | Principle |
|---|---|---|---|
| E1 | main (про себе, slug з попередженням, «Практикую з (рік)») | Акаунт → Профіль (slug + year preserved) | profile-absorb (#6958) |
| E2 | social | Акаунт → Профіль (соцмережі) | profile-absorb |
| E3 | gallery (до 12, «зробити головним») | **Gallery stays a Profile concern** (own-mode gallery on the hero, §5a #2324); **аватар moves** to Акаунт → Профіль (#7059 — reverses the avatar half of #2324) | gallery: stays on Profile · avatar: profile-absorb |

### Хост — «Ваш акаунт» (`/admin/settings`)

| # | Було | Стало | Principle |
|---|---|---|---|
| H1 | security | Акаунт → Безпека | dedupe |
| H2 | personalInfo | Акаунт → Профіль | dedupe |
| H3 | appearance | Акаунт → Вигляд | dedupe |
| H4 | privacy | Акаунт → Безпека → Приватність | dedupe |

### Хост — «Студія: …»

| # | Було | Стало | Principle |
|---|---|---|---|
| H5 | studio (logo, checklist, address, GBP, cancel window, про, social, gallery, disciplines, social login, public feed) — #7060: one address field, disciplines editor removed from here | Простір → Профіль простору (GBP = field); cancel-window → Простір → Заняття (done #6957); disciplines → Простір → Дисципліни | moved + GBP field |
| H6 | spaces (link venues) | Простір → Приміщення (Зал→Приміщення, #7052 supersedes #6943's Кімната) | moved + vocab |
| H7 | instructors (link) | Простір → Викладачі (Інструктор→Викладач, #7052 supersedes #6943's Ведучий) — card grid since #7061 | moved + vocab |
| H8 | disciplines (studio gate) | Простір → Дисципліни (gate) | moved |
| H9 | telegram | Простір → Telegram | moved |
| H10 | messenger | Простір → Messenger | moved |
| H11 | payments (email чеків, час оплати, пробне, online providers Pro, виплати) | Простір → Налаштування платежів (providers, термінали, виплати, email чеків); час оплати + пробне → Простір → Заняття | moved |
| H12 | integrations | Простір → Інтеграції | moved |
| H13 | subscription (план, скасувати, спосіб оплати, особа що підписує, КЕП, історія рахунків) | Простір → Підписка і тарифи (own tab, #7064 — the #6953 merge with payments is reversed) | moved |
| H11′ | help captions under the cancellation fields, group headings + intro paragraphs in «Заняття» (#6957 carried them over) | removed — §5b rules 1–2 (#7062); label per row, no prose between rows. Parity teacher ↔ space: [`SpaceBookingSettingsBody` spec](../../components/SpaceBookingSettingsBody/spec.md#parity-teacher--space) | polish |
| H5′ | two hand-rolled «Соцмережі» editors — seven stacked `FlowLineField`s in `PersonalInfoSettingsBody` (#5514) and in `StudioSettingsBody` (#5499) | one shared component, [`SocialLinks`](../../components/SocialLinks/spec.md) (#7051): seven brand keys, one editor open at a time, per-network validation before the change is raised, copy of the full URL. **Wired in both bodies by #7051** (a shared component with no call site fails the dead-component guard); #7059/#7060 keep the rest of those two profiles | one component |
| H14 | notifications (особисті + типові студії) | особисті → Акаунт → Сповіщення (перебудовано #7055, див. NotificationsSettingsBody/spec.md); типові → Простір → Сповіщення студії | dedupe + split |

### Поза кільцями

| # | Було | Стало | Principle |
|---|---|---|---|
| L1 | cell `learning-paths` | Викладач → Плани навчання (catalog) | catalog |
| L1′ | studio-owned plans (`PlanOwner.Studio`, `/admin/learning-paths/*`) — left with no index when #6954 removed the dual-source cell | Простір → Плани навчання студії (catalog, #7034; owner ruling 2026-10-07: keep studio plans, not deprecate) — same body as L1 in studio mode, mirroring C1/C2 | catalog |
| L2 | editor `/*/learning-paths/new\|{id}` | **Stays a form** — the plan sheet itself (board LearningPlanDetail), reached from a catalog row and its create trigger; «Створити» lands on the new plan's sheet (#12528) | form |
| L3 | ~~`LearningPathDetail`~~ | **Removed** (#12528) — the plan sheet (L2) shows the students and their progress (board LearningPlanDetail) | — |
| L4 | `enrollments` | **Stays in feed** (records of enrollment are events) | feed |
| M1 | «Видані» (issued memberships) | **Stays in feed** (`/me/feed?group=memberships`) | feed |
| M1′ | «Види» (membership-plan catalog, #6267) | Простір → Абонементи (catalog) | catalog (reverses #6267) — done #6955; **ordered directly after «Заняття» in the tree (ring and master list read one order — #7062)**; the feed cell keeps «Видані» only and `?group=membership-plans` / `?group=memberships&view=plans` / `/admin/memberships/plans` all redirect to `/settings?active=membership-plans` |
| M2 | forms `/admin/memberships/new\|{id}/edit` | **Stays forms** | form |
| C1 | «Контент» студії (`/admin/content*`, public `/pages/{TenantSlug}/{Slug}`) | Простір → Сторінки студії (catalog); public render + editor stay | catalog (reverses #2510) |
| C2 | «Сторінки» вчителя (`/practitioner/content*`, `/p/{ActorSlug}/pages/{PageSlug}`) | Викладач → Сторінки (catalog); public render + editor stay | catalog |
| P1 | `products` + `/admin/shop/products*` | Простір → Магазин (catalog, Pro-gate kept); editor stays | catalog |
| P2 | `orders` | **Stays in feed** (`/me/feed?group=orders`) | feed |
| A1 | `achievements` | **Stays in feed, hidden by #6945** (model in #6274) — see decision 1 | feed (hidden) |
| O1 | `/admin/settings/billing/plans` | **Stays own route**, linked from Простір → Підписка і тарифи | link |
| O2 | `/practitioner/venues*` | **Stays own route**, linked from Простір → Приміщення | link |
| O3 | `/practitioner/instructors*` | **Stays own route**, linked from Простір → Викладачі | link |
| O4 | `/practitioner/collaborations*` | **Stays own route** — lifecycle mgmt; linked from Простір / «Люди» | link |
| O5 | `/practitioner/students/invite` | **Stays own route**, linked from «Люди» | link |
| O6 | `/activate`, `/onboarding/host` | **Stays** — facet activation/onboarding (account menu, §1) | unchanged |
| O7 | абонементи учня — factrow in `StudentProfilePage` (#2903) | **Stays on profile** as an indicator | unchanged |
| O8 | header menu (активація · налаштування · Pro · платформа · відгук) | **Stays header account menu**; now also hosts **Профіль** (moved off dock) and «Налаштування» → `/settings` | unchanged + profile added |

## Hard-gate deep-links (epic AC)

1. key gate (телефон) → `/settings?active=security`
2. new-account name gate → `/settings?active=profile&gate=new-account`
3. disciplines gate → `/settings?active=disciplines` (student) · `?active=teach-disciplines` (teacher) · `?active=space-disciplines` (host)

## Discrepancies / backlog

- #1890 — route unification; this spec closes it (one `/settings`, three redirects).
- #6274 — gamification model decides the achievements placement (decision 1); until then A1 stays a hidden feed cell (#6945).
- #6959 — discipline filters in feeds will later replace the disciplines hard-gate (backlog).
- #6957 / #6978 — online «решта» configuration (decision 5).
- Open owner confirmations recorded as team defaults 2–9 above; `SettingsCategoryCoverageTests` (decision 8) awaits ratification.

## The head stays, the rows scroll (#9462, page-canon §2)

> **D52-X105 (#13146):** on «Профіль і вхід» the name field is labelled «Імʼя та прізвище» (boards `SettingsProfile`, `SettingsAvatar*` and their desktop ones), as at registration and in the student's profile checklist.

The settings surface is a list page on the shared mechanism (`flow-list-page`): the list's title («Налаштування», or the place's «‹» head) stays and the groups scroll (`sgl-scroll`); on a category the «‹ Назад» row stays and the category's body (`stg-body` — «Ведучі» and every other category) is the one scroller. On a wide screen the list column keeps its title and the panel beside it owns its body's scroll. **The panel's head (#10828 layer 3c-3, owner 2026-12-11, board `DeskSettingsProfile`):** from 768 px the panel opens with the open section's head: an 11/700 uppercase eyebrow (the list group's heading — «Акаунт», «Простір · <name>»; none in a place's settings), a 30 px Cormorant name (the open row's label, or, for a category with no row such as «Приватність», its own label), and, from 1024 px with the rail, the «?» help key at the right end of that row. The key is not in the list column: the list is the navigation between sections, the panel is the page the article speaks of. On narrow the head is not drawn; «‹ Назад» stays the panel's first row. The surface keeps the spacing it had (4 px above the content area's 12 on a phone; 12 and 24 px sides from 768). Measured at 390, 1000 and 1440 in both themes.
