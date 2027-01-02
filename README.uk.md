# FlowOS

[English](README.md) · **Українська** — переклад; у разі розбіжності чинний англійський текст.

[![.NET](https://img.shields.io/badge/.NET-11-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![C#](https://img.shields.io/badge/C%23-language-239120?logo=csharp&logoColor=white)](https://learn.microsoft.com/en-us/dotnet/csharp/)
[![Blazor](https://img.shields.io/badge/Blazor-UI-512BD4?logo=blazor&logoColor=white)](https://blazor.net)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-DB-4169E1?logo=postgresql&logoColor=white)](https://www.postgresql.org)
[![License](https://img.shields.io/badge/License-Apache%202.0-blue)](LICENSE)
[![OpenSSF Best Practices](https://www.bestpractices.dev/projects/18003/badge)](https://www.bestpractices.dev/projects/18003)

FlowOS — платформа для сталої, тривалої людської взаємодії, що спирається на довіру, намір і
особисту відповідальність. Вона дає практикам, студіям і учням інструменти, щоб будувати справжні
стосунки на заробленій репутації, а не на привʼязці до сервісу.

Продукт працює на **[flowos.in.ua](https://flowos.in.ua)** (продакшн із 2026-08-17), українською.
Публічні зобовʼязання платформи — у [Конституції продукту](docs/product/product-constitution.md),
філософська основа — у [Місії](docs/product/mission.md) (обидва документи поки англійською).

## З чого почати

Оберіть рядок, що описує вас; кожне посилання веде на потрібну сторінку за один клік.

| Ви | Почніть із | Далі |
|---|---|---|
| Практик, викладач або студія, що хоче **користуватися** FlowOS | [flowos.in.ua](https://flowos.in.ua) | [Довідка](https://flowos.in.ua/help) — покрокові статті, їхні джерела в [`docs/help/articles/`](docs/help/articles/) |
| Той, хто вирішує, чи можна FlowOS **довіряти** | [Конституція](docs/product/product-constitution.md) | [Місія](docs/product/mission.md) · [Бачення](docs/product/vision.md) · [Довіра — економіка довіри](docs/product/trust-economy.md) |
| Розробник, що хоче **долучитися** | [CONTRIBUTING.uk.md](CONTRIBUTING.uk.md) | [AGENTS.md](AGENTS.md) — правила коду, тестів і PR (англійською) · [Кодекс поведінки](CODE_OF_CONDUCT.uk.md) |
| Розробник, що хоче **зрозуміти устрій** | [Огляд архітектури](docs/architecture/architecture.md) | [Карта документації](docs/README.uk.md) — усі розділи `docs/` · [Журнал рішень](docs/domain/decision-log.md) |
| Той, хто знайшов **вразливість** | [SECURITY.uk.md](SECURITY.uk.md) | — ніколи не публічною задачею |

## Стан репозиторію

20 модулів (bounded contexts) живуть у `src/Modules/` (Attendance, Booking, Compliance, ContentHub,
Conversations, CRM, Gamification, Integrations, LearningPaths, Leasing, Memberships, Messenger,
Notifications, Payments, Platform, Practitioner, Relationships, Scheduling, Shop, Telegram); хост
`src/Web` збирає їх докупи. **Продакшн обслуговує справжніх користувачів на
[flowos.in.ua](https://flowos.in.ua) з 2026-08-17.** Staging оновлюється після кожного злиття в
`main`; на продакшн збірку переносять вручну, за дайджестом образу, у будь-який день —
збірку, перевірену на staging, із зеленим `ci` ([правила релізу](docs/process/project-management/release-windows.md)).

Поточна віха й робота в процесі — наживо в
[GitHub Milestones](https://github.com/DMykhalchenko/FlowOS/milestones) та
[Issues](https://github.com/DMykhalchenko/FlowOS/issues); статичного знімка стану тут немає, бо він
застаріє. *Фази* дорожньої карти (задум, а не поточний стан):
[Development Roadmap](docs/planning/development-roadmap.md).

## Показники якості

Кожен значок нижче вимірює **`main`** — не pull request і не staging — і обчислюється на запит із
найновішого вердикту по `main` з **будь-якого** з двох джерел: прогону власного конвеєра демона
`flowos-ops` на збірковому вузлі або прогону workflow `ci` на GitHub Actions, чий `ci-summary` демон
зберігає для кожного прогону ([flowos-ops#2787](https://github.com/DMykhalchenko/flowos-ops/issues/2787)).
Перемагає новіший. Коли жоден збірковий вузол не працює, відповідає друге джерело, тож значок не
сіріє лише тому, що конвеєр демона стоїть.

[![ci](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Fci.json)](https://github.com/DMykhalchenko/FlowOS/commits/main)
[![coverage](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Fcoverage.json)](https://flowos-ops.mykhalchenko.org/coverage/DMykhalchenko/FlowOS/latest/)
[![lint-ps1](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Flint-ps1.json)](docs/process/quality-gates.md)
[![lint-sh](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Flint-sh.json)](docs/process/quality-gates.md)
[![lint-md](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Flint-md.json)](docs/process/quality-gates.md)
[![lint-yaml](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Flint-yaml.json)](docs/process/quality-gates.md)
[![lint-py](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Flint-py.json)](docs/process/quality-gates.md)
[![secrets](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Fsecrets.json)](docs/process/quality-gates.md)
[![audit](https://img.shields.io/endpoint?url=https%3A%2F%2Fflowos-ops.mykhalchenko.org%2Fbadge%2FDMykhalchenko%2FFlowOS%2Faudit.json)](docs/process/quality-gates.md)
[![codecov](https://codecov.io/gh/DMykhalchenko/FlowOS/graph/badge.svg)](https://codecov.io/gh/DMykhalchenko/FlowOS)

| Значок | Що він вимірює на `main` |
|---|---|
| **ci** | Вердикт усього прогону з будь-якого джерела — restore, audit, format, lint, `lint-ps1`/`lint-yaml`/`lint-py`/`lint-md`/`lint-sh`, secrets, build, test. Пʼять окремих лінтерів входять у вердикт із [flowos-ops#1394](https://github.com/DMykhalchenko/flowos-ops/issues/1394); до того вони звітували поряд із зеленою позначкою, нічого не блокуючи. |
| **coverage** | Покриття рядків усього рішення. Його вимірює нічний повний прогін на GitHub Actions (`nightly.yml`, #11149) і несе у своєму `ci-summary` (`coverage.line`); демон показує новіше з цього та власного кроку `coverage` (flowos-ops#3067). Веде на звіт по файлах для найновішого виміряного коміту. Старше за 48 год — показує `stale`, без жодного виміру — `not measured`; ніколи не число нізвідки і ніколи не 0 %. |
| **codecov** | Покриття рядків із Codecov (#12611), без міграцій EF (`.github/codecov.yml`). Міграції згенеровані, становлять дві третини рядків і майже всі виконуються тестами, тож бейдж **coverage** вище, який їх рахує, показує більше. Число дає прогін `ci` на `main`, який знову збирає покриття: усі набори, що запускає `ci`, разом із контейнерними. Нічний вимір вище рахує ще й набори, які `ci` пропускає за легкого обсягу змін. Codecov зберігає історію по файлах і, для pull request, зміну відносно бази. |
| **lint-ps1 · lint-sh · lint-md · lint-yaml · lint-py** | По значку на кожен лінтер, кожен читається з найновішого запуску `ci` на `main`: PSScriptAnalyzer, shellcheck + shfmt, markdownlint, yamllint і ruff. Червоний колір каже, який інструмент щось знайшов. 11.12.2026 вони замінили один значок **lint**: той означав `hadolint` для Dockerfile-ів, який запускає лише збірковий вузол, тож без вузлів показував `not measured`. stylelint + eslint теж запускаються в `ci`, але значка поки не мають. `dotnet format` — окремий крок `format`, його покриває **ci**. |
| **secrets** | Сканування дерева `gitleaks` на сервері. Хук pre-commit запускає ту саму конфігурацію; це та половина, яку не можна пропустити. Будь-яке джерело: крок `secrets` демона або крок `Secret scan (gitleaks, committed tree)` прогону Actions. |
| **audit** | `dotnet restore` з аудитом NuGet — відома вразлива залежність його валить. Будь-яке джерело: крок `audit` демона або крок `Security scan (vulnerable NuGet packages)` прогону Actions. |

**Сірий значок — не «пройдено».** Три стани навмисно не зелені, і жоден не показує числа:

- `not measured` — жодне джерело не має прогону на `main`, що несе цю перевірку; крок, який прогін
  Actions записав як `skipped`, вважається ненесеним. Ніколи не `0%`: відсутній вимір — не вимір нуля.
- `stale <вік>` — найновіший прогін, що *несе* перевірку, старший за 48 годин. Значок показує вік,
  а не останнє значення, бо триденне `72.4%` на око не відрізнити від сьогоднішнього.
- прогін без вердикту — покинутий, витіснений, ще триває — пропускається, а не показується як
  провал: він нічого не виміряв про коміт.

Окремого значка для `lint-ps1`/`lint-yaml`/`lint-py`/`lint-md`/`lint-sh` немає: кожен із них — крок
прогону, тож червоний крок робить червоним **ci**, а прогін називає крок.

Обовʼязкова перевірка статусу для `main` — `ci`, вердикт workflow GitHub Actions
[`.github/workflows/ci.yml`](.github/workflows/ci.yml) (прочитано з branch protection 2026-12-10).
Демон `flowos-ops` також ставить статус `flowos/ci` зі свого конвеєра; яка з двох перевірок захищає
`main` — налаштування власника, описане в
[GitHub review and protection](docs/process/github-review-and-protection.md). Значки читають
опубліковані результати демона — контракт ендпойнта в
[flowos-ops#1325](https://github.com/DMykhalchenko/flowos-ops/issues/1325), що саме перевіряє кожен
бар'єр — у [Quality Gates](docs/process/quality-gates.md).

## Основні документи

Документи нижче поки англійською.

- [Карта документації](docs/README.uk.md) — розділи `docs/`, кожен зі своєю стартовою сторінкою
- [Domain Design Process](docs/architecture/domain-design-process.md) ·
  [Practitioner-First Blueprint](docs/architecture/domain/practitioner-first-blueprint.md)
- [Огляд архітектури](docs/architecture/architecture.md)
- [Канонічний стек](docs/architecture/stack.md)
- [Структура рішення](docs/architecture/solution-structure.md)
- [Межі модулів](docs/architecture/module-boundaries.md)
- [Модель безпеки](docs/architecture/security.md)
- [Стратегія тенантів](docs/architecture/tenant-strategy.md)
- [Стратегія тестування](docs/architecture/testing-strategy.md)

## Відкрите ядро

`src/**` (кожен модуль, `BuildingBlocks`, хост `Web`) — це ядро: **Apache 2.0, відкрите назавжди** —
[стаття II.5](docs/product/product-constitution.md) Конституції закріплює це безповоротно, і ядро
збирається, мігрує й працює самостійно без жодного комерційного коду. `pro/**`, коли буде
заповнене, міститиме окремо ліцензований комерційний код під власним `pro/LICENSE` — межа
проходить за каталогом, ніколи не за прапорцем функції, і ядро ніколи на нього не посилається.
Повна структурна й ліцензійна модель — у
[Open-Core Boundary Blueprint](docs/architecture/domain/open-core-boundary-blueprint.md).

## Правила роботи

- Перед змінами прочитайте [AGENTS.md](AGENTS.md) і дотримуйтеся його — це канонічні правила
  (порядок архітектурних рішень, межі модулів, тестування, робота з GitHub). Сесії Claude Code
  також читають [CLAUDE.md](CLAUDE.md), що додає настанови щодо субагентів, скілів і памʼяті сесії.
- Власний цикл задач, PR і розгортання команда веде через CLI `flowos` (інструмент демона
  `flowos-ops`) — див. AGENTS.md → *Tooling, Build & Deploy*. Зовнішньому учасникові він не
  потрібен: fork, гілка, `git commit -s`, PR за шаблоном ([CONTRIBUTING.uk.md](CONTRIBUTING.uk.md)).
- Тримайте межі модулів явними, а тенантність — увімкненою за замовчуванням.
- Віддавайте перевагу взаємодії модулів через події, а не прямій звʼязаності.

## Локальні бар'єри якості

Локальна точка входу за етапами (`./dev.ps1 <етап>`; PowerShell — встановіть `pwsh`, якщо треба):

- `fast` — лише restore + build (**без тестів**).
- `build` — явний етап збірки.
- `test` — збірка + набори тестів, без покриття.
- `coverage` — тести + звіт Coverlet XML/HTML.
- `ci` — локальне дзеркало workflow `ci`: lint, аудит NuGet, сувора збірка, тести з покриттям, перевірка
  пробілів форматування, сканування секретів, перевірка release publish.
- `integration` — збірка + усі набори, зокрема ті, що потребують контейнера (`RequiresContainer`),
  з покриттям; потрібен Podman/Docker.
- `e2e` — браузерні тести `RequiresE2E` проти стеку контейнерів.
- `setup` — налаштовує `core.hooksPath` на `.githooks`.

`./dev.ps1` приймає й інші етапи (`guards`, `lint`, `format`, `security`, `local`, `demo`, …);
`ValidateSet` на початку [`dev.ps1`](dev.ps1) перелічує всі.

**Бар'єри за замовчуванням не блокують.** Pre-commit запускає лише швидкі перевірки без збірки
(сканування секретів, форматування індексованих файлів, плюс попереджувальні перевірки канону й
дрейфу діаграм); pre-push локальний CI повністю пропускає. Справжній бар'єр збірки й тестів —
після push, у `ci`. Розгортанням керує демон/CLI: workflow `image` лише збирає і публікує образ
контейнера, а що потрапить на стенд, вирішує демон (див.
`docs/adr/0008-cloud-hosting-and-cloudflare-edge.md`).
Синхронні локальні бар'єри вмикаються через `FLOWOS_HOOK_BUILD=1` (pre-commit запускає `fast`) або
`FLOWOS_HOOK_CI=1` (pre-push запускає `ci`).

## Ліцензія

Ліцензовано за Apache License, Version 2.0. Див. [LICENSE](LICENSE) — чинний лише англійський текст
ліцензії.

Назви «FlowOS» і «Довіра» та логотип FlowOS не ліцензовано за Apache-2.0: форк бере власну назву.
Що можна без запиту — у [TRADEMARKS.uk.md](TRADEMARKS.uk.md).
