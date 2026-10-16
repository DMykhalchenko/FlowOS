# Аудит `docs/ui` (E0) + план переписи ссылок blueprints/contracts

Trace ID: D44-D1 · D44-D2 · D44-D3 · D44-D4 · DEC-344 · Эпик #7633 · задача #7640.

Основание: [`decisions-D44-delivery-process.md`](decisions-D44-delivery-process.md) D44-D1…D4 (§7a), DEC-344 items 2–3. **Ничего не удаляется этой задачей** (D44-D2): это классификация + план. Удаление легаси идёт **позже**, в PR переписи соответствующей страницы/правила, по плану переписи ссылок ниже (иначе `DocsUiLinkGuardTests` и ссылки из кода ломаются).

## Правило (DEC-344)

- **D44-D1. Цепочка источников:** canvas (визуал) → D-документ (решение) → DEC (запись) → `pages/**/spec.md` → `component-canon.md`/`design-tokens.md` (правила) → код. Каждое звено называет предыдущее по ID; правило не дублируется.
- **D44-D2. Замена, а не добавление:** файл/секция `docs/ui/**`, противоречащий D13–D43, удаляется **в PR нового правила**, после плана переписи ссылок. История — git + DEC как Superseded.
- **D44-D3. Аудит:** каждый файл — `current` / `replace` / `remove` + DEC-замена; корневые файлы — по содержимому.
- **D44-D4. D-документы не перемещаются** (165 упоминаний в 18 файлах сломались бы) — остаются на месте с шапкой «Перенесено: DEC-…».

## Дрейф против DEC-344

DEC-344 (ветка D43): 1047 файлов; blueprints цитируется 290 / contracts 210. Живое `main`: **976 `.md`+`.html`** в `docs/ui`; цитирующих файлов по всему трекнутому дереву (команда: `git grep -lE '<tgt>/' -- '*.md' '*.cs' '*.razor' '*.js' '*.json'`) — blueprints **55 файлов** (из них **4** в `src/`), contracts **37 файлов** (0 в `src/`). Числа DEC считались иначе (вхождения/ветка D43); первый замер этой доки (`grep -rl` только по `*.md/.cs/.razor`) давал 48/35 и 2 src — он пропускал `.js`, `.claude/` и `tests/` (поправлено по ревью Tesseract). Правило то же.

## Классификация по каталогам (976 файлов)

| Каталог | Файлов (.md/.html) | Решение | Основание |
|---|---|---|---|
| `redesign/` (canvas, screens, decisions-D*, project, briefs, registry) | 457 | **current** | Источник цепочки D44-D1; D-документы остаются (D44-D4) |
| `pages/**/spec.md` + mockup | 245 | **current**, переписывается в PR страницы (R3) | Страница правится на месте; маршрут с внешней ссылкой не меняется (D44-R3) |
| `components/**/spec.md` + mockup | 236 | **current**, адаптируется при переписи | Спеки компонентов обновляются на месте |
| `blueprints/` | 19 | **replace/remove после переписи ссылок** | Легаси; заменяется цепочкой redesign (таблица ниже) |
| `contracts/` | 7 | **replace/remove после переписи ссылок** | Легаси; то же |
| `references/` | 1 | **current** | — |
| корень | 11 | по содержимому (ниже) | D44-D3 |

## Корневые файлы (11)

| Файл | Решение | Примечание |
|---|---|---|
| `component-canon.md` | **current** | Правила (D44-D1), правятся на месте |
| `page-canon.md` | **current** | То же |
| `design-tokens.md` | **current** | То же |
| `archetypes.md` | **current** | Архетипы (feed/form/settings) — актуальны |
| `design-policy.md` | **current** | Политика дизайна |
| `ux-foundation.md` | **current** | Метод + test-contract |
| `sitemap.md` | **current** | Карта маршрутов, под `SitemapCoverage`-гардом |
| `brand-mark-wordmark-and-spinner.md` | **current** | Бренд-марка |
| `icon-system-spec.md` + `icon-registry.solar.reference.json` | **current** | Иконки (D33) |
| `copy-audit-2026-10.md` | **replace** → поглощается аудитом копирайта редизайна (D42/D45); отдельный разовый документ | Разовый аудит, не канон — пометить Superseded когда тон D42 разнесён |
| `README.md` | **current (update)** | Индекс областей — обновить по итогам аудита |

## `blueprints/` (19) — replace/remove + заменяющая цепочка

> Привязка по области; **точный DEC/этап подтверждает владелец/UX** там, где помечено «?».

| Файл | Заменяется | Этап удаления |
|---|---|---|
| `billing-subscription-ux.md` | D-пакеты (подписки), DEC-093/094/095, эпик #7402 | PR страниц подписок |
| `booking-flow-waitlist-availability.md` | D05/D26/D50 (запись, до занятия, фасеты) | PR /s записи (P1) |
| `calendar-hoteling-spec.md` | D16 (приміщення/hoteling), DEC-094 | PR календаря/приміщень |
| `cross-channel-experience.md` | D22 (push/живые сигналы), ADR-0002 (чат→Slack) | PR «Актуальне»/«Вхідні» (E2) |
| `feedback-reviews-experience.md` | trust-поверхности (рефлексия) — область **?** | **?** подтвердить владельцем |
| `gamification-framework.md` | D-гейміфікація (#6274/#6573) — область **?** | **?** (возможно deferred, не superseded) |
| `loyalty-rewards-experience.md` | **?** — лоялті не в текущем roadmap | **?** подтвердить (deferred vs remove) |
| `mobile-pwa-experience.md` | D33 (links/pwa/icons) | PR PWA/иконок |
| `notifications-ux.md` | D22/D42/D43 (push, сообщения, точки входа) | PR «Вхідні» (E2) |
| `onboarding-first-run-blueprint.md` | гейт дисциплин, D-онбординг | PR онбординга |
| `packaging-pricing-entitlement-ux.md` | D-пакеты, DEC-093/094 (тарифы) | PR тарифов |
| `platform-admin-console-ux.md` | D34–D38 (платформа), admin→feed (#2473) | PR платформенных страниц |
| `privacy-consent-legal-ux.md` | D28 (согласия/лимиты), D38 (legal) | PR согласий/legal |
| `public-storefront-discovery-ux.md` | D34–D36/D51 (public/landing/directions) | PR публичных страниц |
| `reporting-bi-experience.md` | **?** — репорты не в текущем roadmap | **?** подтвердить (deferred vs remove) |
| `scheduling-wizard-and-event-calendar-blueprint.md` | D21/D47/D50 (wizard+, пикеры, фасеты события) | PR создания события |
| `settings-ux.md` | D23 + эпик #6941 (реорг налаштувань) | PR дерева настроек |
| `telegram-experience.md` | ADR-0002 (Telegram вышел из продукта → Slack-координация; клиентский TG — отдельно) | **remove** когда клиентский TG решён |
| `README.md` | индекс blueprints — удаляется последним, с каталогом | последний PR каталога |

## `contracts/` (7) — replace/remove + замена

| Файл | Заменяется | Этап |
|---|---|---|
| `accessibility-responsive.md` | D31 + D41 (состояния/фокус/a11y) | PR a11y-правил |
| `authentication-authorization.md` | D18/D32, DEC-121/156 (двери входа) | PR входа (P1) |
| `data-access-patterns.md` | **?** — архитектурный контракт, не UI-канон; возможно **переезжает в `docs/architecture/`**, а не удаляется | **?** подтвердить |
| `frontend-architecture-and-client-experience.md` | `component-canon.md` + D44 (доставка) | PR при разнесении в canon |
| `loading-and-progress-spec.md` | D41 (busy/loading, скелетоны) | PR состояний |
| `mobile-navigation.md` | D46 (навигация, док, launcher) | PR навигации |
| `README.md` | индекс contracts | последний PR каталога |

## План переписи ссылок (D44-D2 — до любого удаления)

Легаси нельзя удалить, пока на него есть ссылки: `DocsUiLinkGuardTests` требует разрешимости, а код сломается. Для каждой группы — переписать ссылку на **заменяющее звено цепочки** (D-документ/DEC/spec из таблиц выше), затем удалять файл в том же PR.

**`blueprints/` — 55 цитирующих файлов** (`git grep -lE 'blueprints/' -- '*.md' '*.cs' '*.razor' '*.js' '*.json'`)**:**

| Группа | Файлов | Как переписать |
|---|---|---|
| `docs/ui/**` | 33 | на D-документ/spec из таблицы blueprints выше (та же цепочка) |
| `docs/architecture/**` | 8 | на ADR/`component-canon` или оставить как исторический указатель с пометкой Superseded |
| `src/**` (код) | 4 | `ContentHub/.../LegalDocumentPublished.cs`, `DocumentVersion.cs`, `wwwroot/service-worker.js`, `wwwroot/telegram-miniapp/app.js` — ссылки в комментариях/доках; переписать на заменяющий D-документ **в PR соответствующей страницы/ассета** |
| `docs/product/**` | 3 | на D-документ соответствующей области |
| `docs/process/**` | 2 | на DEC/процессный документ |
| `tests/**` | 1 | точечно на DEC/spec |
| `.claude/**` | 1 | на DEC/spec (инструкция агента) |
| `docs/{trace-map,research,domain}` | 3 | точечно на DEC |

**`contracts/` — 37 цитирующих файлов:** `docs/ui/**` 22, `docs/architecture/**` 4, `docs/process/**` 3, `docs/domain/**` 3, `docs/adr/**` 2, `trace-map` 1, `docs/ai/` 1, `.claude/**` 1 → каждая на заменяющее звено (таблица contracts). `src/` — **0** (контрактов в коде нет, безопаснее blueprints).

**Порядок:** сначала группы `docs/ui/**` (внутри эпика), затем внешние области (`architecture`/`product`/`process`/`domain`), `src/` — последними и только в PR соответствующей страницы. README каталогов — в самом конце.

## Структурные пробелы (к сведению, не этой задачи)

Замер §7a (ветка D43): 21 из 125 спек компонентов без кода; 9 из 126 спек страниц без `@page`; 23 маршрута без спеки. Живьём сейчас 126 спек компонентов и 126 спек страниц. Точный перечёт «спека без кода / @page» — отдельная задача (сверка `Source:` каждой спеки с `src/`), гарды `DeadComponent`/`PageSpecRoute`/`FoldedRouteDeclaration` их уже ловят.

## Оговорки

- Решение каталога — по роли в цепочке D44-D1; **пофайловое `replace` для 976 контентных файлов не раскрывается построчно** там, где оно единообразно (`current`): раскрыты легаси (blueprints/contracts/корень), где решения реальны.
- Пометки **«?»** (feedback-reviews, gamification, loyalty, reporting, data-access-patterns) — область не в явном roadmap или это архитектурный, а не UI-контракт: **deferred-но-оставить vs remove** решает владелец/UX до удаления.
- Ничего не удалено этим PR (D44-D2). Удаление — в PR заменяющего правила по плану выше.
