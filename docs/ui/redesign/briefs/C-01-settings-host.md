# Заготовка ТЗ · C-1 · Хост настроек `/settings` (T1)

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`
Источники: `../registry/C-settings-d4.md` (§0, §1, §6, §7, §8), CI §2.4, §3.3, HO «Настройки». Ссылки без префикса — от `src/Web/FlowOS.Web/Components/`; `SP` = `Pages/Settings/SettingsPage.razor`, `ST` = `src/Web/FlowOS.Web/Settings/SettingsTree.cs`.

## 1. Назначение
Единственный маршрут настроек `/settings` (`SP:2`; `?active=`, `?gate=`, `?error=`, `?messenger=`): шелл категорий для Student / Teacher / Host, own, layout `MainLayout` (`SP:3`), `[Authorize]` (`SP:4`). Дерево — данные (`ST:101-139`): 33 категории в 4 секциях (Акаунт 4 · Учень 3 · Викладач 10 · Простір 16), видимость по facet (`ST:165-175`), тело — switch (`SP:62-195`). Входы: 3 старых кольца `/me|/practitioner|/admin/settings` и 6 `…/settings/*` — редиректы (`LegacySettingsRoutes.razor:15-27`), 11+ эмиттеров `?active=` (рег. C §7.3), гейты (`SP:304-329`).

## 2. Данные
Хост данных не держит; каждая категория — своё тело (брифы C-10, C-18, C-32; реестр C §1b). Свойства хоста: активная категория, видимость по facet, параметры-носители (`gate`, `error`, `messenger`, `reason`, `google`, `gcal`, `success`, `ok`, `info`, `phase`, `phone`; `SettingsDeepLinks.cs:117-125` переносит чужие параметры). Метки «людей» различны: teacher «Контакти», space «Люди», student «Викладачі» (`ST:44`, #7118). `SettingsCategory.Filled` нигде не передаётся (`SP:370-380`) — значок ✓ мёртв; `SettingsStubBody` без использований.

## 3. Действия
Выбор категории → тело. «Зберегти» в настройках нет: мгновенно по строке (`StudioSettingsBody.razor:8-15`, `SettingsShell.razor:5-6`; правило 4 §5b). Исключения: `NewAccountGateBody` (док «Далі», POST, `:60-67`), гейты дисциплин, кнопка пробного (`SpaceBookingSettingsBody.razor:88-93`), `ProfileGalleryEditBody` (док «Готово», `:96`). Док: HO «внутри категории контекстный «Назад · Готово» только там, где есть батч».

## 4. Состояния
Gate-режимы: ключ аккаунта (`MainLayout.razor:393-440`), new-account name (`SP:311-312`), дисциплины (`SP:323-326`) — пока гейт держится, остальные категории и док заперты (`:373`). Неизвестный `?active=` → первая видимая (`ST:185-194`). Empty/error — по телам.

## 5. Адаптив
Сегодня: `SettingsShell` на ≥880 — `FlowMasterDetail` (`SettingsShell.razor:12`), кольцо рисуется всегда (`:10-11`, `FlowRing Variant=Settings`), правило 5 §5b на wide не реализовано (CI §2.4). 844×390 и 1440 для «списка групп → тело» — артборд `SettingsV3.dc.html` только 390 (канон молчит).

## 6. Что меняет v3.1 (по решениям D12)
| Код | Было → станет | Решение |
|---|---|---|
| P9 | кольцо сверху → список групп (активная первой) → тело на любой ширине | HO-D4, R9 (DEC-178) |
| P3 | описательные поля уезжают в профиль; гейты имени и дисциплин приземляют в `/profile?edit=<раздел>`; старые `?active=` профильных категорий — редиректы в таблицу | D12-G5, I2, I9 (DEC-193, DEC-186) |
| Состав | часовой пояс → «Заняття й політики» (выводится из адреса); вход Google/FB и публичный фид → «Інтеграції»; «Заняття» преподавателя и простора — одна категория с вариантами по facet | D12-G1, G6 |
| Люди | Учень → «Підписки», Викладач → «Контакти», Простір → «Доступи» | D12-G3 |
| P6 | фильтр в «Люди» остаётся — рабочий список | D12-B9 |

## 7. Конфликты и зависимости
Тесты: `SettingsPageGatesTests`, `SettingsPageHostFacetTests`, `SettingsPageTeacherFacetTests`, `SettingsPageStudentFacetTests`, `LegacySettingsRoutesTests`, `EditProfilePageTests`, `StudioSettingsPageTests`, `SettingsRingFlushTests`, `SettingsBodySideInsetCssGuardTests`, `FlowRingTests`; `SettingsTreeTests`, `SettingsDeepLinksTests`, `FeedGroupPolicyTests`; `FlowSegmentedTouchTargetGuardTests`; `SettingsCategoryCoverageTests` («предложен, не построен», CI §5 №6). CSS: `.flow-content:has(.ss)` (`app.css:2175`), `Platform/Studios/StudioStatusSheet.razor.css` (`.ss-*`). Старые `?active=` профильных категорий → редирект «профиль в режиме правки с открытым разделом» (HO:138): **такого контракта URL в коде нет** (рег. C §0.5). Правило C (page-canon §6; `ST:52-53`) vs D4 (CI §5 №6). `EditProfilePage` — кольцо из одного (`:44-52`). D5 «хост в Профіль видит студию» сегодня не так: `PractitionerProfilePage.razor:173` → личный `/settings?active=profile`; `space-profile` эмитит только `StudioSettingsPage.razor:9`.

## 8. Новые строки локализации
Группы HO: «Простір», «Викладач», «Учень», «Акаунт»; новые категории «Заняття й політики», «Оренда залів» (`Settings.Section.*` ключей нет); метка `space-profile` в UI «Простір» (`Settings.StudioLabel`, AdminResource.uk), не «Профіль простору».

## 9. Открытые вопросы (после D12)
- **Остаток Q38** — подписка (`*-subscription`) и умолчания уведомлений студии (`*-notification-defaults`) в таблице HO «Настройки» не названы; состав «Заняття й політики» (перенос/отключения/возвраты в коде не найдены).
- **Словарь `?edit=<раздел>`** не определён (`route-map.md` §9 п.4).
- **R35** — единственное ручное «Зберегти» (пробное, `SpaceBookingSettingsBody.razor:88-93`) vs правило 4.

## 10. Что нарисовать (артборды)
**Волна 1:** M6-1 список групп без кольца, M6-2 «Заняття й політики» (вариант Host), M6-3 «Доступи» с фильтром.
**Волна 2:** тело с док-контекстом «Назад · Готово»; список для Teacher/Student; гейт-состояние; ≥880 master-detail; landscape; тёмная.

## 11. Данные для макета
Профиль сида `mockups` (часть 5 задания D12; состав — `mockup-wave-1.md` §«Сид»): `mock.host` (Host + Teacher, студия «Простір Дихання»), `mock.teacher` (независимый преподаватель с профилем), `mock.student` (ученик с абонементом), `mock.hostnp` (Host без PractitionerProfile, но с именем), `mock.s1…s5` (ученики), 2 клиента CRM без аккаунтов, 3 подписчика.
- **Аккаунт:** `mock.host` (все группы Простір), `mock.teacher` (группа Викладач), `mock.student` (Учень).
- **Строки:** «Доступи»: клиенты, ученики, подписчики со счётчиками (2 клиента, 5 учеников, 3 подписчика); скрытый/заблокированный по одному.

## Дельта D16 (2026-10-12, #7325)

DEC-224: создание помещения — визард из 5 шагов, все условия при создании; «Правила оренди» — только правка; строка квоты «Залів для оренди · 1 з 1 · Pro — без ліміту» (DEC-221).

## Дельта D23 (2026-10-13, #7417)

DEC-256: порядок групп прежний (Акаунт → Учень → Викладач → Простір), состав «Простір» — 12 строк с коротким состоянием справа; DEC-257: «Доступи»; DEC-259…261: страница с акцентом, оплата по группам, тариф и «Що нового».

## Дельта D22 + D24 (2026-10-13, #7418)

DEC-267: «Профіль → Сповіщення» — «Куди» (У FlowOS, Push, Telegram, Messenger, Email только обязательное) и тихие години с «Пропускати в тихі години» по типам.
