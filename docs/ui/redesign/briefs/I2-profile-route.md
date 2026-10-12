# Заготовка ТЗ · I2 · Единый `/profile`: что видит каждый facet, режим правки, вход по аватару (T1)

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `task/task-docs-record-d12-decisions-route-map-7287` @ `main` `f4eb5405d`
Основание: D12-I1, I2, I5, I11 (DEC-186, DEC-198), Q40 (DEC-195), HO D5/D6/D2 (DEC-179, DEC-180, DEC-176); `../route-map.md` §2, §4.1, §6, §8 (фаза R5). Тир T1: меняет маршрут, структуру профиля и вход в него. Ссылки без префикса — от `src/Web/FlowOS.Web/Components/`.

## 1. Назначение
Один маршрут `/profile` вместо `/practitioner/profile`, `/me/profile`, `/practitioner/profile/edit`, `/practitioner/media-library` (последний — сегодня stub). Facet решает, что показать: ученик → себя, преподаватель → себя, хост → студию (D5). Режим правки — `/profile?edit=<раздел>` (закрывает URL-контракт Q37). Вход: тап по аватару в хедере (I11); плитка «Профіль» в лаунчере остаётся дублем; `FacetRoutes.Profile` (`FacetRoutes.cs:20-23`) возвращает `/profile`. Публичный профиль `/p/{slug}`, `/s/{slug}` не меняется (D12-I1).

## 2. Данные
Состав разделов — HO «Компонент профиля v3.1» и PI §2 (поля, дубли, без редактора); здесь только то, что меняет пакет I.
| Что | Сегодня | После |
|---|---|---|
| Маршрут свой профиль | `/me/profile` (ученик, `[Authorize]` + `StudentMeLayout`), `/practitioner/profile` (Teacher/Host, `PractitionerOrHost`) | `/profile` |
| Правка | «Редагувати» → `/settings?active=profile` (`PractitionerProfilePage.razor:173`); галерея → `/practitioner/profile/edit?active=gallery` (`:177`) | `/profile?edit=<раздел>`; разделы правки: «Ім'я й місто · Фото» (ученик), «Про мене · Фото · Зв'язок · Розклад» (преподаватель), «Про простір · Фото · Зали · Викладачі · Розклад» (студия) |
| Зали и викладачі студии | `/practitioner/venues*`, `/practitioner/instructors*` (страницы) | разделы правки профиля студии; страницы удаляются (I5) |
| Гейты имени и дисциплин | `/settings?active=profile&gate=new-account`, `/settings?active=<дисциплины>` | `/profile?edit=<раздел>` (G5) |
| Аватар в хедере | без диска, инициал «?»/«3» | диск `--paper-2` 32px; инициал на диске (Q40) |

## 3. Действия
Одно primary на экране — «Редагувати» (HO D5). Действия правки — док «Скасувати · Зберегти» (P3, только профиль, A3); шторки раздела в правке в док повторно не входят (R18). Смена аватара остаётся мгновенной (HO:93; HO Q4 — открыт). Батч пишет по агрегату за раз, последовательно, частичная ошибка — у раздела (G4).

## 4. Состояния
- **Student** — «Ім'я й місто · Фото»; без ссылки (поле `SocialMediaLink` ученика переносится в «Ім'я й місто», G2).
- **Teacher без tenant** — свой профиль.
- **Host (без роли Teacher)** — профиль студии; hero собирается из человека и tenant (PI §3.3, `ProfileHeroClient.cs:73-149`).
- **Teacher + Host** — решениями D12 не названо; сегодня «по активному facet» (`PractitionerProfilePage.razor:243,289-298`, PI §3.4) — **открыто** (`route-map.md` §9 п.3).
- **Host без PractitionerProfile, но с именем** — `HasPractitionerProfile=false`, `IsPublic=false`; «город записать некуда» (PI §3.3).
- Профиль без фото — аура как фон (HO D3).

## 5. Адаптив
390×844 — артборды v3.1 (HO таблица); ≥880, 844×390, 1440 — канон молчит. Хедер сплошной в правке и при открытой шторке.

## 6. Что меняет v3.1 (по решениям D12)
| Код | Было → станет | Решение |
|---|---|---|
| Маршрут | три страницы + stub → `/profile` | D12-I2 (DEC-186) |
| Вход | профиль спрятан в лаунчере → тап по аватару | D12-I11 (DEC-198) |
| Меню аккаунта | дропдаун в хедере (#7053) → в шапке профиля | D12-I11 |
| Аватар | без диска → диск 32px | D12-Q40 (DEC-195) |
| P3 | поля из `/settings` → правка на профиле | HO-D2 (DEC-176), D12-G2 |
| Зали/Викладачі | страницы → разделы правки | D12-I5 |
| P6 | фильтра в профиле нет (в т.ч. в шторках разделов) | D11b (DEC-185) |
| Редиректы | `?active=` профильных категорий, `/practitioner/media-library`, `/me/membership` → в одну таблицу | D12-I9 |

## 7. Конфликты и зависимости
Права на `/profile`: проверка внутри страницы по facet (`route-map.md` §4.1). Тесты (`route-map.md` §7, R5): `EditProfilePageTests`, `StudioSettingsPageTests`, `PersonalInfoSettingsBodyTests` (35), `FlowAccountMenuTests`, `FlowRoleBadgeTests`, `LauncherSheet`-тесты, `SettingsPage*FacetTests`, `NavDockThreeKeysGuardTests`, `PageSpecRouteGuardTests`, `SitemapDocCoverageGuardTests`; E2E: 20 файлов тестов, 6 скриптов проверки с литералами I2. Эмиттеры: `FacetRoutes.cs:22,23`, `MainLayout.razor:246,296`, `ActivateFacetPage.razor:36`, `LauncherSheet.razor:25,260`, `NotificationTarget.cs:81`, `PractitionerEndpoints.cs:81`, `ProfileHeroClient.cs:135`, `TeacherDisciplinesSettingsBody.razor:129`, `PersonalInfoSettingsBody.razor:53,125`, `FindSpacePage.razor:66` (`route-map.md` §3 I2). Зависит от HO шагов 4, 7, 8 и R0.

## 8. Новые строки локализации
Кандидаты: подписи разделов правки; «Редагувати»; диск аватара — aria; бюджет `Detail` ≤ 40 симв.

## 9. Открытые вопросы (после D12)
- **Teacher + Host на `/profile`**: кто показывается при двух ролях.
- **Словарь `?edit=<раздел>`** (photos, halls, instructors, about, space…) не определён.
- **HO Q3** «Інші ваші профілі» vs бейдж роли; **HO Q4** аватар в правке; **HO Q7** хост без практик-профиля с ролью Teacher.
- **HO Q6** портретный кроп и модерация.

## 10. Что нарисовать (артборды)
**Волна 1:** O-1 хедер: аватар на диске, тап → профиль (общий с `F-15`); O-2 хедер прозрачный поверх фото.
**Волна 2:** профиль ученика / преподавателя / студии в правке (артборды `ProfileV31` есть) с `?edit=`; профиль хоста без PractitionerProfile; «Зали» и «Викладачі» как разделы правки; меню аккаунта в шапке профиля.

## 11. Данные для макета
Профиль сида `mockups` (`mockup-wave-1.md` §«Сид»): `mock.student` (фото, город, 3 дисциплины), `mock.teacher` (bio, 7 соцсетей, 6+ фото, 4 дисциплины, стаж), `mock.host` (студия: лого, описание, адрес, телефон, 6+ фото, 2 зала с фото, 3 викладача), `mock.hostnp` (имя, без PractitionerProfile).
