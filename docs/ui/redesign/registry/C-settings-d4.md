# Реестр группы C — тела настроек и разрез по D4

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`

Сокращения: `W` = `src/Web/FlowOS.Web/Components`; PI/CI/HO = `docs/ui/redesign/profile-inventory.md`, `canon-inventory.md`, `profile-v3.1-handoff.md`; P1–P10, D11, D11a, D11b — оси и решения из задания. Метки «(чтение)» — вывод без запуска, «*не проверено*» — не установлено. Номера строк — на коммите выше; часть строк группа сняла по чтению, главный агент выборочно перепроверил их (см. `../surfaces-inventory.md` §10). Файл — текст отчёта субагента-сборщика группы с минимальной правкой формата; сведение, архетипы, тиры и сводка — в `../surfaces-inventory.md`.

База 9076ad003. `W/`=`src/Web/FlowOS.Web/`, `S/`=`W/Components/Shared/Settings/`. SP=`W/Components/Pages/Settings/SettingsPage.razor`, ST=`W/Settings/SettingsTree.cs`.

## 0. Главное
1. Один маршрут `/settings`; три кольца `/me|/practitioner|/admin/settings` и шесть `…/settings/*` — редиректы (`LegacySettingsRoutes.razor:15-27`). Дерево `ST:101-139`: 33 категории в 4 секциях (Акаунт 4 · Учень 3 · Викладач 10 · Простір 16); видимость по facet `ST:165-175`; тело — switch `SP:62-195`.
2. Модель сохранения сегодня — мгновенно по строке; «Зберегти» нет (`StudioSettingsBody.razor:8-15`, `SettingsShell.razor:5-6`).
3. Кольцо рисуется всегда (`SettingsShell.razor:10-11`, `FlowRing Variant=Settings`); правило 5 §5b на wide не реализовано (CI §2.4). P9/R9 его убирает.
4. `SettingsShell` используется ещё в `Practitioner/EditProfilePage.razor:44-52` (одна категория «gallery» = кольцо из одного элемента).
5. В коде нет «режима правки профиля» и параметра (`?edit=`/`?section=`): HO:138 требует нового контракта URL.
6. Нет в коде: «Оренда залів по залам» (HO:133), пауза занятия (D8), укриття/живлення (D8). Это новые категории/поля.

## 1. Реестр
Layout всех = `MainLayout` (`SP:3`), auth `[Authorize]` (`SP:4`), ракурс own.

### Хосты
| ID | Маршрут | Файл:строка | Тип; спека; mockup | PI/CI | P | Архетип | Тир |
|---|---|---|---|---|---|---|---|
| C-1 | `/settings` (`?active=`,`?gate=`,`?error=`,`?messenger=`) | `SP:2` | страница; `docs/ui/pages/settings/spec.md` «shell built (#6951)»; mockup есть | PI §1.2; CI §2.4, §3.3 | P9:S, P8:V, P6:! | хост категорий | T1 (ключевой путь после D4) |
| C-2 | `/me/settings`, `/practitioner/settings`, `/admin/settings` | `LegacySettingsRoutes.razor:2-4` | редирект; спеки pages/{me,practitioner,admin}/settings «live» (по PI §6 описывают несуществующий файл) | PI §1.2 | - | редирект | T3 |
| C-3 | `/practitioner/profile` | `W/Components/Pages/Profile/PractitionerProfilePage.razor:2` (layout `PractitionerGateLayout :3`, policy `PractitionerOrHost :4`) | страница; «scaffolded — spec pending»; mockup есть | PI §1.1, §1.4; CI §3.1 | P1-P3,P7,P8:S | профиль (PI/HO) | T1 |
| C-4 | `/practitioner/profile/edit?active=gallery` | `W/Components/Pages/Practitioner/EditProfilePage.razor:2` (policy `Practitioner :4`) | страница; «live — gallery-only»; mockup нет | PI §2.1; CI §3.3 | P3:S | форма/кольцо из 1 | T2 |
| C-5 | `/me/settings/disciplines`, `/practitioner/settings/disciplines`, `/admin/settings/disciplines`, `/admin/settings/studio`, `/admin/settings/telegram`, `/admin/settings/messenger`, `/me/settings/profile`, `/account/settings/security` | `W/Components/Pages/Student/DisciplinesSettingsPage.razor:12`; `Practitioner/DisciplinesSettingsPage.razor:12`; `Admin/Settings/DisciplinesSettingsPage.razor:13`; `StudioSettingsPage.razor:9`; `Telegram/TelegramSettingsPage.razor:9`; `Messenger/MessengerSettingsPage.razor:9`; `Student/NewAccountProfilePage.razor:17`; `Account/SecuritySettingsPage.razor:18` | редиректы-стабы | PI §1.2 | - (цели профильных меняются по D4) | редирект | T3 |
(C-5 пересекается с группой E по Admin-стабам — вычеркнуть дубли при сведении.)

### Категории (P9:S у всех: убрать кольцо). `?active=` → тело; SP=строка case в SettingsPage, ST=узел в SettingsTree
| ID | active → тело | Facet | Спека; mockup | Доп. P | Тир |
|---|---|---|---|---|---|
| C-10 | `profile` «Профіль» → `PersonalInfoSettingsBody` (+`NewAccountGateBody` при `?gate=new-account`); SP:64, ST:103 | любой | да; да | P3:S поля → профиль (D4) | T1 |
| C-11 | `security` → `SecuritySettingsBody` (аккордеон «Приватність» `:464`); SP:75, ST:104 | любой | да; нет | - | T2 |
| C-12 | `notifications` → `NotificationsSettingsBody Scope=Account`; SP:80, ST:105 | любой | да; да | - | T2 |
| C-13 | `appearance` → `AppearanceSettingsBody`; SP:83, ST:106 | любой | нет; нет | - | T2 |
| C-14 | `disciplines` (ученик) → `StudentDisciplinesSettingsBody`; SP:87, ST:108 | Student | нет; нет | P3:S (D4) + D10 гейт снимается (#6959) | T1 |
| C-15 | `payment-methods` → `StoredPaymentMethodsBody`; SP:90, ST:109 | любой | нет; нет | - | T2 |
| C-16 | `student-people` «Викладачі» → `PeopleSettingsBody Lens=Student` + `TeacherContactConsent`; SP:93, ST:110 | любой | да; да | P6 - (фильтра нет `PeopleSettingsBody.razor:31`), P5 - (person-focus) | T2 |
| C-17 | `teach-disciplines` → `TeacherDisciplinesSettingsBody`; SP:98, ST:112 | Teacher | нет; нет | P3:S (D4) | T1 |
| C-18 | `teacher-people` «Контакти» → `PeopleSettingsBody` (Teacher); SP:101, ST:113 | Teacher | да; да | P6:S (D11a, §5) | T1 |
| C-19 | `google-calendar` → `GoogleCalendarSettingsBody` (`?gcal=` `:110`); SP:105, ST:114 | Teacher | нет; нет | - | T3 |
| C-20 | `teacher-bookings` «Заняття» → `BookingSettingsBody`; SP:108, ST:115 | Teacher | да; нет | D9 Hybrid затронет `:76-96` | T2 |
| C-21 | `teacher-notifications` → `NotificationsSettingsBody Scope=Teacher`; SP:192, ST:116 | Teacher | по C-12; да | - | T2 |
| C-22 | `learning-paths` → `LearningPathsSettingsBody`; SP:111, ST:117 | Teacher | нет; нет | - | T2 |
| C-23 | `pages` → `ContentPagesSettingsBody Studio=false`; SP:116, ST:118 | Teacher | нет; нет | - | T2 |
| C-24 | `public-feed` → `PublicCalendarFeedSettingsBody`; SP:120, ST:119 | Teacher независимый (ST:170) | нет; нет | - | T3 |
| C-25 | `teacher-payments` → `PaymentsSettingsBody`; SP:123, ST:120 | Teacher независимый | да; да | - | T2 |
| C-26 | `teacher-subscription` → `SubscriptionSettingsBody`; SP:127, ST:121 | Teacher независимый | да; да | - | T2 |
| C-27 | `space-profile` «Простір» (`Settings.StudioLabel`, AdminResource.uk; у HO «Профіль простору») → `StudioSettingsBody`; SP:132, ST:123 | Host+Space | да; да | P3:S разрез §3 | T1 |
| C-28 | `space-disciplines` → `AdminDisciplinesSettingsBody`; SP:135, ST:124 | Host | нет; нет | P3:S (D4) | T1 |
| C-29 | `rooms` «Приміщення» → `RoomsSettingsBody`; SP:138, ST:125 | Host | да; да | P3:S описательная часть уезжает | T1 |
| C-30 | `facilitators` «Викладачі» → `InstructorsSettingsBody`; SP:141, ST:126 | Host | да; да | P3:S (HO:90) | T1 |
| C-31 | `space-people` «Люди» → `PeopleSettingsBody Lens=Space`; SP:147, ST:127 | Host | да; да | P6:S (D11a) | T1 |
| C-32 | `space-bookings` «Заняття» → `SpaceBookingSettingsBody`; SP:144, ST:128 | Host | да; да | P10:S (D9; пауза D8 поля нет) | T1 |
| C-33 | `membership-plans` → `MembershipPlansSettingsBody`; SP:151, ST:129 | Host | нет; нет | - | T2 |
| C-34 | `shop` → `ShopSettingsBody` (Pro-замок); SP:172, ST:130 | Host | да; нет | - | T2 |
| C-35 | `space-pages` → `ContentPagesSettingsBody Studio=true`; SP:154, ST:131 | Host | нет; нет | - | T2 |
| C-36 | `space-learning-paths` → `LearningPathsSettingsBody Studio=true`; SP:158, ST:132 | Host | нет; нет | - | T2 |
| C-37 | `telegram` → `TelegramSettingsBody`; SP:162, ST:133 | Host | да; да | - | T3 |
| C-38 | `messenger` → `MessengerSettingsBody` (`?messenger=`,`?reason=` `:109,116`); SP:165, ST:134 | Host | нет; нет | - | T3 |
| C-39 | `integrations` → `IntegrationsSettingsBody` + `BookingWidgetSettings` (`IntegrationsSettingsBody.razor:98`; `?google=`,`?reason=` `:118,121`); SP:168, ST:135 | Host | нет; виджет да | - | T3 |
| C-40 | `space-payments` → `PaymentsSettingsBody Tenant`; SP:176, ST:136 | Host | да; да | - | T2 |
| C-41 | `space-subscription` → `SubscriptionSettingsBody Tenant`; SP:180, ST:137 | Host | да; да | - | T2 |
| C-42 | `space-notification-defaults` → `TenantNotificationDefaultsBody` + `NotificationsSettingsBody Scope=Space`; SP:184, ST:138 | Host | нет; нет | - | T2 |

Прочее: `ProfileGalleryEditBody` входит в док (`S/ProfileGalleryEditBody.razor:96` «Готово»); `SettingsStubBody` без использований (мёртвый); `SettingsCategory.Filled` нигде не передаётся (`SP:370-380`); метки «людей» разные: teacher «Контакти», space «Люди», student «Викладачі» (`ST:44` комментарий «renamed from «Люди» by #7118»). Категории без спеки (нет `docs/ui/components/<Имя>/`): AdminDisciplines, Appearance, ContentPages, GoogleCalendar, Integrations, LearningPaths, MembershipPlans, Messenger, NewAccountGate, Privacy, ProfileGalleryEdit, PublicCalendarFeed, StoredPaymentMethods, StudentDisciplines, TeacherDisciplines, TenantNotificationDefaults. Спеки `RolesSettingsBody`, `SettingsCategoryDrum` есть, razor-файлов нет (устарели).

## 2. Чего HO («Настройки», HO:129-136) не называет (вопрос владельцу)
`student-people` + согласие «контакты учителю» (C-16; HO «Учень»: Способи оплати · Підписки) · `teacher-people` «Контакти» (C-18) · `space-people` «Люди» (HO «Доступи» — совпадение не доказано, C-31) · `teacher-subscription`, `space-subscription` (C-26, C-41) · `public-feed` (C-24; встроен в `StudioSettingsBody.razor:321`) · `teacher-notifications`, `space-notification-defaults` (C-21, C-42) · вход через Google/Facebook студии (`StudioSettingsBody.razor:292-316`).

## 3. Разрез по полям (В=видят другие, П=поведение; ПР=профиль в правке, НС=остаётся в настройках)
### 3.1 StudioSettingsBody (`S/StudioSettingsBody.razor`, 1270 строк, C-27). Сохр.: мгновенно на «ушёл со строки» (`OnField :647-651`). Группа NAP — `UpdateAsync :1157-1167` + отдельный `SetAboutAsync :1172` (два вызова, не атомарно).
| Поле | В/П | Строки | Куда | Сохр. | Прим. |
|---|---|---|---|---|---|
| Лого | В | `:104-139` → `UploadLogoAsync :962`, `SetLogoAsync :999`; «Видалити» `:135` | ПР «Про простір»/«Фото» | мгновенно (загрузка + set `:995-999`) | PI §2; аватар/лого «остаётся мгновенным» HO:93 |
| Название | В | `:146-149` `Disabled=true` | ПР (HO:90 «назва») | **нет редактора** (комментарий `:97-98`) | PI §2.2 не перечисляет — добавить |
| Адрес (+координаты) | В | `:153-161`; `OnAddressLineChanged :716-733`, пин `:738`, подсказки `:789`; `SaveInfoAsync :1143` | ПР | мгновенно, NAP | координаты и tz — один коммит (`:99-100`) |
| Телефон | В | `:268-273` | ПР | NAP | |
| Google Business URL | В | `:280-284`; показ `StudioPublicHomePage.razor:162-164` | ПР | NAP | в PI §2 строки нет |
| Опис | В | `:202-211` → `SetAboutAsync :1172` | ПР | вторым вызовом | |
| Соцсети (7) | В | `:214-216`; `OnSocialLinkChangedAsync :657-681` | ПР | по одной ссылке | |
| Галерея + «Головне» | В | `:224-263`; `:1056`, `:1083`, `:1112` | ПР «Фото» | по операции | PI §2 |
| URL `/s/{slug}` (показ) | В | `:366-381`, копия `:896` | ПР | без записи | slug без редактора (PI §2.2) |
| Часовой пояс | П | `:328-364` → `SelectTimeZone :924-930` | НС (куда — HO не называет) | NAP | придётся расцепить с адресом |
| Вход Google/Facebook | П | `:292-316`; `ToggleGoogleAsync :1225`, `ToggleFacebookAsync :1230` | НС (HO не называет) | мгновенно | |
| Публичный календарный фид | П | `:319-322` | НС (HO не называет) | кнопки | дубль C-24 |
| укриття/живлення | В (D8) | нет в коде | ПР (HO:90) | — | новые поля `Tenant` |
| Окно отмены брони | П | уже в `SpaceBookingSettingsBody` (#6957) | НС | — | уже разрезано |
Итого: 9 «видят» → ПР, 3 «поведение» → НС, 1 без редактора (название), 1 без ключа в PI (GBP).

### 3.2 PersonalInfoSettingsBody (C-10; всё «видят», все мгновенно по строке `:1-10`)
Аватар `:56,:83`; `OnAvatarCroppedAsync :445`, `RemoveAvatarAsync :456` → ПР «Фото» (HO вопрос 4), дубль PI §2.1 · Имя `:96`; `OnDisplayNameChangedAsync :254` → `RenameFacetsAsync` в ДВА агрегата (HO:150 хочет один за раз) · Город `:105`; `OnLocationChangedAsync :352` · Одна ссылка студента `:116-122` (`ShowSocialMediaLink` из `SP:72`; `OnSocialMediaLinkChangedAsync :298`) → **нет места в HO:91 для ученика — осиротевшее поле** · Bio `:135`; `OnBioChangedAsync :388` → ПР «Про мене» · Соцсети (7) `:146`; `OnSocialChangedAsync :402` → ПР «Зв'язок» (#5514) · Ссылка `/p/{slug}` `:152-160` (slug без редактора) · «Практикую з» — **нет редактора** (UI убран #7145, `:19-20`), HO:89 его требует → новый редактор.

### 3.3 Дисциплины
| Поле | Строки | Куда | Сохр./гейт |
|---|---|---|---|
| Ученика (C-14) | `StudentDisciplinesSettingsBody.razor:33`; `SaveInlineAsync :129` → `SetDisciplinePreferencesAsync :137` | HO:91 в правке ученика дисциплин нет; D10 фильтр | мгновенно; гейт «Зберегти й активувати» `:38-45`, `SubmitGateAsync :106` |
| Препода (C-17) | `TeacherDisciplinesSettingsBody.razor:36`; `:140` → `SetDisciplinesAsync :147` | ПР «Про мене» (HO:89) | мгновенно; гейт `SubmitGateAsync :118` (+`ActivateProfileAsync :126`, редирект `/practitioner/profile :129`); при D4 в HO не описан |
| Welcomed студии (C-28) | `AdminDisciplinesSettingsBody.razor:61`; `SaveInlineAsync :174` → `SetDisciplinesWelcomedAsync :181` | HO:90 не называет | мгновенно; гейт через **док** `Dock.Enter :115`, `SubmitGateAsync` → `/admin/crm :39` |

### 3.4 «Приміщення», «Викладачі» студии (C-29, C-30): тела только читают и ведут ссылкой (`RoomsSettingsBody.razor:7-9`, `InstructorsSettingsBody.razor:6-8`); редакторы на `/practitioner/*` (PI §1.3)
Зал: название/вместимость/оборудование — показ `RoomsSettingsBody.razor:56-57,78-81`, правка `CreateHallPage.razor:48-57` → ПР «Зали» · фото `RoomsSettingsBody.razor:45-47` / `CreateHallPage.razor:64` · `DisciplinesWelcomed` — нигде (PI §2.2) · «сдаётся ли, цена, минимум, отмена, кто бронирует» (П) — нет в коде → НС «Оренда залів» (HO:133, новая категория) · Викладач имя/аватар `InstructorsSettingsBody.razor:45-57` / `CreateStudioInstructorPage.razor:50-67` → ПР «Викладачі» · связь с аккаунтом `InstructorsSettingsBody.razor:86-89` (П) → НС «Доступи»?

### 3.5 Поведенческие тела со смешением
`SpaceBookingSettingsBody`: окно отмены `:38-44`, время оплаты `:48-57`, **пробное (режим+цена, видно на `/s`) `:64-93`, явная кнопка «Зберегти» `:88-93` — единственное ручное сохранение в настройках, расходится с правилом 4 §5b**, формат/ссылка по умолчанию `:96-120` (D9 Hybrid) · `BookingSettingsBody` (препод) окно `:30-36`, формат+ссылка `:42-49,:76-90` · `TeacherContactConsent.razor:20-37` (DEC-170, категории нет в HO) · `NotificationsSettingsBody.razor:57-62` · Telegram: каналы анонсов `TelegramSettingsBody.razor:151` · Каталоги (Магазин/Сторінки/Плани/Абонементи) — каталог видят другие, критерий «видят другие» и правило C расходятся (CI §5 №6) — не решаю.

### 3.6 Дубли / без редактора
Дубли: аватар, имя (два агрегата), дисциплины (три хранилища), галерея препода вне /settings (PI §2.1). Без редактора (PI §2.2): slug препода/студии, стаж, `Hall.DisciplinesWelcomed`, bio студента, телефон/адрес препода. **Добавить к PI §2.2:** название студии (`StudioSettingsBody.razor:146-149`). **Добавить к PI §2:** `GoogleBusinessProfileUrl` (`:280-284`; показ `StudioPublicHomePage.razor:162-164`). **Новое при D4:** `SocialMediaLink` ученика теряет место.

## 4. Модель сохранения при батче (R8)
Сегодня нет ни одного батча на переезжающих полях. Исключения в настройках вне переноса: `NewAccountGateBody` док «Далі», нативный POST (`:60-67`); гейты дисциплин; кнопка пробного (`SpaceBookingSettingsBody.razor:88`). Студия пишется двумя вызовами (`StudioSettingsBody.razor:1157,1172`) vs HO:150 «один агрегат за раз». Имя в два агрегата (`RenameFacetsAsync`, HO:148 долг). Пин карты сбрасывает координаты при ручном изменении адреса (`:716-733`) — в батче потеряется момент «ухода со строки». Аватар/лого мгновенные (HO:93) → смешанная модель в правке.

## 5. P6 / P5
### 5.1 «Люди» (#7154), C-16/C-18/C-31
Сегодня `.ppl-filter` (`PeopleSettingsBody.razor:31-59`): сегмент «связь» `FlowSegmented RelationItems :53` со счётчиками (`:212-218`; Teacher Клієнти·Учні·Підписники, Space Клієнти·Підписники `RelationOrder :203-208`) + ключ-«воронка» `.ppl-filter-key :38` (дублирует period key, комментарий `:34-37`) открывает второй слот «состояние» `StateItems` Усі·Приховані·Заблоковані `:46,:220-225` (по одному, #7154 `:14-17`). Student-lens без фильтра (`:31`, `:201-202`). Space без ключа состояния (`:34`), «Підписники» — число (`:85-89`). Хранение: поля компонента (`_relation`,`_state`,`_filterOpen :186-187,196`), не URL/устройство/аккаунт; сброс при входе. Default `_relation=RelationOrder[0]` (`:229`), `_state=All` (`:187`). Поиска нет: `PeopleQuery(Relation,State,Skip,Take)` `W/People/PeopleModels.cs:68`; «Пошук» потребует нового серверного параметра. Тесты: `PeopleSettingsBodyTests.cs:52,138,143`, `FlowSegmentedTouchTargetGuardTests`; `FeedTopOccluderCssGuardTests`, `HoverGuardTests` — *не проверено*. Геометрия: на ≥880 `FlowMasterDetail` (`SettingsShell.razor:12`), сочетание кнопки с `--dock-h` — *не проверено*.
Вопросы: 1) нужен ли фильтр в настройках вообще (D11a называет «Люди» поглощаемыми, P9 «только поведение», «Люди» — рабочий список); 2) если нет — куда сужение «Прихованих/Заблокованих»; 3) строки «Люди» person-focus `AssistRow :111` — R10 не меняет.
### 5.2 Прочие сегменты
`BookingWidgetSettings.razor:147` «Перший крок» = значение настройки, остаётся. `OptionPicker` в `SpaceBookingSettingsBody :53,73,107`, `SubscriptionSettingsBody :139` — политики. Других FlowSegmented/FeedPeriod/`?q=` в `S/*`, `SettingsPage`, `SettingsShell` нет. Каталоги без сужения (`ContentPagesSettingsBody.razor:16-18` «loads whole»).
### 5.3 P5
Строки каталогов — `AssistRow` + карточки `.rm-card`/`.in-card`; времени нет → перевод на строку-момент не обоснован (чтение); Rooms/Instructors из настроек уходят.

## 6. P9 и конфликты
P9 меняет `SettingsShell.razor:10-11`; затрагивает `SettingsRingFlushTests`, `FlowRingTests`, `.flow-content:has(.ss)` `app.css:2175`, `Platform/Studios/StudioStatusSheet.razor.css` (`.ss-*`) — CI §3.3. `EditProfilePage` кольцо из одного (`:44-52`). Гейты внутри настроек (`SP:304-329`): ключ на «Безпека», имя на «Профіль» (`?gate=new-account`), дисциплины; пока гейт держится, остальное заперто (`:373`); при D4 «Профіль»/«Дисципліни» уходят — куда гейты, не определено, D10 снимает только ученика. Док в настройках: три тела (`AdminDisciplines :115`, `NewAccountGate :60`, `ProfileGalleryEdit :96`); R18 «один контекст дока на цепь», HO:138 «Назад · Готово» только где батч. Каталоги/правило C (page-canon §6; `ST:52-53`) vs D4 (CI §5 №6). D5 «хост в Профіль видит студию» сегодня не так: `PractitionerProfilePage.razor:173` ведёт в личный `/settings?active=profile`; `space-profile` ниоткуда не эмитится кроме `StudioSettingsPage.razor:9`.

## 7. `?active=`
7.1 действующие 33: Акаунт `profile, security, notifications, appearance`; Учень `disciplines, payment-methods, student-people`; Викладач `teach-disciplines, teacher-people, google-calendar, teacher-bookings, teacher-notifications, learning-paths, pages, public-feed, teacher-payments, teacher-subscription`; Простір `space-profile, space-disciplines, rooms, facilitators, space-people, space-bookings, membership-plans, shop, space-pages, space-learning-paths, telegram, messenger, integrations, space-payments, space-subscription, space-notification-defaults` (`ST:37-88`). Неизвестное → первая видимая (`ST:185-194`).
7.2 легаси (`W/Settings/SettingsDeepLinks.cs:41-89`): `/me`: security, personalInfo→profile, disciplines, payments→payment-methods, followers/teacherChannel→student-people, notifications, appearance, privacy→security. `/practitioner`: security, personalInfo→profile, disciplines→teach-disciplines, clients/followers→teacher-people, bookings→teacher-bookings, googleCalendar→google-calendar, payments→teacher-payments, subscription→teacher-subscription, publicFeed→public-feed, notifications, appearance, privacy→security. `/admin`: security, personalInfo→profile, appearance, privacy→security, studio→space-profile, spaces→rooms, instructors→facilitators, disciplines→space-disciplines, telegram, messenger, payments→space-payments, subscription→space-subscription, integrations, notifications. Отдельно: `trust`→`/me/feed?group=trust` (`SettingsDeepLinks.cs:22-23`, `SP:351`); `teacher-billing`/`space-billing`→`…-payments` (`ST:93-97`); `practice` без записи (`:31-33`); `?group=products`→`shop` (`FeedGroupPolicy.cs:138-142`); `?group=membership-plans`→`membership-plans` (`SettingsDeepLinks.cs:29`).
7.3 редиректить при D4: `profile, space-profile, disciplines, teach-disciplines, space-disciplines, rooms, facilitators` (+ легаси `personalInfo, studio, spaces, instructors, disciplines`). Эмиттеры: `PractitionerProfilePage.razor:173`→profile; `:177`→`/practitioner/profile/edit?active=gallery`; `EditProfilePage.razor:46`→profile; `AccountEndpoints.cs:671,:708`→`profile&gate=new-account`; `NewAccountProfilePage.razor:17`; `StudentMeLayout.razor:49`→disciplines; `RoleBasedFeedAssistProvider.cs:19`→`/me/settings?active=disciplines`; `PractitionerGateLayout.razor:41`→teach-disciplines; `AdminDisciplineGateLayout.razor:38`→space-disciplines; `VenuesPage.razor:306`→rooms; `PractitionerProfilePage.razor:62`→`/practitioner/settings/disciplines`. Остальные эмиттеры (не профильные): security (`PasskeyPrompt.razor:78`, `NotificationTarget.cs:84`, `SignInPage.razor:437`, `AccountEndpoints.cs:1394,1445,1586,1663,1773`), notifications (`EmailLetterComposer.cs:61`), googleCalendar (`PractitionerGoogleCalendarConnectEndpoints.cs:28`), integrations (`IntegrationsGoogleConnectEndpoints.cs:27`, `TenantIntegrationAdminEndpoints.cs:59,100`), payments (`CheckoutPage.razor:50`), subscription (`SubscriptionSubjectNotificationHandler.cs:99-100`), learning-paths (`LearningPathEditor.razor:44,370`), teacher-people (`CollaborationsPage.razor:22`), shop (`ProductListPage.razor:28`), pages/space-pages (`PractitionerContentHubPage.razor:19`, `ContentHubPage.razor:18`).
7.4 прочие параметры: `gate=new-account` (`SP:216`), `error` (`:220`), `messenger`,`reason` (`:225`, `MessengerSettingsBody.razor:109,116`), `google`,`reason` (`IntegrationsSettingsBody.razor:118,121`), `gcal` (`GoogleCalendarSettingsBody.razor:110`), `success, ok, error, info, phase, phone` (`SecuritySettingsBody.razor:554-574`). `RedirectTarget` переносит чужие параметры (`SettingsDeepLinks.cs:117-125`).

## 8. Тесты
`SettingsPageGatesTests`, `SettingsPageHostFacetTests`, `SettingsPageTeacherFacetTests`, `SettingsPageStudentFacetTests`, `LegacySettingsRoutesTests`, `EditProfilePageTests`, `StudioSettingsPageTests`, `SettingsRingFlushTests`, `SettingsBodySideInsetCssGuardTests` (`tests/Component/FlowOS.Tests.Component/`); `SettingsTreeTests`, `SettingsDeepLinksTests`, `FeedGroupPolicyTests` (`tests/Unit/FlowOS.Tests.Unit.Web.Account/`); `FlowSegmentedTouchTargetGuardTests` (`tests/Architecture/.../Web/`); `PeopleSettingsBodyTests`, `PersonalInfoSettingsBodyTests` (35 по CI §5 №6); `SettingsCategoryCoverageTests` «предложен, не построен» (CI §5 №6).

## 9. Самопроверка группы C
38 строк (5 хостов + 33 категории). В @page-перечне вошли: `Settings/SettingsPage.razor:2`, `Settings/LegacySettingsRoutes.razor:2,3,4`, `Profile/PractitionerProfilePage.razor:2`; как стабы/эмиттеры: `Practitioner/EditProfilePage.razor:2`, `Practitioner/DisciplinesSettingsPage.razor:2`, `Admin/Settings/DisciplinesSettingsPage.razor:2`, `Admin/Settings/StudioSettingsPage.razor:2`, `Admin/Settings/Telegram/TelegramSettingsPage.razor:2`, `Admin/Settings/Messenger/MessengerSettingsPage.razor:2`, `Student/NewAccountProfilePage.razor:2`, `Student/DisciplinesSettingsPage.razor:2`, `Account/SecuritySettingsPage.razor:2`. Не включены: `Admin/Settings/Billing/PlanComparisonPage.razor:2` (E-7), `Public/PractitionerPublicProfilePage.razor:2` (`/p/{Slug}`), `Student/StudentProfilePage.razor:2` (`/me/profile`).
Не установлено: отдельные `@layout` у `StudioSettingsPage`/`StudentMeLayout` (взято из PI); геометрия кнопки фильтра в `/settings` на ≥880 и затронутость `FeedTopOccluderCssGuardTests`/`HoverGuardTests`; показ часового пояса студии на публичных поверхностях; «Публікація власних подій» (CI §5 №6) — в `S/*` не найдено; метка `space-profile` в UI «Простір», не «Профіль простору»; гейты препода/студии при D4; строки в `StudioSettingsBody` по чтению расходятся с PI на 1-3 (PI на другом коммите).

## Маршрут после пакета I (D12-I1…I11)

Колонка «маршрут после I» — ссылкой на `../route-map.md` §2 (№ строки в таблице 140 директив); судьба и новый маршрут там, здесь не дублируются.

| `@page` группы | route-map §2 № | решение |
|---|---|---|
| `/admin/settings` | №42 | I9 |
| `/me/settings` | №74 | I9 |
| `/practitioner/profile` | №119 | I2 |
| `/practitioner/settings` | №123 | I9 |
| `/settings` | №139 | — |
