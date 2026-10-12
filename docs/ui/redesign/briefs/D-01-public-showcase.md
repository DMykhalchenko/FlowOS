# Заготовка ТЗ · D-01 · D-02 · Публичные витрины `/p/{slug}` и `/s/{slug}` (T1)

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`
Источники: `../registry/D-public-auth.md` (§0, §2, §5), PI §5.4, HO D3/D7/R3/R7. Ссылки без префикса — от `src/Web/FlowOS.Web/Components/`. Профиль как таковой (PI/HO) уже T1 — здесь публичный foot action и hero.

## 1. Назначение
Публичная витрина практика (`Pages/Public/PractitionerPublicProfilePage.razor:2`) и студии (`Pages/Public/StudioPublicHomePage.razor:2`). Layout `LandingLayout`, anon, ракурс public/guest. Входы: каталог `/practitioners`, поиск, внешние ссылки, OG-превью.

## 2. Данные
| Поле | Показ | Источник | Правка |
|---|---|---|---|
| Аватар/логотип, имя, роль, дисциплины, био | `.pub-hero` / `.sh-hero` (`:81-112`, `:89-152`) | `PublicPractitionerProfileDto` / `StudioPublicHome` | профиль в режиме правки (D2) |
| Главное фото | **нет в публичном DTO** (`PractitionerPublicProfilePage.razor:175-177`) | `DefaultGalleryRef` не прокинут | галерея |
| Ближайшая сессия (CTA) | `.pub-cta-key` «Записатись: d MMM, HH:mm» (`:330-337`) | `GetUpcomingClassesByInstructorAsync` (cap 20), показ 5 + «Показати ще» (`:248-253`, `:377-380`) | не правится |
| Подписка | `.pub-plate` «Слідкувати» (`:122-130`), `.sh-follow` в hero (`StudioPublicHomePage.razor:110-123`) | claim `PlatformActorId` (`_canFollow :422`) | — |
| Адрес/телефон/укриття/живлення (студия) | `.sh-actions` карта·звонок·CTA (`:161-182`) | `StudioPublicHome`, JSON-LD | профиль |

## 3. Действия
`/p`: **один** ключ «Записатись» в фиксированной плашке `.pub-cta-wrap` (`bottom:0`, `max-width:448px`, `--dock`, `min-height:44px`, `.css:489-549`); плашка отсутствует без сессий (`:330`, тест `StickyCta_Absent_WhenNoSessions`, `PractitionerPublicProfileAuraTests.cs:328`). `/s`: ничего фиксированного; CTA «Записатися на заняття» ведёт на `/s/{slug}/classes` (`:178`), «никогда не скрывается» (`:154-160`). D7/R7: до **двух** ключей (действие + колокольчик подписки), волосяная линия между, гостю дока нет.

## 4. Состояния
Без сессий: `/p` без плашки; `/s` — CTA всегда. Колокольчик гостя: `_canFollow` только для вошедшего — куда ведёт для гостя, неизвестно. OG: `/p` — аватар или `/brand/og-default.png` (`:53-54`), `/s` — первая сессия с картинкой, иначе нет `og:image` (`:43-54`).

## 5. Адаптив
`.pub-cta*` без медиа-запросов (только `hover`, `min-width:420px`); плашка ~72px из 390 в landscape (≈18%) поверх sticky-хедера — *не проверено*. Футер `.lp-footer` перекрывается плашкой (*не проверено*). 1440 — макета нет.

## 6. Что меняет v3.1 (по решениям D12)
| Код | Было → станет | Решение |
|---|---|---|
| P4 | `.pub-cta`/`.cf-dock`/`.fb-dock` → один примитив foot action (≤ 2 ключа: действие + подписка); `AuthDock` — отдельный примитив воронки | D12-E1 (DEC-191), HO-D7 |
| P4 | колокольчик гостя → вход с намерением «підписатися»; на `/s` без занятий ключа нет; карта и звонок → «Про простір» | D12-E2 |
| P6 | на `/p` — «Показати ще», без фильтра | D12-E3, D11b |
| P7 | hero → фото на весь экран; OG из главного фото (кроп 1.91:1); `og-default.png` перерисовывается отдельной задачей | HO-D3, D12-E4 |
| P8 | имя в hero и заголовки — `--display` | D12-H1, H2 |
| P10 | укриття/живлення — в «Про простір» публичной студии | HO-D8 |

## 7. Конфликты и зависимости
Резерв `--dock-h` (`radzen-theme.css:609`, `.pub-shell--has-cta .css:546`), не `--dock-fade-h`; `DockBottomReserveGuardTests` про `FlowDock`, `.pub-cta` в нём нет (чтение). Cookie z40 (`CookieConsent.razor.css:13`) vs плашка z30: `--consent-floor` срабатывает через `.flow-bottom-bar`, у `.pub-cta-wrap` этого класса нет. Тесты: `PractitionerPublicProfileAuraTests` (`:154,:180,:328,:390`), `ThemeTokenCssGuardTests.cs:32`, `PublicChromeOwnershipGuardTests`, `NavDockThreeKeysGuardTests`, `PublicProfileNoTrustSignalGuardTests` («Довіра никогда»). Спека: «`s/[Slug]` is deliberately NOT changed here» (`p/[slug]/spec.md:202`). Решение #6926 (карта/звонок в hero, 2026-10-02).

## 8. Новые строки локализации
Кандидаты: подпись колокольчика (подписка/отписка), ключ foot action для `/s`; существующий `PractitionerPublic.PrimaryCta`; бюджет ≤ 40 симв.

## 9. Открытые вопросы (после D12)
- **HO Q2** — разведение иконок колокольчика (подписка vs «Сповіщення»).
- **HO Q6** — портретный кроп и модерация фото на весь экран.
- Куда ведёт «Записатися» на `/s` (сегодня на `/s/{slug}/classes`, `StudioPublicHomePage.razor:178`) при едином foot action.

## 10. Что нарисовать (артборды)
**Волна 1:** M7-1 `/p` с foot action из двух ключей, M7-2 то же, тёмная, M7-3 `/s` с foot action, M7-4 `/s` без занятий.
**Волна 2:** гость → вход; подписан; `/p` без сессий; без фото (аура); landscape; 1440.

## 11. Данные для макета
Профиль сида `mockups` (часть 5 задания D12; состав — `mockup-wave-1.md` §«Сид»): `mock.host` (Host + Teacher, студия «Простір Дихання»), `mock.teacher` (независимый преподаватель с профилем), `mock.student` (ученик с абонементом), `mock.hostnp` (Host без PractitionerProfile, но с именем), `mock.s1…s5` (ученики), 2 клиента CRM без аккаунтов, 3 подписчика.
- **Публичные страницы:** `/p/{slug}` преподавателя `mock.teacher` (≥6 занятий на неделю, есть ближайшая сессия), `/s/mock-prostir` студии `mock.host` (занятия есть); для «без занятий» — отдельный тенант `mock-prostir-empty` (студия без расписания).

## Дельта D13 (2026-10-12, #7304)

DEC-206 P1–P6, A8: герой на весь экран, прозрачная шапка (wordmark + глобальный поиск + поделиться), круглые кнопки разделов, пилюля «Записатися» (тонированное стекло) + колокол, вход шторкой по действию; с 1024 фото слева 46%. Источник: `decisions-D13-canvas-wave1.md`.
