# GitHub-идентичности агентов, токены и ротация

Задача #10696, эпик #10695, тулинг flowos-ops#2782. Статус: **на утверждении у владельца.** Измерено 2026-11-17 на `flowos-dev-host` (одна машина).
Значения токенов нигде не печатались; проверка «кто этот токен» через API по файлам `~/.flowos/*` **не выполнена**
(запрос отклонён) — помечено ниже как «не измерено».

## 1. Нормализованные идентичности

| Роль | Имя агента | GitHub | Slack | Хост | Email | Git author |
|---|---|---|---|---|---|---|
| Агент 1 | Tesseract | `flowos-engineering` | Tesseract | `flowos-dev-host` | flowos-engineering@proton.me | `Tesseract <flowos-engineering@proton.me>` |
| Агент 2 | Brushka | `flowos-brushka` | Brushka | `brushka-host` | flowos-brushka@proton.me | `Brushka <flowos-brushka@proton.me>` |
| Ревьюер (общий, второй) | — | `flowos-devops` | — | любой | — | не коммитит |
| Резерв | — | `flowos-qualityassurance` | — | — | — | — |
| Демон | `flowos-daemon` | **GitHub App** (см. §4), не пользователь | — | VPS | — | `flowos-daemon[bot]` |
| Владелец | Danylo | `DMykhalchenko` | Danylo | — | d.mykhalchenko@gmail.com | `Danylo Mykhalchenko <d.mykhalchenko@gmail.com>` |

Имя сессии `flowos msg` / `plan next --agent` = колонка «Имя агента» (регистр как в таблице).
Аккаунт `flowos-deamon` (опечатка, нет доступа к почте) выводится из обращения: у него нельзя восстановить пароль,
сменить 2FA и ротировать токены, поэтому он не подходит как держатель секрета.

## 2. Что найдено на `flowos-dev-host`

1. `gh` keyring содержит **три** аккаунта: `flowos-engineering` (активный; скоупы `repo, workflow, read:org, gist,
   read:packages, delete:packages`), `DMykhalchenko` (личный аккаунт владельца, `repo, workflow`) и
   `flowos-qualityassurance`. Токены `gho_` (OAuth device flow), живут без срока.
   - Личный токен владельца на агентской машине — **лишний**: любой агент может им авторить/мерджить как владелец.
   - `delete:packages` и `gist` агенту не нужны.
2. Переменных `GH_*` / `GITHUB_*` в окружении сессии нет — автозагруженного токена, перебивающего `gh auth`, сейчас нет.
   Но `.mcp.json` использует `${GITHUB_PERSONAL_ACCESS_TOKEN}`: он станет «залипшим» токеном, как только его
   экспортируют в профиль shell (см. §3, правило 2).
3. `~/.flowos/` держит: `review-token`, `daemon-token.txt`, `package-read`, `stand-secret*`, `cf-access`,
   `community_bot`, `healthchecks*`, `ping-token`, `dast-headers`. Права `600`, кроме `daemon-token.txt`,
   `cf-access` (`664`), `cf_service_token_verify.txt` (`644`) — **ослабить до 600**. Чьим логином аутентифицируются
   `review-token`, `daemon-token.txt`, `package-read` — не измерено.
4. Демон получает `GitHub__Token=${GITHUB_TOKEN}` (compose/.env; документация говорит «from `gh auth token`», т.е.
   OAuth-токен какого-то человеческого аккаунта). Есть неиспользованные `GitHub__AppId` / `GitHub__AppPrivateKey`
   и отдельный `GitHub__ArmingToken` (collaborator PAT для нативного авто-мерджа, flowos-ops#2172).
5. Ревью-идентичность: CLI ищет `~/.flowos/review-token`, `secrets/flowos-{engineering,devops}.tkn`
   (`ReviewIdentity.cs`); `scripts/make-review-token.sh` выпускает токен device-flow со скоупом `repo` для
   `flowos-devops`. Проверка «токен ≠ автор» уже есть (`flowos status` → review identity).
6. Git: в репозитории `user.name=t`, `user.email=t@example.com`; глобально `user.name=Danylo`, email пуст. Коммиты
   агентов не атрибутируются ни агенту, ни владельцу.

## 3. Правила

1. **Один агент — одна своя GitHub-учётка в `gh` keyring на своём хосте.** Никаких чужих и личных аккаунтов
   владельца на агентских хостах (`gh auth logout -u DMykhalchenko`, `-u flowos-qualityassurance` на
   `flowos-dev-host`).
2. **`GH_TOKEN`/`GITHUB_TOKEN`/`GITHUB_PERSONAL_ACCESS_TOKEN` не экспортируются в профиль и в окружение сессии.**
   Переменная перебивает `gh auth`, и смена идентичности (релиз, ревью) молча не срабатывает. Токен подаётся
   только префиксом одной команды или через `flowos auth run <роль> -- <команда>` (§5). MCP GitHub — опционален и
   читает токен из файла через обёртку, а не из окружения.
3. **Три роли токенов, по одному набору на хост:**

   | Роль | Кто | Тип | Права | Срок |
   |---|---|---|---|---|
   | `author` | аккаунт агента | `gh` keyring (OAuth) | `repo`, `workflow`, `read:org` | пока не отозван; пересмотр раз в 90 дней |
   | `review` | `flowos-devops` | fine-grained PAT, `~/.flowos/tokens/review.pat` | repos FlowOS + flowos-ops; Pull requests: **write**, Contents/Metadata: read | 90 дней |
   | `release` | владелец, по запросу | fine-grained PAT или device flow, не хранится | по задаче (§5) | ≤ 1 час / одна операция |

   Пакеты: `read:packages` отдельным токеном `~/.flowos/tokens/packages.pat` (read-only), не в аккаунте агента.
4. Аккаунты `flowos-devops` и агентов — collaborator'ы обоих репозиториев с минимальной ролью; `flowos-devops`
   не должен совпадать с автором PR (проверяет `ReviewIdentity`).
5. Все файлы токенов: каталог `~/.flowos/tokens/` режим `700`, файлы `600`, имя = роль, внутри только токен.

## 3a. Нормализация git-идентичности

- На каждом хосте: `git config --global user.name "<Имя агента>"`, `user.email "<email агента>"`; убрать
  `t <t@example.com>` из локального конфига репозитория.
- `.mailmap` в корне репозитория приводит старые коммиты к канону (`Danylo Mykhalchenko`,
  `d.mykhalchenko@gmail.com`; «Dmytro» и `t` → соответствующие записи). Это правка отображения, историю не меняет.

## 4. Демон

Рекомендация: **GitHub App** (`flowos-daemon`), не пользовательский аккаунт.
- Не требует почты и пароля; нет 2FA/восстановления; владелец — организация/владелец аккаунта.
- Токен установки живёт 1 час и выпускается из приватного ключа сам — ротация токена бесплатна; ротируется
  только ключ приложения (≤ раз в 180 дней, допускается два активных ключа на время смены).
- Права приложения: Contents: read/write, Pull requests: write, Issues: write, Checks/Statuses: write,
  Metadata: read, Projects (org/user): read/write — только на FlowOS и flowos-ops.
- Код уже принимает `GitHub__AppId` / `GitHub__AppPrivateKey` (compose); нужно проверить, что путь выпуска
  installation-токена реально задействован и не падает обратно на `GITHUB_TOKEN`.
- Нативный авто-мердж (`GitHub__ArmingToken`): приложение, а не пользователь, должно «включать» авто-мердж.
  Если GraphQL `enablePullRequestAutoMerge` для App-токена недоступен — оставить отдельный PAT
  служебного collaborator'а с сроком 90 дней.
- Fallback, если App невозможен: fine-grained PAT аккаунта `flowos-devops`/`flowos-qualityassurance` с почтой,
  которой владелец управляет; **не** `flowos-deamon`.

## 5. Расширение тулинга (`flowos-ops`, отдельная задача)

1. `flowos auth check` — для каждой роли: файл/keyring найден, **кто** аутентифицируется (GET /user), скоупы
   (`X-OAuth-Scopes`) против таблицы §3, дней до истечения (`github-authentication-token-expiration`),
   режим файла, наличие `GH_TOKEN`/`GITHUB_TOKEN` в окружении (предупреждение «перебивает gh auth»), лишние
   аккаунты в keyring. Выход ≠ 0 при красном.
2. `flowos auth need <операция>` — по операции (`release`, `package-publish`, `repo-admin`, `project-write`)
   вычисляет недостающие права и **формирует запрос владельцу**: сообщение в `#ops-attention` с точным набором
   скоупов, ссылкой на создание fine-grained PAT с предзаполненными правами и командой, куда сохранить результат
   (`flowos auth store <роль>`). Сам токен агент не вводит и не получает в чат; вставляет владелец локально.
3. `flowos auth run <роль> -- <cmd>` — запускает команду с токеном роли только на время команды
   (`env -u GH_TOKEN … GH_TOKEN=$(cat …)`), логирует роль и операцию.
4. `flowos auth rotate <роль>` — проверка → запрос нового токена владельцу → запись `600` → повторная проверка
   «кто» → удаление старого. Напоминание в `flowos status` и в `#ops-attention` за 14 дней до срока.
5. Демон: проверка `/app` (App id, срок ключа) в `flowos daemon health`.

## 6. Что может сделать только владелец

Агент не вводит пароли, не создаёт аккаунты/токены/ключи и не меняет настройки доступа — это шаги владельца:

1. Создать GitHub App `flowos-daemon`, установить на FlowOS и flowos-ops, выдать приватный ключ (положить в
   `secrets/ops.sops.env` через sops).
2. Выпустить fine-grained PAT для `flowos-devops` (review) и положить на оба хоста в `~/.flowos/tokens/review.pat`.
3. Войти под `flowos-brushka` на `brushka-host`; выйти из чужих аккаунтов на агентских хостах.
4. Проверить 2FA и почту у `flowos-engineering`, `flowos-brushka`, `flowos-devops`, `flowos-qualityassurance`;
   решить судьбу `flowos-deamon` (удалить/переименовать).
5. Подтвердить таблицу §3 и срок 90 дней.

## 7. Порядок работ

1. Владелец: пункты §6.3 (выход из лишних аккаунтов), §6.1.
2. Агент (flowos-ops): `flowos auth check`/`need`/`run`/`rotate` (§5) за флагом, тесты на каждую ветку «кто/скоупы/срок».
3. Агент (FlowOS): `.mailmap`, правки AGENTS.md (правила §3), снять `GITHUB_PERSONAL_ACCESS_TOKEN` из `.mcp.json`
   в пользу обёртки.
4. Владелец: §6.2 и переключение демона на App; агент — проверка `flowos auth check` на обоих хостах.
