# Инвентаризация профилей практика, студента и студии — материал для редизайна

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-11 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`

**Что это.** Инвентаризация текущего состояния, без изменений кода и канона. Каждое утверждение — со ссылкой `файл:строка`.
Пути — от корня репозитория. Где в тексте стоит голое имя файла, это (если не сказано иное):
`Profile.razor`, `SettingsShell.razor`, `ProfileEventRow.razor` → `src/Web/FlowOS.Web/Components/Shared/`;
`PractitionerProfilePage.razor` → `…/Components/Pages/Profile/`; `StudentProfilePage.razor` → `…/Pages/Student/`;
`PractitionerPublicProfilePage.razor`, `StudioPublicHomePage.razor`, `PractitionerDirectoryPage.razor` → `…/Pages/Public/`;
`PersonalInfoSettingsBody.razor`, `StudioSettingsBody.razor`, `RoomsSettingsBody.razor`, `InstructorsSettingsBody.razor`, `ProfileGalleryEditBody.razor` → `…/Shared/Settings/`;
`ProfileHeroClient.cs`, `ProfileHeroDto.cs`, `ProfileMetaFormatter.cs` → `src/Web/FlowOS.Web/Profile/`;
`PractitionerClient.cs` → `src/Web/FlowOS.Web/Practitioner/`; `StudioPublicHomeClient.cs` → `src/Web/FlowOS.Web/Scheduling/`;
`PractitionerProfile.cs`, `Tenant.cs`, `Hall.cs`, `StudentProfile.cs`, `FlowOSUser.cs` — доменные файлы одноимённых агрегатов в `src/Modules/**`.
**Чего это не делает:** не предлагает дизайн и не меняет спеки — это вход для анализа и макетирования.

**Как читать ссылки.** Строки сняты на указанном коммите. Если строка ушла — ищите по имени символа.
Утверждение «нигде нет X» означает «поиск `grep` по `src/Web` не нашёл X», с указанием какого поиска; это не доказательство отсутствия
в других модулях. Что не проверено — помечено *не проверено*.

---

## 1. Карта страниц

Колонки: маршрут · файл страницы · layout · auth/policy · роль/facet · own/public · статус спеки · mockup.
«Редирект» = страница ничего не рисует и уходит в другой маршрут (`Kind=redirect` в `docs/ui/sitemap.md`).

### 1.1 Профиль

| Маршрут | Файл | Layout | Auth / policy | Роль / facet | own / public | Спека (статус) | mockup |
|---|---|---|---|---|---|---|---|
| `/practitioner/profile` | `src/Web/FlowOS.Web/Components/Pages/Profile/PractitionerProfilePage.razor:2` | `PractitionerGateLayout` (`:3`) | `PractitionerOrHost` (`:4`) | Teacher; Host (в т.ч. Host без Teacher) | own | `docs/ui/pages/practitioner/profile/spec.md` — «scaffolded — spec pending» (`:12`) | да `pages/practitioner/profile/mockup.html` |
| `/practitioner/profile/edit` | `src/Web/FlowOS.Web/Components/Pages/Practitioner/EditProfilePage.razor:2` | `MainLayout` (`:3`) | `Practitioner` (`:4`) | Teacher | own | `pages/practitioner/profile/edit/spec.md` — «live — gallery-only since #6958» (`:12`) | **нет** (спека `:9`: «none authored») |
| `/me/profile` | `src/Web/FlowOS.Web/Components/Pages/Student/StudentProfilePage.razor:2` | `StudentMeLayout` — **не из страницы**, из `src/Web/FlowOS.Web/Components/Pages/Student/_Imports.razor:2` | `[Authorize]` (`:3`) | Student (Teacher/Host сюда не ведёт `FacetRoutes.Profile`, `src/Web/FlowOS.Web/Components/FacetRoutes.cs:20-23`) | own | `pages/me/profile/spec.md` — «scaffolded — spec pending» (`:12`) | да |
| `/p/{Slug}` | `src/Web/FlowOS.Web/Components/Pages/Public/PractitionerPublicProfilePage.razor:2` | `LandingLayout` (`:3`) | `[AllowAnonymous]` (`:4`) | публичный просмотр Teacher | public | `pages/p/[slug]/spec.md` — «dissolved from spec; trust-signal boundary enforced» (`:12`) | да |
| `/p/{ActorSlug}/pages/{PageSlug}` | `src/Web/FlowOS.Web/Components/Pages/Public/PlatformContentPublicPage.razor` | `LandingLayout` | anon | public (страница Content Hub практика) | public | `pages/p/[ActorSlug]/pages/[PageSlug]/spec.md` | да |
| `/practitioners` | `src/Web/FlowOS.Web/Components/Pages/Public/PractitionerDirectoryPage.razor:2` | `LandingLayout` | anon | любой посетитель | public | `pages/practitioners/spec.md` (886 строк; «two feeds switched by a FlowRing, #6706») | да |
| `/s/{Slug}` | `src/Web/FlowOS.Web/Components/Pages/Public/StudioPublicHomePage.razor:2` | `LandingLayout` | anon | публичный просмотр студии | public | `pages/s/[Slug]/spec.md` — «built (#3629)» (`:12`) | да |
| `/s/{Slug}/classes` | `src/Web/FlowOS.Web/Components/Pages/Public/StudioClassesPage.razor:2` | `LandingLayout` | anon | public | public | `pages/s/[Slug]/classes/spec.md` | да |
| `/me/event/{SlotId:guid}` | `src/Web/FlowOS.Web/Components/Pages/Student/EventDetailPage.razor:5` | `StudentMeLayout` (через `_Imports`) | `[Authorize]` (`:6`) | Student и пр. | own/peer (деталь занятия) | `pages/me/event/[SlotId]/spec.md` — «scaffolded» | да |
| `/me/feed` | `src/Web/FlowOS.Web/Components/Pages/Student/FeedPage.razor:2` | `StudentMeLayout` (через `_Imports`) | `[Authorize]` (`:3`) | все facet | own | `pages/me/feed/spec.md` — «spec — feed-IA model (#2061)» | да |
| `/discover` | `src/Web/FlowOS.Web/Components/Pages/DiscoverPage.razor:2` | `MainLayout` (по умолчанию) | `[Authorize]` (`:3`) | все | — | `pages/discover/spec.md` — «retired as a page (#1986)» | да, но «draws nothing» (спека `:11`) |

### 1.2 Настройки профиля / простора

| Маршрут | Файл | Layout | Auth / policy | Роль / facet | Спека (статус) | mockup |
|---|---|---|---|---|---|---|
| `/settings` (единое дерево) | `src/Web/FlowOS.Web/Components/Pages/Settings/SettingsPage.razor:2` | `MainLayout` (`:3`) | `[Authorize]` (`:4`); видимость секций по **активному** facet (`src/Web/FlowOS.Web/Settings/SettingsTree.cs:165-175`) | все; секции Акаунт · Учень · Викладач · Простір | `pages/settings/spec.md` — «shell built (#6951)» | да |
| `/me/settings` | `src/Web/FlowOS.Web/Components/Pages/Settings/LegacySettingsRoutes.razor:2` | `MainLayout` | `[Authorize]` | — | `pages/me/settings/spec.md` — «live» (описывает несуществующий файл, см. §6) | да |
| `/practitioner/settings` | там же `:3` | `MainLayout` | `[Authorize]` | — | `pages/practitioner/settings/spec.md` — «live» (то же) | да |
| `/admin/settings` | там же `:4` | `MainLayout` | **`[Authorize]`** (`:6`), хотя sitemap называет `staff` (`docs/ui/sitemap.md:240`) | — | `pages/admin/settings/spec.md` — «scaffolded» | да |
| `/me/settings/disciplines` | `src/Web/FlowOS.Web/Components/Pages/Student/DisciplinesSettingsPage.razor:2` | `MainLayout` | `[Authorize]` | Student | `pages/me/settings/disciplines/spec.md` | да |
| `/practitioner/settings/disciplines` | `src/Web/FlowOS.Web/Components/Pages/Practitioner/DisciplinesSettingsPage.razor:2` | `MainLayout` | `Practitioner` | Teacher | `pages/practitioner/settings/disciplines/spec.md` | да |
| `/admin/settings/disciplines` | `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/DisciplinesSettingsPage.razor:2` | `MainLayout` | `StudioStaff` (`:4`) | Host | `pages/admin/settings/disciplines/spec.md` | да |
| `/me/settings/profile` | `src/Web/FlowOS.Web/Components/Pages/Student/NewAccountProfilePage.razor:2` | `MainLayout` | `[Authorize]` | любой нового аккаунта (gate DEC-121 (its SMS-only ruling 2 is DEC-122's)) | `pages/me/settings/profile/spec.md` | да |
| `/admin/settings/studio` | `src/Web/FlowOS.Web/Components/Pages/Admin/Settings/StudioSettingsPage.razor:2` | (нет `@layout`; folder default) | `StudioStaff` (из `Admin/_Imports.razor:5`) | Host | `pages/admin/settings/studio/spec.md` — «deep-link fallback (#1890)» | да |
| `/practitioner/media-library` | `src/Web/FlowOS.Web/Components/Pages/Practitioner/MediaLibraryPage.razor:2` | `MainLayout` (`:3`) | `Practitioner` (`:4`) | Teacher | `pages/practitioner/media-library/spec.md` — «retired (#2324)» | **нет** |

Все семь `*/settings*`-маршрутов, кроме `/settings`, — редиректы в `/settings?active=<id>`
(`src/Web/FlowOS.Web/Components/Pages/Settings/LegacySettingsRoutes.razor:22-27`; `…/Student/DisciplinesSettingsPage.razor:13`; `…/Admin/Settings/StudioSettingsPage.razor:10`).

### 1.3 Сущности простора, которые хост правит вне `/settings`

| Маршрут | Файл | Layout | Auth | Что правит |
|---|---|---|---|---|
| `/practitioner/venues`, `/practitioner/venues/new` | `src/Web/FlowOS.Web/Components/Pages/Practitioner/VenuesPage.razor:2`, `CreateHallPage.razor:2` | `PractitionerGateLayout` (из `Practitioner/_Imports.razor:2`) | `PractitionerOrHost` (`:11`) | приміщення (зал): имя · вместимость · оборудование · фото |
| `/practitioner/instructors`, `/practitioner/instructors/new` | `InstructorsPage.razor:2`, `CreateStudioInstructorPage.razor:2` | то же | то же | викладачі студии без аккаунта (имя · аватар) |
| `/onboarding/host` | `src/Web/FlowOS.Web/Components/Pages/Onboarding/HostOnboardingPage.razor` | `AccountLayout` | auth | создание простора (*не проверен в этом проходе*) |

> Важное для редизайна: **хост редактирует залы и викладачів по маршрутам `/practitioner/*`**, хотя тело списка уже живёт в настройках
> (`src/Web/FlowOS.Web/Components/Shared/Settings/RoomsSettingsBody.razor`, `InstructorsSettingsBody.razor`). Карточки в настройках только читают и ссылаются
> (`InstructorsSettingsBody.razor:5-9`, `RoomsSettingsBody.razor:45-81`).

### 1.4 Как человек попадает на свой профиль (фактически)

- Дока из трёх ключей: Актуальне · Меню · Календар (`src/Web/FlowOS.Web/Components/Shared/FlowDock.razor:88,100,121`); профиля там нет.
- Плитка «Профіль» живёт в **launcher sheet**: `FacetRoutes.Profile(Facets.Active ?? Student)` (`src/Web/FlowOS.Web/Components/Shared/LauncherSheet.razor:253-260`).
  Teacher/Host → `/practitioner/profile`, остальные → `/me/profile` (`src/Web/FlowOS.Web/Components/FacetRoutes.cs:20-23`).
- Меню аккаунта содержит «Налаштування», «Pro», платформенные ссылки (`src/Web/FlowOS.Web/Components/Shared/FlowAccountMenu.razor:29,40,58`) — **не «Профіль»**.
- «Редагувати» на `/practitioner/profile` ведёт в `/settings?active=profile` (`src/Web/FlowOS.Web/Components/Pages/Profile/PractitionerProfilePage.razor:173`),
  «галерея» — отдельной ссылкой в `/practitioner/profile/edit?active=gallery` (`:177`), «Переглянути публічно» — `/p/{slug}` (`:171`).
- У студента нет «Редагувати» вообще (`StudentProfilePage.razor:62-76` не передаёт `EditHref`).

---

## 2. Матрица полей

Условные обозначения: **Показ** — где пользователь видит значение; **Правка** — где его можно изменить;
**Хранение** — сущность.поле; **Роли** — для кого поле существует. «—» = нет.

| Поле | Показ | Правка | Хранение | Роли |
|---|---|---|---|---|
| **Имя** | hero `.pf-name` (`src/Web/FlowOS.Web/Components/Shared/Profile.razor:57`) на `/practitioner/profile` и `/me/profile`; `/p` `<h1>` (`PractitionerPublicProfilePage.razor:98`); строка каталога (`PractitionerDirectoryPage.razor:188`); строка преподавателя на `/s` | настройки → «Профіль» (`src/Web/FlowOS.Web/Components/Shared/Settings/PersonalInfoSettingsBody.razor:93-100`); пишет **в оба профиля** (`:267-269`); при `?gate=new-account` — `NewAccountGateBody` | **две копии**: `PractitionerProfile.DisplayName` (`src/Modules/Practitioner/…/PractitionerProfile.cs:24`) и `StudentProfile.DisplayName` (`src/Modules/Relationships/…/StudentProfile.cs:17`); у `FlowOSUser` имени нет (`src/Web/FlowOS.Web/Profile/ProfileHeroClient.cs:76-77`) | Teacher · Student; Host-only — берётся из StudentProfile (`ProfileHeroClient.cs:78-80`) |
| **Slug** | URL `/p/{slug}`; в настройках как read-only «Ваша сторінка» + копия/открыть (`PersonalInfoSettingsBody.razor:149-161`) | **нет редактора в UI**: поле убрано (`PersonalInfoSettingsBody.razor:17-18`, #7115); `SetSlugAsync`/`IsSlugAvailableAsync` существуют в клиенте (`src/Web/FlowOS.Web/Practitioner/PractitionerClient.cs:32-33`), но вызовов из `.razor` нет (grep по `src/Web`) | `PractitionerProfile.Slug` (`PractitionerProfile.cs:25`); для студии `Tenant.Slug` (`Tenant.cs:38`) — вызова `ChangeSlug` из Web не найдено | Teacher; Host (Tenant) |
| **Аватар (лицо человека)** | hero (`Profile.razor:224-226`, `Size=140`); `/p` hero (`PractitionerPublicProfilePage.razor:94-96`); каталог (`:185`, 36px); строки событий | **два места**: инлайн-FlowUpload в hero (`Profile.razor:30-50`; обработчики `PractitionerProfilePage.razor:325-362`, `StudentProfilePage.razor:207-229`) **и** «Профіль» в настройках с «Видалити» (`PersonalInfoSettingsBody.razor:54-87`) | одно поле: `FlowOSUser.AvatarRef` (`src/Modules/Platform/…/FlowOSUser.cs:50`) через `IPersonAvatarClient` (`ProfileHeroClient.cs:122`); на роли лица нет (`PractitionerProfile.cs:28-40`) | все роли |
| **Лого студии** | hero `/s` (`StudioPublicHomePage.razor:96-105`); строка каталога (`PractitionerDirectoryPage.razor:272-274`); строки «Де викладає» | `StudioSettingsBody.razor:104` | `Tenant.LogoRef` (`Tenant.cs:68`) | Host |
| **Город** | hero meta (`ProfileMetaFormatter.cs:25-26`); **не показывается на `/p`** — `PublicPractitionerProfileDto` не несёт `Location` (`src/Modules/Practitioner/…/PublicPractitionerProfileDto.cs:8-22`) | настройки → «Профіль» `PlaceSuggestField` (`PersonalInfoSettingsBody.razor:103-108`), пишет во все найденные профили (`:368-374`); для студии — адрес (см. ниже) | `PractitionerProfile.Location` (`:43`), `StudentProfile.Location` (`:20`); `Tenant.AddressLocality` (`:42`). Аккаунт без обоих профилей **не может его записать** (`PersonalInfoSettingsBody.razor:360-365`) | Teacher · Student; Host — только если есть один из профилей |
| **Bio («Про себе»)** | свой profile (`Profile.razor:104-107`); `/p` (`PractitionerPublicProfilePage.razor:108-110`); у студента нет | настройки → «Профіль», только при наличии PractitionerProfile (`PersonalInfoSettingsBody.razor:130,134-139`) | `PractitionerProfile.Bio` (`:48`); студенческого bio **нет в модели** (`StudentProfile.cs:15-38`) | Teacher |
| **Дисциплины** | hero `.pf-discs` (`Profile.razor:69-72`, clamp 2 строки); `/p` (`:101-105`); каталог (`PractitionerDirectoryPage.razor:191-203`); от них же считается **аура** (`ProfileHeroClient.cs:104-117`) | **три редактора, три хранилища**: Student «Дисципліни», Teacher «Дисципліни», Space «Дисципліни» (`SettingsTree.cs:108,112,124`; `SettingsPage.razor:88,99,136`) | `StudentProfile.DisciplinePreferences` (`:19`); `PractitionerProfile.Disciplines` (`:79`); для простора `place_characteristics` через `SetDisciplinesWelcomedAsync` (`src/Web/FlowOS.Web/Admin/StudioSettingsClient.cs:69`) | по facet |
| **Стаж** | hero meta «N років» (`ProfileMetaFormatter.cs:34-35`); **на `/p` нет** | **редактора в UI нет** с #7145 (`PersonalInfoSettingsBody.razor:19-20`); `SetPracticeSinceAsync` без вызовов из `.razor` (`PractitionerClient.cs:40`) | `PractitionerProfile.PracticeSince` (`:54`) — но у **студента** то же слово считается иначе: годы с регистрации `WholeYearsSince(CreatedAtUtc)` (`ProfileHeroClient.cs:193`) | Teacher (заявлено) · Student (производное) |
| **Галерея** | hero-барабан (`Profile.razor:117-131`); `/p` (`PractitionerPublicProfilePage.razor:178-185`); `/s` — **склейка** `Tenant.Gallery` + `Hall.PhotoUrl` (`StudioPublicHomePage.razor:208`, `StudioPublicHomeClient.cs` примечание к `GalleryImages`) | Teacher: `/practitioner/profile/edit?active=gallery` (`ProfileGalleryEditBody.razor:180-304`, максимум 12 — `:71`); Host: внутри «Профіль простору» (`StudioSettingsBody.razor:224-263,1056,1112`) | `PractitionerProfile.Gallery` (`:80`); `Tenant.Gallery` (`Tenant.cs:110`) | Teacher · Host; Student галереи нет (`StudentProfilePage.razor:71`) |
| **Фото по умолчанию** | барабан открывается на нём (`Profile.razor:128`); **на `/p` нет** — DTO его не несёт (комментарий `PractitionerPublicProfilePage.razor:176-177`) | то же место, что галерея («зробити головним», `ProfileGalleryEditBody.razor:304`; `StudioSettingsBody.razor:1112`) | `PractitionerProfile.DefaultGalleryItem` (`:77`); `Tenant.DefaultGalleryItem` (`Tenant.cs:115`) | Teacher · Host |
| **Соцсети (много)** | `/p` — ключи на плашке (`:148-156`); `/s` (`StudioPublicHomePage.razor:137-`); **в своём профиле — нигде** (`Profile.razor` не принимает соцсети) | настройки → «Профіль» `SocialLinks`, только при PractitionerProfile (`PersonalInfoSettingsBody.razor:144-147`); студия — `StudioSettingsBody.razor:216` | `PractitionerProfile.SocialLinks` (`:86`); `Tenant.SocialLinks` (`Tenant.cs:103`); 7 сетей (`SocialNetwork.cs:20-`) | Teacher · Host |
| **Соцсеть (одна ссылка студента)** | **нигде не найдено** вне настроек (grep `SocialMediaLink` по `src/Web`, исключая `Settings/`, `Identity`) — *не проверено* для PeopleClient/CRM | настройки → «Профіль», только Student без practitioner-профиля (`PersonalInfoSettingsBody.razor:116-123`) | `FlowOSUser.SocialMediaLink` (`FlowOSUser.cs:69`) — **отдельное хранилище** от `SocialLinks` | Student |
| **Телефон** | `/s` — ключ «Позвонить» (`StudioPublicHomePage.razor:170-173`); для человека телефон — **ключ входа**, не поле профиля | студия: `StudioSettingsBody.razor:268`; человек: «Безпека» (`SecuritySettingsBody`) | `Tenant.Telephone` (`Tenant.cs:44`); телефон аккаунта — Identity; раскрытие телефона учителю — `StudentProfile.DisclosedTeacherPhone` (`:32`) | Host · все (как ключ) |
| **Адрес** | `/s` строка адреса (`:124-126`) + ключ карты (`:165-167`) | `StudioSettingsBody.razor:153-159` (`AddressMapPicker`) | `Tenant.StreetAddress`/`AddressLocality`/`Coordinates` (`Tenant.cs:41-43`) | Host; у практика адреса нет |
| **Залы: название · вместимость** | у хоста в своём профиле — чипы `name · capacity` (`PractitionerProfilePage.razor:86-94`, DTO `HallSummary` `ProfileHeroClient.cs:96`); карточки в «Приміщення» (`RoomsSettingsBody.razor:45-81`); **на публичном `/s` не показываются** (в `StudioPublicHomePage.razor` нет упоминаний залов) | `/practitioner/venues/new` и `?edit={id}` (`CreateHallPage.razor:48-57`, `VenuesPage.razor:250-252`) | `Hall.Name`/`Capacity`/`Equipment` (`src/Modules/Scheduling/…/Hall.cs:15-17`) | Host |
| **Залы: welcomed-дисциплины** | **нигде** (канон обещает, `docs/ui/page-canon.md:123`) | **нигде** в `.razor` (`DisciplinesWelcomed` встречается только в командах/DTO/EF) | `Hall.DisciplinesWelcomed` (`Hall.cs:31`) | Host |
| **Фото залов** | карточка «Приміщення» (`RoomsSettingsBody.razor:45-47`); `/s` — внутри галереи (`StudioPublicHomeClient.cs`) | `CreateHallPage.razor:64` (FlowUpload) | `Hall.PhotoUrl` (`Hall.cs:18`) — **URL-строка**, в отличие от `Tenant.LogoRef` (ключ медиа; обоснование `Tenant.cs:56-67`) | Host |
| **Описание студии** | `/s` «Про простір» (`StudioPublicHomePage.razor:191-195`) | `StudioSettingsBody.razor:202` | `Tenant.About` (`Tenant.cs:73`) | Host |
| **Абонементы** | `/s` (`StudioPublicHomePage.razor:272-309` + JSON-LD `:60`); у студента — факт-строка `AssistRow` на `/me/profile` (`StudentProfilePage.razor:82-107`); у практика — нет | настройки Простір → «Абонементи» (`SettingsPage.razor:151-153`; редактор `/admin/memberships/plans/*`) | модуль Memberships, `MembershipPlan` | Host (каталог) · Student (факт) |
| **«Перше заняття» / цена** | `/s` строка условия (`StudioPublicHomePage.razor:225-227`); `/p` — бейдж в заголовке или метка на строке, **только для занятий, привязанных к студии** (`PractitionerPublicProfilePage.razor:202-225`); цена занятия — на каждой строке (`:234-241`) | пробное — только студия: `SpaceBookingSettingsBody.razor` (28 упоминаний `Trial`); у независимого практика редактора пробного **нет** (`BookingSettingsBody.razor` — 0 упоминаний) | политика Payments `TenantTrialPolicy` (tenant-scope) | Host |
| **Расписание** | `/s` 5 ближайших (`UpcomingSlotLimit = 5`, `StudioPublicHomeClient.cs:113`) · `/s/classes` · `/p` «Заняття» (`:199-255`, cap + «показати ще»); в **своём** профиле практика — только **прошедшие** занятия (`PractitionerProfilePage.razor:96-128`) | создание/правка слота: `/admin/schedule/*`, `/practitioner/events/*` | модуль Scheduling `ScheduleSlot` | Teacher · Host |

### 2.1 Поля, которые правятся в нескольких местах

| Поле | Места | Комментарий |
|---|---|---|
| Аватар | hero `/practitioner/profile` · hero `/me/profile` · «Профіль» в настройках | одно хранилище, три входа; в настройках есть «Видалити», в hero нет |
| Имя | «Профіль» в настройках → пишет в два агрегата | один редактор, **два хранилища**; расхождение между ними возможно |
| Город | один редактор (с #5602), два хранилища | прежние hero- и drum-редакторы убраны (`Profile.razor:82-92`) |
| Дисциплины | три категории настроек, три хранилища | гейт на онбординге — отдельно для каждого facet (`SettingsPage.razor:306-329`) |
| Галерея | практик — в `/practitioner/profile/edit`; студия — в настройках | **единственное поле практика, которое правится вне `/settings`** |
| Профиль студии vs приміщення/викладачі | настройки показывают карточки, правка — маршруты `/practitioner/*` | двухходовка: настройки → маршрут правки → назад |

### 2.2 Поля без редактора вообще

| Поле | Что есть | Чего нет |
|---|---|---|
| Slug практика | показ, копирование | редактор (убран #7115; клиентский метод без вызовов) |
| Slug студии | показ (`StudioSettingsBody.razor:369-377`) | редактор в Web |
| Стаж (`PracticeSince`) | показ в hero; команда и клиент | редактор (убран #7145) |
| `Hall.DisciplinesWelcomed` | доменное поле, команды, DTO | показ и редактор |
| Bio студента | — | поле в модели |
| Город хоста без Teacher/Student-профиля | — | хранилище (`docs/ui/pages/practitioner/profile/spec.md:68-74` фиксирует как «записано, не закрыто») |
| Телефон/адрес практика | — | поле в модели `PractitionerProfile` |

### 2.3 Поля, которые показываются не везде, где логично

| Поле | Свой профиль | Публичная страница |
|---|---|---|
| Город | да | **нет** |
| Стаж | да | **нет** |
| Фото по умолчанию (центр барабана) | да | **нет** (комментарий `:176-177`) |
| Соцсети | **нет** | да |
| Залы (имя · вместимость) | да, у хоста | **нет** (только как фото в галерее) |

---

## 3. Студия (простір)

### 3.1 Что есть

| Сущность / модуль | Поля | Публичная страница | Редактирование |
|---|---|---|---|
| `Tenant` (Platform) `src/Modules/Platform/…/Tenant.cs` | имя `:37` · slug `:38` · статус `:39` · часовой пояс `:40` · улица `:41` · населённый пункт `:42` · координаты `:43` · телефон `:44` · GBP-URL `:45` · лого `:68` · «про простір» `:73` · соцсети `:103` · галерея `:110` · фото по умолчанию `:115` · окно отмены `:87` · формат по умолчанию `:92` · ссылка на встречу `:94` · вход Google/Facebook `:46-47` · email для чеков `:54` | `/s/{Slug}` (`StudioPublicHomePage.razor`) | «Профіль простору» `StudioSettingsBody.razor` (1270 строк) |
| `Hall` (Scheduling) | имя · вместимость · оборудование · фото · welcomed-дисциплины (`Hall.cs:15-31`) | только через фото в галерее `/s` | `/practitioner/venues/new` / `?edit=` |
| `StudioInstructor` (Scheduling) | имя `:16` · связанный актор `:18` · аватар-URL `:22` | строка в «Викладачі» на `/s` (`StudioPublicHomePage.razor:312-330`), ссылка на `/p/{slug}` только если профиль Active (`StudioPublicHomeClient.cs:28`) | `/practitioner/instructors/new` |
| `MembershipPlan` (Memberships) | кол-во визитов · срок · цена | блок «Абонементи» `/s` | «Простір → Абонементи» |
| Политика пробного (Payments) | режим · цена | строка `/s` | «Простір → Заняття» |
| Лиз (`HostLease`) | арендаторы залов | «Преподаватели» на `/s` помечает арендаторов (`StudioPublicHomePage.razor:326-329`) | feed |

### 3.2 Чего не хватает для полноценного профиля студии

Только то, что видно по коду; решение «нужно ли» — за продуктом.

1. **Залы невидимы публично.** `StudioPublicHome` не содержит залов (`StudioPublicHomeClient.cs:39-93`): гость видит их только как кадры в общей галерее, без названия и вместимости.
2. **Нет привязки «зал → дисциплины» нигде.** Канон обещает чипы с дисциплинами (`page-canon.md:123`); данные в `Hall.DisciplinesWelcomed`, показа нет.
3. **Нет «стажа/возраста» студии и её команды-числа** (аналог hero-мета практика). У студии hero-мета — только адрес (`StudioPublicHomePage.razor:124-126`).
4. **Нет единого «режима просмотра как гость»** для хоста: у практика есть «Переглянути публічно» (`Profile.razor:94-97`, #6696); у студии — только ссылка «Відкрити сторінку» в настройках (`StudioSettingsBody.razor:377`).
5. **Профиль студии у хоста — не профиль.** Страница, которую хозяин видит как «свой профиль» (`/practitioner/profile`), показывает его самого (имя, чипы залов, прошедшие занятия студии), а не студию; студию он правит в `/settings?active=space-profile` и видит публично только на `/s/{slug}`.
6. **Нет собственного hero студии в приложении.** `Profile.razor` рассчитан на человека (аватар-круг, `pf-name`, `pf-role`, `pf-discs`); для студии отдельного шаблона нет — на `/s` hero свой (`sh-*` в `StudioPublicHomePage.razor`; компонент `Profile` не используется).
7. **Расписание студии нигде не сворачивается в «профильную» строку** — на `/s` пять строк (`UpcomingSlotLimit`, `StudioPublicHomeClient.cs`), полный список — отдельная страница.

### 3.3 Host без PractitionerProfile (#4735)

- **Что происходит.** `GetPractitionerHeroAsync` собирает hero из человека и tenant, если у аккаунта нет роли Teacher
  (`ProfileHeroClient.cs:73-74` — `null` возвращается только для Teacher без профиля; комментарий `:52-72` объясняет ruling владельца 2026-08-30).
- **Что в итоге показано** (`ProfileHeroClient.cs:124-149`): имя из `StudentProfile` (`:78-80`), аватар человека (`:122`), число проведённых занятий (`:83-85`),
  залы из tenant (`:94-97`), `ShowGallery=false` (`:136`), `HasPractitionerProfile=false` (`:148`), `IsPublic=false` (`:149`),
  `Bio=null`, `Slug=null`, дисциплины пусты.
- **Что скрыто:** «Редагувати» и «галерея», ссылка «Переглянути публічно» (`PractitionerProfilePage.razor:171-177`).
- **Что остаётся пустым:** строки «Заняття в студії» (taught events берутся из `TrustSubjectRef` актора — для хоста без преподавания пусты).
- **Поведение метки роли:** `_isHost = ResolveIsHost(Facets.Active) || !_isTeacher` (`PractitionerProfilePage.razor:270`) — не-Teacher всегда «Хост».
- **Что делает с этим settings:** секция «Простір» видна только при `ActiveFacet==Host && HasSpace` (`SettingsTree.cs:173`).
  Блок практика в «Профіль» (био, соцсети, ссылка) **не рендерится** без PractitionerProfile (`PersonalInfoSettingsBody.razor:130`).
- **Известная дыра** (спека `pages/practitioner/profile/spec.md:68-74`): город у такого хоста записать некуда, если нет ни одного из двух профилей.
- **Живой пример на dev-БД:** `s5.host@demo.flowos.ua` — роль только Host, `practitioner.practitioner_profiles` для его `actor_id` — 0 строк (запрос 2026-10-11).

### 3.4 Teacher + Host (#2057)

- Hero следует **активному facet**: `ResolveIsHost(Facets.Active)` (`PractitionerProfilePage.razor:243`), перезагрузка при смене (`:289-298`).
- Один маршрут `/practitioner/profile` на оба facet (`FacetRoutes.cs:22`); policy `PractitionerOrHost` (`:4`).
- Список под hero зависит от facet: Teacher — «Де викладає» (фокус на студии, `RowEssence=StudioName`), Host — «Заняття в студії» (фокус на преподавателе)
  (`PractitionerProfilePage.razor:181-203`).
- Роль-метка: `Shared["Facet.Host"]` / `Shared["Facet.Teacher"]` (`:162`).
- Состояние «Teacher активен, у хоста есть свой профиль» собирается из одного `PractitionerProfile` — но чипы залов показываются **только** в Host-режиме
  (`:86`: `_isHost && Halls.Count>0`), так что один и тот же человек видит разный набор блоков на одном URL.
- Настройки: секции «Викладач» и «Простір» взаимоисключающи в видимости — **по активному facet, не по ролям** (`SettingsTree.cs:162-175`; спека `docs/ui/pages/settings/spec.md:8,54`).

---

## 4. Карточки и строки

### 4.1 Компоненты, показывающие человека или студию

| Компонент | Файл | Спека | Где используется | Поля |
|---|---|---|---|---|
| `Profile` (hero + списки) | `src/Web/FlowOS.Web/Components/Shared/Profile.razor` | `docs/ui/components/Profile/spec.md` | `/practitioner/profile`, `/me/profile` | имя, роль, дисциплины, мета, bio, аватар, галерея, ссылки edit/public |
| `ProfileEventRow` | `src/Web/FlowOS.Web/Components/Shared/ProfileEventRow.razor` | `components/ProfileEventRow/spec.md` | `PractitionerProfilePage.razor:115-122`, `StudentDetail.razor` | `Focus`, `Element`, `Initial`, `AvatarRef`, `Context`, `Title`, `Detail`, `Trailing`, `Completed`, `Href` (`:60-…`) |
| `AssistRow` | `src/Web/FlowOS.Web/Components/Shared/AssistRow.razor` | `components/AssistRow/spec.md` (168 строк) | настройки (≥8 тел), `StudentProfilePage.razor:88-115`, feed-assist | `Icon`, `ImageSrc`, `Initial`, `Context`, `Title`, `Detail`, `Href`, `Trailing`, `Static`, `Menu` |
| `FlowCard` (строка ленты) | `src/Web/FlowOS.Web/Components/Shared/FlowCard.razor` | `components/FlowFeedItem/spec.md` (словарь, не тип) | `FeedPage.razor`, `FlowCalendar` | событие/человек в ленте; аватар через `FlowAvatar` |
| `CalendarDayRow` | `src/Web/FlowOS.Web.UI/Components/Shared/CalendarDayRow.razor` | — | календарь | `Element`, `Initial`, `AvatarRef`, `Eyebrow`, `Detail`, `Time` |
| `PublicClassCard` | `src/Web/FlowOS.Web/Components/Shared/PublicClassCard.razor` (89 строк) | `components/PublicClassCard/spec.md` | `/s`, `/s/classes` | занятие + `TeacherAvatarRef` |
| `PractitionerDetail` | `src/Web/FlowOS.Web/Components/Shared/PractitionerDetail.razor` (1290 строк) | `components/PractitionerDetail/spec.md` | только `FeedPage.razor` | **деталь человека** в ленте: био-плейсхолдер, подписка, коллаборация, рекомендации, ближайшие занятия |
| `StudentDetail` | `src/Web/FlowOS.Web/Components/Shared/StudentDetail.razor` (386) | `components/StudentDetail/spec.md` | `FeedPage.razor` | имя, основная дисциплина, «establishedAt», шаги плана навчання |
| `SpaceDetail` | `src/Web/FlowOS.Web/Components/Shared/SpaceDetail.razor` (153) | `components/SpaceDetail/spec.md` | `FeedPage.razor` | **свободное занятие**, а не пространство (дата · время · место) |
| `CrmClientDetail` | `src/Web/FlowOS.Web/Components/Shared/CrmClientDetail.razor` (401) | `components/CrmClientDetail/spec.md` | `FeedPage` (клиенты) | клиент студии |
| `FlowAvatar` | `src/Web/FlowOS.Web/Components/Shared/FlowAvatar.razor` (300) | `components/FlowAvatar/spec.md` | 16 `.razor`-файлов (`grep -rl "<FlowAvatar" src/Web`) | `ImageSrc`, `FirstLetter`, `Disciplines` (аура), `Size`, `Practice`, `Ambient` |
| `FlowParticipants` | `src/Web/FlowOS.Web/Components/Shared/FlowParticipants.razor` (183) | `components/FlowParticipants/spec.md` | `EventDetail`, `CreateSlotPage` | список участников |
| Строка каталога (inline) | `PractitionerDirectoryPage.razor:178-205` (`pd-row--person`), `:262-287` (`pd-row--studio`) | `pages/practitioners/spec.md` | `/practitioners` | аватар 36px · имя · до `RowDisciplineCap` дисциплин с цветом элемента · `›` / лого · имя · город |
| Строка преподавателя на `/s` (inline) | `StudioPublicHomePage.razor:425-445` (`TeacherRow`) | `pages/s/[Slug]/spec.md` | `/s` | аватар 36 · имя · «орендує зал» |
| Строка студии на `/p` (inline) | `PractitionerPublicProfilePage.razor:262-284` (`pub-studio-row`) | `pages/p/[slug]/spec.md` | `/p` | лого 36 (squircle) · имя · `›` |
| Строка занятия на `/p` (inline) | `PractitionerPublicProfilePage.razor:213-247` (`pub-session-row`) | там же | `/p` | название · студия · время · цена |
| Карточка зала | `RoomsSettingsBody.razor:45-81` | `components/RoomsSettingsBody/spec.md` | «Приміщення» | фото · имя · `N ос.` · оборудование |
| Карточка викладача студии | `InstructorsSettingsBody.razor:35-50` | `components/InstructorsSettingsBody/spec.md` | «Викладачі» | аватар/заглушка · подпись «без профілю/колаборація» · имя |

> **Замечание.** Строки «человек» реализованы как минимум **шестью разными inline-способами** (`pd-row`, `sh-teacher`, `pub-studio-row`, `per`, `in-card`, `AssistRow`) без общего примитива «строка человека/студии».

### 4.2 ProfileEventRow, AssistRow и закон строки ленты

**Закон строки ленты** — `docs/ui/component-canon.md` §6 «Feed-item (`FlowFeedItem`, z2 canon)» (`:493-507`) и §6a «Стрічка — flow-feed groups» (`:508-542`).
`ProfileEventRow` объявлен «лёгким статичным родственником» `FlowFeedItem` (`ProfileEventRow.razor:2-5`; `components/ProfileEventRow/spec.md:13`).

| Вопрос | `ProfileEventRow` | `AssistRow` | `FlowCard` |
|---|---|---|---|
| Назначение | ретроспективный список в профиле (`ProfileEventRow.razor:2-4`) | действие/факт/навигация, в т.ч. строка настроек (`Trailing` заменяет шеврон — `pages/settings/spec.md` § Row captions) | живая строка ленты |
| Аватар | `FlowAvatar` 36px, фокус `Teacher`/`Studio` → форма (круг/squircle) (`:38-45`, `PractitionerProfilePage.razor:189-199`) | иконка/`ImageSrc`/`Initial` | `FlowAvatar` |
| Ссылка | `Href` → один `<a>` + шеврон (`:16-23`) | `Href`/`OnClick`/`Static` | `OnOpen` |
| Состояния | `Completed` → «✓ Відвідано» | `Static` — факт без действия | глубина/пояс/источник |

**Расхождение, видное прямо в коде:** комментарий `ProfileEventRow.razor:2-4` всё ещё называет сценарий «student «Останні заняття»» —
студенческий профиль его больше не использует (`StudentProfilePage.razor:109-116`, #2905); реальный потребитель — только `PractitionerProfilePage.razor:115` и `StudentDetail.razor`.

---

## 5. Компоненты и шаблоны

### 5.1 `Profile.razor`

- Параметры (`Profile.razor:139-202`):
  идентичность — `DisplayName*`, `RoleLabel`, `Disciplines`, `PrimaryElement`, `ElementBlend`, `Practice`, `AvatarRef`;
  мета — `MetaPrimary` (список, склеивается « · »), `MetaSecondary`;
  галерея — `ShowGallery`, `GalleryRefs`, `DefaultGalleryRef`, `GalleryLabel`, `GalleryAlt`, `GalleryEditHref`, `GalleryEditLabel`;
  режим — `OwnEditable`, `EditHref`, `EditLabel`, `ViewPublicHref`, `ViewPublicLabel`;
  контент — `Bio`, `AboutContent` (слот, `:168`), `ListContent` (слот, `:170`);
  аватар — `AvatarBusy`, `OnAvatarCropped`, `OnAvatarTooLarge`, `OnAvatarUnsupported`, `AvatarEditLabel`.
- **Слоты:** `AboutContent` (между hero/био и галереей, `:109-112`) и `ListContent` (после галереи, `:133-136`).
- **Порядок под hero:** bio (`:104-107`) → `AboutContent` → галерея (`:117-131`) → `ListContent`.
- **`OwnEditable`** включает: загрузку аватара (если есть `OnAvatarCropped`, `:21`), ссылки «Редагувати» (`:89-92`), «Переглянути публічно» (`:94-97`), «редагувати галерею» (`:120-125`).
- **`ShowGallery`** — пускает блок галереи; в own-режиме блок показывается и при 0 фото, если есть `GalleryEditHref` (`:117`).
- **Закрепление (sticky):** закреплены только аватар + имя + роль (`.pf-hero`, `Profile.razor:15-60`, `Profile.razor.css:28`); дисциплины/мета/ссылки прокручиваются (`:68-98`).

### 5.2 `ProfileMetaFormatter`

`src/Web/FlowOS.Web/Profile/ProfileMetaFormatter.cs:20-47`: первая строка = город · «N років» (если `ShowPracticeTime` и `PracticeYears>=1`) · «N занять проведено»;
у студента «відвідано N» уходит во вторую строку (`:39-43`). Плюрализация uk — `UkrainianForm` (`:76-86`). Роль `Host` отдельной ветки не имеет (`:28-35`, #5845).

### 5.3 `IProfileHeroClient` и `ProfileHeroDto`

`ProfileHeroDto` (`src/Web/FlowOS.Web/Profile/ProfileHeroDto.cs:6-46`), все поля:
`DisplayName`, `Location`, `Bio`, `PracticeYears`, `ClassCount`, `ShowPracticeTime`, `ShowGallery`, `GalleryRefs`, `AvatarRef`, `DisciplineNames`,
`PrimaryElement`, `AuraWeights`, `IsHost`, `Slug`, `AttendedEvents`, `TaughtEvents`, `Halls`, `DefaultGalleryRef`, `HasPractitionerProfile`, `IsPublic`.
Клиент: `GetPractitionerHeroAsync(actorId, isHost, hostTenantId, isTeacher)` (`ProfileHeroClient.cs:42`) и `GetStudentHeroAsync(actorId)` (`:152`).
`ProfileEventItemDto` (`Profile/ProfileEventItemDto.cs`): `SlotId`, `Title`, `StartUtc`, `EndUtc`, `StudioName`, `InstructorDisplayName`, `HallName`, `CapacityTotal`,
`InstructorPhotoUrl`, `StudioPhotoUrl`, `DisciplineElement`, `PresentCount` (`ProfileHeroClient.cs:280-293`). `HallSummary(Id, Name, Capacity)` (`:96`).

Асимметрия: публичный DTO (`PublicPractitionerProfileDto`) **не равен** hero-DTO: нет `Location`, `PracticeYears`, `DefaultGalleryRef`, `Halls`, `TaughtEvents`.

### 5.4 Оболочки и навигация

| Компонент | Файл | Роль |
|---|---|---|
| `SettingsShell` | `src/Web/FlowOS.Web/Components/Shared/SettingsShell.razor` | кольцо `FlowRing(Variant=Settings)` + на ≥880px `FlowMasterDetail` с левым списком по секциям (`:9-40`); параметры `Categories`, `ActiveId`, `OnActivate`, `AriaLabel` (`:50-53`); **без Save/Close** |
| `FlowRing` | `src/Web/FlowOS.Web/Components/Shared/FlowRing.razor` | кольцо ячеек; `Variant` Feed/Settings (`:116`) |
| `FlowMasterDetail` | `src/Web/FlowOS.Web/Components/Shared/FlowMasterDetail.razor` | список + деталь; `Detail`, `DetailOpen`, `Sheet`, `OnDismiss` (`:24-38`) |
| `FlowLineField` | `src/Web/FlowOS.Web/Components/Shared/FlowLineField.razor` | строка-поле без рамки; `Label`, `Hint`, `Trailing`, `MaxLength`, `OnValueChange` (`:83-129`) |
| `MainLayout` / хедер | `src/Web/FlowOS.Web/Components/Layout/MainLayout.razor` | верхняя панель (вордмарк + колокольчик + меню аккаунта), нижняя док-панель; facet-резолв (`:296`) |
| Навдок | `src/Web/FlowOS.Web/Components/Shared/FlowDock.razor` | ровно 3 ключа: Актуальне · Меню · Календар (`:88,100,121`); контекстные ключи при `Dock.ContextActive` (`:41-52`) |
| `PractitionerGateLayout` | `src/Web/FlowOS.Web/Components/Layout/PractitionerGateLayout.razor` | при `Draft` без дисциплин редиректит в `/settings?active=teach-disciplines` и ставит facet Teacher (`:32-42`) |
| `StudentMeLayout` | `src/Web/FlowOS.Web/Components/Layout/StudentMeLayout.razor` | гейт онбординга студента; Teacher/Host освобождены (`:25-35`) |
| `AdminDisciplineGateLayout` | `src/Web/FlowOS.Web/Components/Layout/AdminDisciplineGateLayout.razor` | гейт дисциплин простора |
| `ActiveFacetState` | `src/Web/FlowOS.Web/Components/ActiveFacetState.cs:7-20` | `AppFacet? Active` (Student/Teacher/Host, `AppFacet.cs:5-10`), `Changed`; **асинхронно резолвится** — на свежей цепи `null` (см. `PractitionerProfilePage.razor:141-149`) |
| `ActiveFacetRoles` | `src/Web/FlowOS.Web/Components/ActiveFacetRoles.cs` | членство в ролях, `HoldsAsync`/`IsActiveAsync` (охранный тест `ActiveFacetGateGuardTests`) |

### 5.5 Эталоны и шаблоны

| Источник | Что фиксирует |
|---|---|
| `TRC-SHELL-001` | оболочка: верхняя панель + нижний док (page-canon §1, `:14-31`) |
| page-canon **§5a** (`:112-134`) | «Профиль vs Аккаунт»: профиль — проекция роли по углу просмотра; нет ряда кнопок; hero + списки по роли; настройки — кольцо строк |
| page-canon **§5b** (`:135-165`) | пять правил настроек: без повтора метки · без подсказок под полем · контрол не во всю ширину · один коммит на строку · на ≥880px кольцо скрыто |
| page-canon **§8** (`:508-556`) | архетипы страниц, обязательные состояния, матрица layout |
| component-canon **§2** (`:115-131`) | поля и выбор (линейные поля, без рамок) |
| component-canon **§3** (`:132-140`) | кнопки без заливки; именованное исключение §3a — залитая публичная primary |
| component-canon **§6 / §6a** (`:493-542`) | строка ленты; кольцо лент |
| component-canon **§7** (`:616-623`) | аватар по умолчанию (`TRC-AVATAR-001`) — аура и ядро |

### 5.6 Шрифты и цветовые токены

- Шрифты: `--sans: 'Zen Kaku Gothic New'` (`src/Web/FlowOS.Web.UI/wwwroot/css/radzen-theme.css:558`), `--serif: 'Zen Old Mincho'` (`:559`). Имя в hero — serif 600 24px (`Profile.razor.css:156`), подписи секций — serif 13px (`:225-226`).
- Цвета (light `:root`): бумага `--paper #e8ddc8`, `--paper-2 #f3ecdd` (`:457,459`); тушь `--sumi #2a2620`, `--sumi-2 #574f43`, `--sumi-3 #6a6153` (`:465-467`);
  акцент `--take #5e7a3f`, `--take-ink #495e30` (`:475,484`); линия `--line-1` (`:472`);
  элементы `--wood #6f8a4e`, `--fire #b25a42`, `--earth #bb8a3e`, `--metal #9a958c`, `--water #4a6075` (`:503-507`).
  Тёмная тема переопределяет (`:738-749`).
- Размеры: `--text-xs 11px`, `--text-sm 13px` (`:580-581`); `--space-6 24px` (`:568`); отступ под док `--dock-fade-h` (`:611`).
- Классы `pf-*` (hero и списки): `.pf` `:7`, `.pf-hero` `:28`, `.pf-nebula` `:63`, `.pf-name` `:153`, `.pf-role` `:160`, `.pf-discs` `:172`, `.pf-meta` `:186`,
  `.pf-bio` `:201`, `.pf-list-eb` `:224`, `.pf-av-up`/`.pf-av-edit` `:263-276`, `.pf-edit` `:330`, `.pf-view-public` `:345`, `.pf-gallery-*` `:360-384` (`Profile.razor.css`).
  **Исключение:** `.pf-halls` и `.pf-hall-chip` объявлены не в `Profile.razor.css`, а в `PractitionerProfilePage.razor.css` (оттуда же `.pp-state`) — префикс `pf-` разделён между двумя файлами.
- Скелетон студента: `.sp-skel-hero` `:15`, `.sp-skel` `:24`, `--avatar` `:30`, `--name` `:37`, `--role` `:38`, `--meta` `:39` (`src/Web/FlowOS.Web/Components/Pages/Student/StudentProfilePage.razor.css`); состояние `sp-state` `:3`.
  У практика скелетона нет: состояние `.pp-state` — одна строка текста (`PractitionerProfilePage.razor:34`).

---

## 6. Противоречия: спеки ↔ код и спеки ↔ спеки

Нумерация сквозная. **«Известные»** — перечисленные в задании; для них проверка дала уточнение.

| № | Где написано | Что утверждает | Что в коде / в другом месте | Вердикт |
|---|---|---|---|---|
| 1 *(известное)* | `docs/ui/pages/practitioner/profile/spec.md:26,86`; комментарий `PractitionerProfilePage.razor:84-85` | «bio в read-model нет», блок «Про себе» отложен | bio **есть** во всех трёх моделях: `ProfileHeroDto.cs:11`, `ProfileHeroClient.cs:127`, `PractitionerProfileDto.cs:51`, `PublicPractitionerProfileDto.cs:17`; рендерится (`Profile.razor:104-107`, `PractitionerProfilePage.razor:74`, `/p` `:108-110`) | **Устарела документация, не код.** Реально остаётся: у Host без профиля и у студента `Bio=null` (`ProfileHeroClient.cs:127,192`) |
| 2 *(известное)* | `pages/me/profile/spec.md:48,63`; `docs/ui/page-canon.md:121`; `components/Profile/spec.md:44-45`; `components/ProfileEventRow/spec.md:48`; `ProfileEventRow.razor:2-3`; `ProfileHeroDto.cs:25-27` | «Останні заняття» у студента | убраны в #2905: ссылка-строка «Всі заняття →» (`StudentProfilePage.razor:109-116`); сама спека в `:18,22` говорит «removed», в `:48,63` — «renders». **Побочно:** `GetStudentHeroAsync` всё ещё строит `AttendedEvents` (`ProfileHeroClient.cs:169-172,206`) — лишняя работа на каждую загрузку | Спека противоречит сама себе; код и канон расходятся |
| 3 *(известное)* | `pages/practitioner/profile/spec.md:50`; код | загрузка у практика — текст, у студента — скелетон | практик: `PractitionerProfilePage.razor:32-35`; студент: `StudentProfilePage.razor:26-37`; два набора CSS (`pp-state` vs `sp-skel*`) | Подтверждено. Спека практика это фиксирует, но не как дефект |
| 4 | `pages/practitioner/profile/spec.md:8` | Auth = `Practitioner` | код `PractitionerOrHost` (`PractitionerProfilePage.razor:4`); та же спека `:52` называет `PractitionerOrHost` | Спека противоречит себе |
| 5 | `pages/practitioner/profile/spec.md:16`; `components/Profile/spec.md:10,25,46`; комментарий `Profile.razor:186` | «Редагувати» открывает drum `/practitioner/profile/edit` для bio и галереи; есть `ProfileBioEditBody`; «Фото/Основне/Дисципліни unbuilt» | «Редагувати» → `/settings?active=profile` (`PractitionerProfilePage.razor:173`); drum на `/practitioner/profile/edit` — **только галерея** (`EditProfilePage.razor:44-52`); `ProfileBioEditBody` не существует (только упоминания в комментариях `PlaceSuggestField.razor:11`, `StudioSettingsBody.razor:90`) | Спека/комментарий устарели с #6958 |
| 6 | `pages/practitioner/profile/spec.md:54` vs `:82` | отказ загрузки аватара «silently swallowed» vs «RESOLVED (#2492)» | код показывает сообщения (`PractitionerProfilePage.razor:340-360`) | Спека противоречит себе; верно «RESOLVED» |
| 7 | `pages/practitioner/profile/spec.md:76` | «`SetAvatarAsync`, max 5MB, проверка только по размеру» | `PersonAvatar.SetAsync` после кропа через `FlowUpload` (`PractitionerProfilePage.razor:337`; `Profile.razor:30-50`) | Устарело (#2933, #2681) |
| 8 | `page-canon.md:123` | host: чипы «name · capacity · welcomed disciplines» | чипы `name · capacity` (`PractitionerProfilePage.razor:91`); `HallSummary` без дисциплин (`ProfileHeroClient.cs:96`) | Канон не реализован |
| 9 | `docs/ui/sitemap.md:137` | `/practitioner/profile` достигается из «Профіль» меню аккаунта; файл `Practitioner/PractitionerProfilePage.razor` | достигается из launcher sheet (`LauncherSheet.razor:253-260`); файл `src/Web/FlowOS.Web/Components/Pages/Profile/PractitionerProfilePage.razor` | Sitemap устарел; верно в `page-canon.md:114` |
| 10 | `pages/practitioner/profile/spec.md:16`, `pages/me/profile/spec.md:9,16` | «Профіль» — dock-destination | док из трёх ключей без профиля (`FlowDock.razor:88-121`; `page-canon.md:26`) | Устарело (#6944) |
| 11 | `docs/ui/sitemap.md:155`; `page-canon.md:118` | `Kind=edit-target`; «Фото/Основне/Дисципліни remain unbuilt» | `edit-target` отсутствует в словаре Kind (`sitemap.md:28-39`); drum — гейт-только галерея | Неконсистентно |
| 12 | `pages/me/settings/spec.md:5`, `pages/practitioner/settings/spec.md:5`, `pages/admin/settings/spec.md:5` | «Page file: `Student/SettingsPage.razor`, `Practitioner/SettingsPage.razor`, `Admin/Settings/SettingsPage.razor`», статус «live» | этих файлов нет (`ls` → No such file); маршруты обслуживает `LegacySettingsRoutes.razor` | Три спеки описывают удалённые страницы |
| 13 | `docs/ui/sitemap.md:240`; `pages/admin/settings/spec.md:7` | `/admin/settings` — `staff` | `LegacySettingsRoutes.razor:6` — только `[Authorize]`, layout `MainLayout` (спека пишет `AdminDisciplineGateLayout`) | Неточно; фактический гейт — внутри `/settings` по facet |
| 14 | `pages/settings/spec.md:23,60` | «Профіль» = имя · фото · локация · соцсети | в теле также bio и «Посилання на мій профіль» (`PersonalInfoSettingsBody.razor:134-161`) | Спека настроек отстаёт от компонентной (`components/PersonalInfoSettingsBody/spec.md` — актуальна) |
| 15 | `page-canon.md:112-134` §5a | hero практика: «location, practice time + classes conducted» | свой профиль: да (`ProfileMetaFormatter.cs`); **публичная `/p`: ни города, ни стажа** (`PractitionerPublicProfilePage.razor:98-111`) | Две «одинаковые» проекции показывают разный состав — в спеке `/p` это не обосновано (поиск по `pages/p/[slug]/spec.md`) |
| 16 | `pages/practitioner/profile/spec.md:8` / sitemap | `/practitioner/profile` — «Teacher» | фактически и Host (без Teacher) (`:4`, `FacetRoutes.cs:22`) | Название «practitioner» вводит в заблуждение, код корректен |
| 17 | `ProfileHeroDto.cs:25-27` | «`AttendedEvents` — «Останні заняття» студента» | см. №2: не рендерится | Устаревший комментарий + мёртвая работа |
| 18 | `components/ProfileEventRow/spec.md:31` | `CompletedLabel` передают `StudentProfilePage…` | `StudentProfilePage.razor` ProfileEventRow не использует (`:77-117`) | Устарело (следствие №2) |
| 19 | `docs/ui/page-canon.md:158-163` (§5b правило 5); `docs/ui/pages/settings/spec.md` § Behaviour | на ≥880px кольцо скрыто, навигирует только master-список | `SettingsShell.razor:10-11` рендерит `FlowRing` безусловно перед `FlowMasterDetail`; на снимках 1440 кольцо «Сторінки · Профіль · Безпека» стоит над левым списком (`screens/teacher-settings-active-profile-d1440.png`, `screens/hostnp-settings-active-profile-d1440.png`) | Не реализовано (канон сам оговаривает `page-canon.md:165`: выравнивание «lands with the epic's children») |
| 20 | `docs/ui/pages/practitioner/profile/spec.md:60-64` (hero хоста «собирается из человека»); `ProfileHeroClient.cs:78-80` | имя хоста без профиля берётся из `StudentProfile` | у демо-аккаунта `s5.host` нет ни одного профиля → hero подставляет **локальную часть e-mail «s5.host»** (`PractitionerProfilePage.razor:271-274,306-307`), а в «Профіль» настроек то же имя **пустое**, аватар «?» (`PersonalInfoSettingsBody.razor:195-197`; `screens/hostnp-practitioner-profile-d1440.png` vs `screens/hostnp-settings-active-profile-d1440.png`) | Два экрана одного человека называют его по-разному. Причина — данные демо-аккаунта (нет StudentProfile); сам fallback в коде намеренный |
| 21 | `components/Profile/spec.md:41` («the same person reads at the same visual weight on both», #3947) | один человек — один вид | инициалы: свой hero — **одна буква** «А» (`Profile.razor:209-211`), публичный — **две** «АМ» (`PractitionerPublicProfilePage.razor:572-577`); роль-метка: зелёный текст vs серо-синяя плашка (`screens/teacher-practitioner-profile-d1440.png`, `screens/public-p-anhelina-myklashevska-m390.png`) | Расхождение видно только на экране |

---

## 7. Скриншоты

**Как сняты.** Приложение собрано из этой же ветки (`dotnet build`, 0 ошибок) и запущено локально (`ASPNETCORE_ENVIRONMENT=Development`, `127.0.0.1:5000`,
локальная dev-БД с демо-сидом). Съёмка — `.claude/skills/verify/scripts/shot-all.js` (raw CDP, headless Chromium 154) с манифестом из 23 маршрутов × 2 вьюпорта = **46 PNG**
(`docs/ui/redesign/screens/`), светлая тема, DPR 2 (поэтому 780×1688 и 2880×1800). Cookie-баннер заранее погашен записью `flowos-consent` (иначе он закрывает низ каждой страницы).

**Ограничения (честно).**
- Только **светлая** тема; тёмная не снималась.
- Данные — демо-сид, не прод и не staging: у `s6.teacher` нет проведённых занятий («0 занять», пустой «Де викладає»), галереи — пустые барабаны, у `s5.host` нет ни PractitionerProfile, ни StudentProfile.
- Аккаунт Student — `s2.student` (абонемента нет, «відвідано 0 занять»).
- **Teacher+Host** показан одним снимком `s7.host`; смену facet через переключатель я не прогонял — то есть оба режима одного аккаунта рядом не сравнены.
- Страницы с редиректом (`/discover`, `/practitioner/media-library`, `/admin/settings`) сняты после редиректа; конечный маршрут я не фиксировал в имени файла.
- Глазами просмотрены 9 из 46 снимков (teacher-profile d1440; hostnp-profile m390+d1440; student-profile m390; teacher-settings-profile d1440; hostnp-settings-profile d1440; hostnp-rooms m390; public-p m390; public-s d1440). Остальные получены тем же прогоном, но не просмотрены — утверждения §7.1 опираются только на просмотренные.

| Роль (аккаунт) | Страница | 390×844 | 1440×900 |
|---|---|---|---|
| Teacher (`s6.teacher`) | `/practitioner/profile` | `screens/teacher-practitioner-profile-m390.png` | `screens/teacher-practitioner-profile-d1440.png` |
| Teacher | `/practitioner/profile/edit?active=gallery` | `screens/teacher-practitioner-profile-edit-active-gallery-m390.png` | `…-d1440.png` |
| Teacher | `/settings?active=profile` | `screens/teacher-settings-active-profile-m390.png` | `screens/teacher-settings-active-profile-d1440.png` |
| Teacher | `/practitioner/media-library` (→ редирект) | `screens/teacher-practitioner-media-library-m390.png` | `…-d1440.png` |
| Teacher | `/me/feed` | `screens/teacher-me-feed-m390.png` | `…-d1440.png` |
| Teacher | `/me/event/{SlotId}` | `screens/teacher-me-event-b91342ee-188e-45fa-8b9f-299ea6091794-m390.png` | `…-d1440.png` |
| Teacher | `/discover` (→ редирект) | `screens/teacher-discover-m390.png` | `…-d1440.png` |
| Host **без** PractitionerProfile (`s5.host`) | `/practitioner/profile` | `screens/hostnp-practitioner-profile-m390.png` | `screens/hostnp-practitioner-profile-d1440.png` |
| Host без профиля | `/settings?active=profile` | `screens/hostnp-settings-active-profile-m390.png` | `screens/hostnp-settings-active-profile-d1440.png` |
| Host без профиля | `/settings?active=space-profile` | `screens/hostnp-settings-active-space-profile-m390.png` | `…-d1440.png` |
| Host без профиля | `/settings?active=rooms` | `screens/hostnp-settings-active-rooms-m390.png` | `…-d1440.png` |
| Host без профиля | `/settings?active=facilitators` | `screens/hostnp-settings-active-facilitators-m390.png` | `…-d1440.png` |
| Host без профиля | `/practitioner/venues` | `screens/hostnp-practitioner-venues-m390.png` | `…-d1440.png` |
| Host без профиля | `/admin/settings` (→ редирект) | `screens/hostnp-admin-settings-m390.png` | `…-d1440.png` |
| Host+Teacher (`s7.host`) | `/practitioner/profile` | `screens/hostteacher-practitioner-profile-m390.png` | `…-d1440.png` |
| Student (`s2.student`) | `/me/profile` | `screens/student-me-profile-m390.png` | `screens/student-me-profile-d1440.png` |
| Student | `/settings?active=profile` | `screens/student-settings-active-profile-m390.png` | `…-d1440.png` |
| Student | `/settings?active=disciplines` | `screens/student-settings-active-disciplines-m390.png` | `…-d1440.png` |
| Student | `/me/feed` | `screens/student-me-feed-m390.png` | `…-d1440.png` |
| Student | `/discover` (→ редирект) | `screens/student-discover-m390.png` | `…-d1440.png` |
| публично | `/practitioners` | `screens/public-practitioners-m390.png` | `…-d1440.png` |
| публично | `/p/anhelina-myklashevska` | `screens/public-p-anhelina-myklashevska-m390.png` | `screens/public-p-anhelina-myklashevska-d1440.png` |
| публично | `/s/demo-s7` | `screens/public-s-demo-s7-m390.png` | `screens/public-s-demo-s7-d1440.png` |

(`…-d1440.png` = тот же префикс, что в соседней колонке 390, с суффиксом `-d1440`.)

### 7.1 Что видно на снимках и не видно в коде

- **Свой профиль практика** (`teacher-practitioner-profile-d1440.png`): одна буква в аватаре, под именем — роль, дисциплины, «0 занять», **две** текстовые ссылки в столбик («Редагувати», «Переглянути публічно»), справа отдельная «Редагувати галерею». Три равноправных ссылки без иерархии.
- **Host без профиля** (`hostnp-practitioner-profile-m390.png`, `-d1440.png`): hero с именем «s5.host» (email-fallback, см. §6 №20), роль «ВЛАСНИК ПРОСТОРУ», «15 занять», **один** чип зала «Простір студії · 20 місць», затем список «Заняття в просторі» по месяцам со строками «имя преподавателя + `N/M присутні`». Нет ни «Редагувати», ни галереи — как и заложено (`PractitionerProfilePage.razor:171-177`).
- **Студент** (`student-me-profile-m390.png`): аватар-фото, имя, роль «УЧЕНЬ», дисциплины и «відвідано 0 занять» — **две отдельные строки** по центру; ниже «Абонемент → Знайти простір» и «Усі заняття» как две `AssistRow` (иконка в круге), в стиле, отличном от списка практика.
- **Настройки → Профіль на ≥880px**: над master-списком висит кольцо из трёх ячеек (§6 №19); блок «Ваш акаунт» открывается сразу полем «Ім'я» + «Місто» справа от аватара, ниже — большое пустое поле bio (placeholder «Напишіть декілька речень…»), ряд из 7 соцсетей, строка «Посилання на мій профіль». У хоста без профиля — только «Ім'я» и «Місто» (§6 №20).
- **«Приміщення» (390)**: карточка зала с **пустой заглушкой фото** на ~⅓ экрана, под ней «Простір студії» и «20 ос.» — вся карточка не кликабельна как отдельный объект, правка идёт через `/practitioner/venues?edit=`.
- **Публичная страница практика** (`public-p-*-m390.png`): назад-ссылка «← ВИКЛАДАЧІ Й НАВЧАЛЬНІ ПРОСТОРИ», **две** буквы «АМ» в аватаре, плашка роли, дисциплины, плашка соцсетей, барабан галереи (здесь пустые плитки демо-данных), «ПРОСТОРИ» и «СТОРІНКИ» списками. Ни города, ни стажа, ни числа занятий — в отличие от собственного профиля (§2.3).
- **Публичная страница студии** (`public-s-demo-s7-d1440.png`): квадрат-«squircle» с двумя буквами «DS», «ПРОСТІР», название, одна ключевая плашка «Записатися на заняття», двухколоночно «Про простір» | «Розклад» + «Викладачі» (строки с одной буквой). **Залов нет** — подтверждение §3.2 п.1.

## 8. Выводы

1. **Профиль — это три разных страницы под одним hero.** `Profile.razor` общий, но состав, загрузка (текст vs скелетон), политика, пути правки и набор блоков различаются у Teacher, Host и Student; студии как профиля нет вообще (§3.2 п.5-6).
2. **Редактирование уже на 80% в одном месте** (`/settings` → «Профіль»), но осталось четыре «хвоста»: аватар в hero, галерея на `/practitioner/profile/edit`, залы и викладачі на `/practitioner/*`, дисциплины в трёх категориях с тремя хранилищами (§2.1).
3. **Двойное хранение — главный структурный долг:** имя и город лежат в `PractitionerProfile` **и** `StudentProfile`, и один редактор пишет в оба (`PersonalInfoSettingsBody.razor:267-269,368-374`). Для «профиль как место показа» нужен один источник истины на человека.
4. **Публичная проекция беднее собственной** (§2.3): на `/p` нет города, стажа, центра галереи; в своём профиле нет соцсетей. Состав «что видит чужой» нигде не задан одной таблицей.
5. **Студия обделена:** залы невидимы публично, `Hall.DisciplinesWelcomed` не имеет ни показа, ни редактора, hero студии не переиспользует `Profile`, а «свой профиль» хоста показывает его самого, не студию.
6. **Часть полей осталась без редактора после чисток** (slug, стаж, студийный slug) — при редизайне нужно решить: вернуть или убрать из модели/показа.
7. **Нет примитива «строка человека/студии»**: шесть inline-реализаций (§4.1). Для макета профилей/каталога это самое дешёвое место для унификации.
8. **Документация отстаёт от кода именно там, где менялся профиль** (#2905, #5602, #6944, #6958): 18 расхождений (§6), из них 5 — спека противоречит сама себе. Перед макетированием стоит принять решение, какой документ считается правдой, иначе дизайн будет опираться на разные «текущие состояния».
9. **Вход в профиль неочевиден:** не в доке и не в меню аккаунта, а плиткой в launcher (`LauncherSheet.razor:253-260`); «Переглянути публічно» есть только у практика.
10. **Для Host без профиля (#4735) и Teacher+Host (#2057)** поведение держится на тонких условиях по роли vs facet (`PractitionerProfilePage.razor:141-149,270`); редизайн должен сначала зафиксировать таблицу «кто что видит», а не наследовать её из кода.
