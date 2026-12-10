# Карта документації FlowOS

[English](README.md) · **Українська** — переклад; у разі розбіжності чинний англійський текст. Самі
документи, на які веде карта, здебільшого англійською; довідка, гіди й журнал змін — українською.

**Що:** стабільна карта верхнього рівня для `docs/` — оберіть розділ і переходьте.
**Відповідь:** вичерпний індекс по файлах дає `flowos context`; цей файл — лише щоб обрати *розділ*, коли потрібного документа ще не знаєте.
**Стан:** відповідає зробленому.

## Призначення

Цей файл — **стабільна карта верхнього рівня** для `docs/`: один рядок на розділ, щоб обрати потрібний і перейти. Він навмисно **не** є вичерпним індексом по файлах: такий перелік застаріває з першим новим документом, і цей файл уже застарівав (перелічував ~120 із 479 файлів, ADR 0001–0006 із 17). Вичерпний індекс, завжди свіжий, **генерується**.

## Як знайти документ

1. **Повний ранжований індекс — `flowos context`.** `flowos context rebuild` записує `.tmp/flowos/context-index/flowos-context-guide.md`: кожен документ, згрупований за робочим процесом (Architecture Review, Domain Design, Implement, Review PR, …) і ранжований (ранг 1 = канонічне джерело правди). Він перебудовується на кожному коміті й автоматично підказується хуком `context-surface`, тож не застаріває. **Користуйтеся ним, щоб знайти конкретний документ або документи рангу 1 для задачі.**
2. **Ця карта (нижче)** — щоб обрати *розділ*, коли документа ще не знаєте.
3. **`process/context-routing.md`** — яке джерело правди *володіє* кожною ділянкою знань і що завантажувати для кожної команди чи ролі. Канонічний, написаний вручну — не похідний від індексу.

Правила «додай сюди рядок на кожен новий документ» більше немає: індекс по файлах генерується, а ця карта перелічує розділи, які змінюються рідко.

---

## Розділи

Прийшли ззовні? [README репозиторію](../README.uk.md) → *З чого почати* веде практика, студію,
того, хто зважує довіру, і розробника кожного на свою першу сторінку; ця таблиця — наступний клік.

| Розділ | Каталог | Що тут | Почніть із |
| --- | --- | --- | --- |
| Архітектура | `architecture/` | Стек, межі модулів, зберігання, події, тенантність, модель безпеки, автентифікація, розгортання, стратегія тестування, схеми інтеграцій | [`architecture/architecture.md`](architecture/architecture.md), [`architecture/module-boundaries.md`](architecture/module-boundaries.md) |
| Архітектура — доменні схеми | `architecture/domain/` | Доменні схеми по зрізах (practitioner-first, content-hub, межа відкритого ядра, сценарії) | [`architecture/domain/practitioner-first-blueprint.md`](architecture/domain/practitioner-first-blueprint.md) |
| Домен | `domain/` | Єдина мова, bounded contexts, карта контекстів, агрегати, інваріанти, події, команди/запити, робочі процеси | [`domain/bounded-contexts.md`](domain/bounded-contexts.md) |
| ADR | `adr/` | Записи архітектурних рішень, пронумеровані; індекс перелічує всі | [`adr/README.md`](adr/README.md) |
| Продукт | `product/` | Конституція, місія, UX/IA, інформаційна архітектура, обсяг MVP, монетизація, економіка довіри | [`product/product-constitution.md`](product/product-constitution.md) |
| UI | `ui/` | Затверджені дошки (єдине візуальне джерело), специфікації фронтенду, канон, мапа сайту, дизайн сторінок і компонентів (найбільший розділ) | [`ui/README.md`](ui/README.md), [`ui/redesign/board-index.md`](ui/redesign/board-index.md) |
| Патерни | `patterns/` | Патерни тенантності, Blazor, EF Core, подій, платежів, обробки помилок і локалізації | [`patterns/tenant-patterns.md`](patterns/tenant-patterns.md) |
| Процес | `process/` | Definition of Done, робочий процес розробника, правила змін, бар'єри якості, управління проєктом, інженерія з ШІ, чекліст ручного QA | [`process/definition-of-done.md`](process/definition-of-done.md), [`process/context-routing.md`](process/context-routing.md), [`process/manual-qa-checklist.md`](process/manual-qa-checklist.md) |
| Планування | `planning/` | Фази дорожньої карти за віхами (задум, а не поточний стан) | [`planning/development-roadmap.md`](planning/development-roadmap.md) |
| Безпека | `security/` | Базовий рівень безпеки, система аудиту, соціальний вхід, огляд OWASP | [`security/security-baseline.md`](security/security-baseline.md) |
| Експлуатація | `operations/` | Спостережуваність, перевірки здоровʼя, інструкції з налаштування інтеграцій (Telegram, LiqPay, Google, Meta, Zoom), SEO/GEO | [`operations/observability-audit.md`](operations/observability-audit.md) |
| Канали | `channels/` | Архітектура й межі каналу Telegram | [`channels/telegram.md`](channels/telegram.md) |
| Дослідження | `research/` | Оцінки ринку й моделей | — |
| ШІ | `ai/` | Настанови з написання PR і повторно використовувані промпти дизайну | [`ai/pull-request-guidelines.md`](ai/pull-request-guidelines.md) |
| Довідка | `help/` | Статті довідки продукту (українською), показані на [flowos.in.ua/help](https://flowos.in.ua/help) | [`help/README.md`](help/README.md) |
| Гіди | `guides/` | Довгі публічні гіди для практиків і просторів (українською) | — |
| Журнал змін | `changelog/` | Що змінилося для користувачів, один файл на тиждень (українською) | найновіший файл |

## Наскрізні канонічні джерела

- `../AGENTS.md` — канонічні правила роботи для всіх агентів (єдине джерело правил; `../CLAUDE.md` імпортує його й додає шар Claude Code).
- `../.claude/agents/` — субагенти FlowOS (architecture-reviewer, domain-designer, issue-planner, testing-reviewer, pr-author, pr-reviewer).
- `process/context-routing.md` — модель володіння знаннями (одне джерело правди на ділянку) і маршрутизація команд і ролей.

## Звіти — генеруються, не комітяться

Живі звіти генерує демон: `flowos report get current-iteration` / `flowos report get project-health` (будуються демоном наживо; у робочу копію файл не потрапляє). Файли `reports/*.md` у цьому дереві — виведені з ужитку заглушки-переадресації, залишені лише як вказівники.
