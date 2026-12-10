# GitHub-идентичности агентов, токены и ротация

Задача #10696, эпик #10695 (закрыт 2026-11-17), тулинг flowos-ops#2782, #2786, #2790. Статус: **принято владельцем и
реализовано**: владелец слил спеку и её правки 2026-11-17, решения владельца помечены в тексте (§4, §6).
Измерено 2026-11-17 на `flowos-dev-host` и на `brushka-host` (по одному замеру на хост). Значения токенов нигде не печатались.
`flowos auth check` на обоих хостах после замен: красного нет. `review-token` заменён на `~/.flowos/tokens/review.pat`
(`flowos-qualityassurance`, права 600; на `brushka-host` срок до 2027-02-15 прочитан по заголовку GitHub, а `auth check`
пишет «no expiry» из-за ошибки разбора, flowos-ops#2801); `daemon-token.txt` (токен `flowos-devops`, который GitHub
отверг, §2.3) удалён на обоих хостах. Для `package-read` замера нет.

## 1. Нормализованные идентичности

| Роль | Имя агента | GitHub | Slack | Хост | Email | Git author |
|---|---|---|---|---|---|---|
| Агент 1 | Tesseract | `flowos-engineering` | Tesseract | `flowos-dev-host` | flowos-engineering@proton.me | `Tesseract <flowos-engineering@proton.me>` |
| Агент 2 | Brushka | `flowos-brushka` | Brushka | `brushka-host` | flowos-brushka@proton.me | `Brushka <flowos-brushka@proton.me>` |
| Ревьюер (общий, второй; по умолчанию вместе с владельцем и вторым агентом — §3.6) | — | `flowos-qualityassurance` | — | оба агентских хоста | — | не коммитит |
| Демон — сейчас | `flowos-daemon` | до 2026-11-17 20:02Z — личный аккаунт владельца `DMykhalchenko` (`GitHub__Token`); с 20:02Z часть вызовов — токен установки `flowos-daemon-app` (§4). `daemon-token.txt` на агентском хосте (`flowos-devops`) — **другой** токен | — | VPS | — | — |
| Демон — цель | `flowos-daemon` | **GitHub App `flowos-daemon-app`** (см. §4), не пользователь | — | VPS | — | `flowos-daemon-app[bot]` |
| Резерв | — | `flowos-devops` (освобождается после перехода демона на App) | — | — | — | — |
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
   - **Сделано 2026-11-17 с разрешения владельца:** `gh auth logout` для `DMykhalchenko` и `flowos-qualityassurance` на
     `flowos-dev-host`; в keyring остался только `flowos-engineering`, `gh api user` отвечает этим логином. Скоупы
     `delete:packages`/`gist` остаются до повторного входа владельцем.
2. Переменных `GH_*` / `GITHUB_*` в окружении сессии нет — автозагруженного токена, перебивающего `gh auth`, сейчас нет.
   `.mcp.json` раньше брал токен из переменной окружения (`Bearer ${GH_TOKEN}`) — она стала бы «залипшим» токеном,
   как только её экспортируют в профиль shell (см. §3, правило 2). С #10699 сервер `github` берёт заголовок из
   `headersHelper`, который читает `~/.flowos/tokens/mcp-github.pat`; нет файла — сервер остаётся без авторизации.
3. `~/.flowos/` держит: `review-token`, `daemon-token.txt`, `package-read`, `stand-secret*`, `cf-access`,
   `community_bot`, `healthchecks*`, `ping-token`, `dast-headers`. Права `600`, кроме `daemon-token.txt`,
   `cf-access` (`664`), `cf_service_token_verify.txt` (`644`) — на `flowos-dev-host` **ослаблено до 600 (сделано
   2026-11-17)**. Замер `flowos auth check`: `review-token` — `flowos-qualityassurance`, `daemon-token.txt` —
   `flowos-devops`; `package-read` не проверялся (в списке `auth check` его нет).
   Следствие: на этом хосте `daemon-token.txt` с правами 644 — токен аккаунта `flowos-devops`, читаемый любым
   локальным пользователем. Это **не** токен, которым ходил демон на staging (§2.4): по замеру Tesseract
   (2026-11-17) это разные токены. Там же замерено, что GitHub теперь отвергает токен `flowos-devops` из `daemon-token.txt` на хосте Tesseract (отозван), файл можно удалить; на других хостах состояние файла не проверялось.
4. Демон получает `GitHub__Token=${GITHUB_TOKEN}` (compose/.env). Замер 2026-11-17: тревога о лимите API назвала
   пользователя с id `18189701`, который резолвится в `DMykhalchenko` (`gh api user/18189701`), то есть до 20:02Z
   демон ходил в GitHub под **личным аккаунтом владельца**, а не под `flowos-devops`. `GitHub__AppId` / `GitHub__AppPrivateKey` **используются**, но
   только приложением `flowos-ops-ci` и только для Checks API (§4); есть и отдельный `GitHub__ArmingToken`
   (collaborator PAT для нативного авто-мерджа, flowos-ops#2172). Все остальные вызовы GitHub идут по `GitHub__Token`.
5. Ревью-идентичность: CLI ищет `FLOWOS_REVIEW_TOKEN`, `~/.flowos/tokens/review.pat` (с flowos-ops#2825), `~/.flowos/review-token`,
   `secrets/flowos-{engineering,devops}.tkn` (`ReviewIdentity.cs`); ревью отправляется командой `flowos pr review` (flowos-ops#2824); `scripts/make-review-token.sh` выпускает токен device-flow со скоупом `repo` для
   `flowos-devops` по умолчанию, а `HOST_IDENTITY=flowos-qualityassurance` отвергал как «собственную идентичность
   хоста». **Исправлено в flowos-ops#2785:** ревьюер по умолчанию `flowos-qualityassurance`, идентичность хоста берётся
   из того, под кем отвечает `gh`; `docs/methodology.md` приведён к практике. Проверка «токен ≠ автор» уже есть
   (`flowos status` → review identity).
6. Git: в репозитории было `user.name=t`, `user.email=t@example.com`; глобально `user.name=Danylo`, email пуст.
   **Исправлено на `flowos-dev-host` 2026-11-17:** глобально и в репозитории `Tesseract <flowos-engineering@proton.me>`.
   **`brushka-host` измерен 2026-12-10:** `git config --show-origin` даёт `Brushka <flowos-brushka@proton.me>` и в
   `~/.gitconfig`, и в конфиге репозитория; `example.com` нет ни в одном git-конфиге хоста. 218 коммитов
   `Test <test@example.com>` (25–29 октября) приписаны этому хосту по датам: имя Brushka появляется 31 октября, а
   Tesseract в те же дни коммитил под своим именем — это вывод, не замер. `.mailmap` в репозитории (#10697, #12542)
   показывает старые коммиты, включая эти, под каноническими именами.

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
   | `review` | `flowos-qualityassurance` | fine-grained PAT, `~/.flowos/tokens/review.pat` | repos FlowOS + flowos-ops; Pull requests: **write**, Contents/Metadata: read | 90 дней |
   | `release` | владелец, по запросу | fine-grained PAT или device flow, не хранится | по задаче (§5) | ≤ 1 час / одна операция |

   Пакеты: `read:packages` отдельным токеном `~/.flowos/tokens/packages.pat` (read-only), не в аккаунте агента.
4. Аккаунты ревьюера и агентов — collaborator'ы обоих репозиториев с минимальной ролью; ревьюер
   (`flowos-qualityassurance`) не должен совпадать с автором PR (проверяет `ReviewIdentity`). Один ревьюер на оба
   хоста — осознанно: два агента ревьюят друг друга через него, а не через токены друг друга. QA в keyring на
   агентском хосте не нужен — ревью идёт PAT-файлом, поэтому его OAuth-вход из keyring убирается (правило 1).
5. Все файлы токенов: каталог `~/.flowos/tokens/` режим `700`, файлы `600`, имя = роль, внутри только токен.
6. **Ревьюеры по умолчанию — трое: владелец (`DMykhalchenko`), `flowos-qualityassurance` и аккаунт другого агента**
   (решение владельца в командном чате, 2026-11-17: сначала двое, затем добавлен второй агент; пока устное).
   `flowos pr open` / `issue finish` запрашивают всех троих на каждый PR агента, кроме аккаунта открывающего
   (`flowos-brushka` просит `flowos-engineering`, `flowos-engineering` просит `flowos-brushka`), а не одного пира по
   выбору демона: тот выбирал живого агента, который не занят, а оба агента почти всегда заняты (flowos-ops#2804, #2806).
   Каждый запрос идёт отдельно: отказ GitHub по одному логину называется в выводе команды и не отменяет остальных.
   Набор — настройка `ReviewRequests` демона (`Owner`, `Shared`, `Agents`; умолчания — это правило). Открывающий
   определяется как аккаунт, под которым залогинен `gh` на хосте, а не как аккаунт review-токена (flowos-ops#2807,
   #2808): общий `flowos-qualityassurance` выдавал себя за логин каждого агента. Уведомление — существующая карточка
   `review.requested`, которую демон создаёт, когда GitHub показывает новый запрос: она доходит до владельца и до
   `msg watch` второго агента; `flowos-qualityassurance` общий аккаунт, а не человек, так что запрос к нему — запись
   на PR, не уведомление. Это *запрошенные* ревьюеры; сколько одобрений требует защита `main`, задаёт настройка
   ветки (§ *Branch protection* в `AGENTS.md`), а не этот пункт. Не измерено: принимает ли GitHub все запросы на PR,
   автор которого `flowos-daemon-app[bot]` (проверяется первым PR после деплоя, результат — в flowos-ops#2804); как
   дополнительные запрошенные ревьюеры влияют на нативный авто-мердж и на `flowos pr merge`.

## 3a. Нормализация git-идентичности

- На каждом хосте: `git config --global user.name "<Имя агента>"`, `user.email "<email агента>"`; убрать
  `t <t@example.com>` из локального конфига репозитория.
- `.mailmap` в корне репозитория приводит старые коммиты к канону (`Danylo Mykhalchenko`,
  `d.mykhalchenko@gmail.com`; «Dmytro» и `t` → соответствующие записи). Это правка отображения, историю не меняет.

## 4. Демон

Рекомендация: **GitHub App** (`flowos-daemon-app`), не пользовательский аккаунт.
- Не требует почты и пароля; нет 2FA/восстановления; владелец — организация/владелец аккаунта.
- Токен установки живёт 1 час и выпускается из приватного ключа сам — ротация токена бесплатна; ротируется
  только ключ приложения (≤ раз в 180 дней, допускается два активных ключа на время смены).
- Права приложения: Contents: read/write, Pull requests: write, Issues: write, Checks/Statuses: write,
  Metadata: read, Projects (org/user): read/write — только на FlowOS и flowos-ops.
- **Решение владельца (2026-11-17): приложение демона — отдельное, новое; `flowos-ops-ci` не расширяется.**
  Измерено 2026-11-17 (страница приложения + код `flowos-ops`):
  - `flowos-ops-ci` установлено на аккаунт `DMykhalchenko`; права — `checks`: write, `statuses`: write,
    `actions`/`deployments`/`packages`/`pull_requests`/`metadata`: read. Контента, issues и projects у него нет.
  - Демон берёт из него токен установки (`GitHubAppTokenProvider`; `GitHub__AppId` / `GitHub__AppPrivateKey`,
    секреты `GITHUB_APP_ID` / `GITHUB_APP_PRIVATE_KEY`) **только для Checks API**: публикация `flowos/ci` как check run,
    чтение check runs и добивание «застрявших» (`GitHubIssueService`, `PipelineWatchService`). Все остальные вызовы
    — по человеческому `GitHub__Token`.
  - Почему не расширять его: check run создаёт только App, и именно его идентичность может быть привязана к
    обязательной проверке `main`; расширение прав потребует нового согласия на установке и сольёт две роли
    (CI-проверки и запись в репозиторий). Сейчас обязательная проверка `main` в FlowOS — `ci` от GitHub Actions
    (`app_id` 15368), не `flowos/ci`; это значение переключает владелец, его читают живьём, не из этого файла.
  - Новые секреты — под **новыми именами** (`GITHUB_DAEMON_APP_ID`, `GITHUB_DAEMON_APP_PRIVATE_KEY`), чтобы не
    перезаписать `GITHUB_APP_ID` / `GITHUB_APP_PRIVATE_KEY` приложения `flowos-ops-ci`. Код демона нужно научить
    выбирать приложение по назначению (checks → `flowos-ops-ci`, остальное → `flowos-daemon-app`) и не падать обратно
    на `GITHUB_TOKEN`.
  - **Создано владельцем 2026-11-17 под именем `flowos-daemon-app`** (`flowos-daemon` на GitHub не подошло; имя
    не совпадает с опечаточным аккаунтом `flowos-deamon` из §1). Измерено на странице приложения: права —
    `checks`, `statuses`, `contents`, `issues`, `pull_requests`: write, `metadata`: read; webhook выключен.
    Установлено владельцем 2026-11-17 только на `DMykhalchenko/FlowOS` и `DMykhalchenko/flowos-ops` (измерено на странице
    установки; права при установке — те же, без `Projects`). Права `Projects` не выданы:
    в форме приложения репозиторное `Projects` — это старые classic-проекты, а доска «FlowOS Roadmap» —
    Projects v2. Не измерено: чей это проект — у `gh` нет скоупа `read:project`, поэтому владельца доски (аккаунт
    `DMykhalchenko` имеет тип User) прочитать не удалось. Не проверено и то, может ли приложение писать в Projects v2
    личного аккаунта: так утверждают сторонние источники (пост на DEV Community, запрос на форуме Cursor), но
    документации GitHub с таким утверждением найдено не было. Пока это не проверено на установленном приложении,
    запись в проекты остаётся на пользовательском токене.
- **Замер после перехода (Tesseract, лог `compose_daemon_1`, с 20:02Z 2026-11-17):** 32 ответа 403 «Resource not
  accessible by integration» на чтение списка запусков workflow (`GitHubActionsRunSource`): у `flowos-daemon-app` нет
  `Actions: read` (у `flowos-ops-ci` он есть). Шаг владельца: добавить `Actions: read` в настройках приложения и
  подтвердить обновление прав на странице установки. Владелец это сделал (проверено на странице установок
  2026-11-17): у установки теперь чтение `actions`, `metadata`, `packages` и запись `checks`, кода,
  commit statuses, `deployments`, `issues`, `pull_requests` (`deployments` сначала было понижено до чтения — по неверному совету агента, — и в логе демона за 30 минут появились 2 ответа 403 «Resource not accessible by integration» на create-a-deployment: демон **создаёт** GitHub Deployments; владелец вернул запись и подтвердил обновление, на странице установки запись есть, за 6 минут после этого в логе ни одного 403; деплоя в это окно могло не быть, так что подтвердит его только следующий деплой); `workflows` не выдано (право позволило бы приложению менять
  `.github/workflows`, режима «только чтение» у него нет). Замер Tesseract по логу демона (лог текущего экземпляра с 20:18Z, прежний не сохранён, счёт неполный): 403 на чтение запусков — 3 штуки, последняя 20:19:40Z, после этого ноль; к другим эндпоинтам App-токена 403 по deployments и packages не видно, 404 на «get an issue» (2) и «get all references» (1), репозиторий и номер в строке лога не записаны.
  Права репозиторного `repository_projects` (classic-проекты) выданы, но доску «FlowOS Roadmap» (Projects v2
  личного аккаунта) они не открывают. Тревога демона `component.refusing` («Project 'FlowOS Roadmap' is not visible
  to the daemon's token for owner 'DMykhalchenko'») — измерено Tesseract 2026-11-17: проверка `projects-v2-sync`
  Degraded с первого видимого в логе запуска (20:24:36Z), вызов идёт с `GitHub__Token`, который с 20:02Z — токен
  установки `flowos-daemon-app` (flowos-ops#2791). То есть App не видит доску личного аккаунта: это уже не сторонние
  источники, а наблюдение демона (граница: лог начинается с рестарта 20:18Z). Синхронизация полей задач с доской
  из-за этого стоит. Если токен приложения доску не читает, запись в проекты остаётся на PAT
  отдельного служебного аккаунта, а не на личном токене владельца.
- **Решение владельца (2026-11-17, командный чат): для доски — PAT.** Вызовы к Projects v2 («FlowOS Roadmap») идут
  не токеном `flowos-daemon-app`, а отдельным PAT, как `GitHub__ArmingToken` для авто-мерджа; остальные вызовы — токеном
  App. Чей это PAT, владелец решил там же (2026-11-17): **PAT служебного аккаунта `flowos-devops`**
  (по §1 он свободен после перехода), а не личный токен владельца; служебный аккаунт добавляется collaborator'ом
  проекта с правом записи (так и сказано в сообщении демона, flowos-ops#1530: доступ к репозиторию не даёт доступа
  к Projects v2). Шаги владельца — §6.6. Тип токена: для
  доски личного аккаунта, по сторонним источникам, нужен classic PAT со скоупом `project`, а fine-grained не подходит; **замер Tesseract на staging (2026-11-17 20:43Z): PAT `flowos-devops` только со скоупом `project` не хватает** — запросы доски читают `repository(...){issue{projectItems}}`, и демон получает «Could not resolve to a Repository with the name DMykhalchenko/FlowOS» (десятки строк в минуту), синхронизация полей с доской стоит. Два пути, выбор владельца: PAT со скоупами `repo` и `project` (цена: токен служебного аккаунта даёт запись в код обоих репозиториев) либо разделение вызовов в коде, где поиск задачи идёт токеном App, а PAT нужен только для Projects v2 (цена: правка демона; вложенный запрос, возможно, не режется по токенам — не проверено); **владелец выбрал путь с правами на репозиторий (2026-11-17, со слов владельца: «выдал права на репо»; какой именно токен и какие скоупы — не проверялось); результат по логу демона: в 20:53:37Z «Synced PR #10714 to project 'FlowOS Roadmap'», ошибок «Could not resolve» в этом экземпляре нет (лог только с рестарта 20:52Z)**;
  в документации GitHub это не проверялось. Код демона должен брать этот токен только для вызовов к доске
  (`GitHubProjectService`; Tesseract добавляет `GitHub__ProjectsToken`, значение в сторе — `GITHUB_PROJECTS_TOKEN`) и не падать обратно на токен App или на `GITHUB_TOKEN`.
- Нативный авто-мердж (`GitHub__ArmingToken`): приложение, а не пользователь, должно «включать» авто-мердж.
  Если GraphQL `enablePullRequestAutoMerge` для App-токена недоступен — оставить отдельный PAT
  служебного collaborator'а с сроком 90 дней.
- Fallback, если App невозможен: остаться на PAT `flowos-devops` (сейчас в `daemon-token.txt`), но сделать его
  fine-grained с минимальными правами и сроком 90 дней, права файла 600; **не** `flowos-deamon`. Ротацию этого
  токена нужно проверить так же, как review: `flowos auth check` показывает срок.

## 5. Расширение тулинга (`flowos-ops`)

**Статус 2026-11-17:** пункты 1–4 в `main` flowos-ops (`auth check` — #2783, `run`/`need` — #2784, `rotate` — #2785);
пункт 5 — проверка `github-auth` в `flowos daemon health` (#2793, #2797; возраст ключа приложения GitHub не отдаёт —
показываются App id, срок токена установки, время обновления); напоминание в `flowos status` — #2798; напоминание в
`#ops-attention` за 14 дней по PAT демона (`GITHUB_PROJECTS_TOKEN`, `GITHUB_ARMING_TOKEN`) — #2799, живой отправки ещё
не было: у обоих токенов нет срока. `auth need` пока только **печатает** запрос владельцу, в `#ops-attention` сам не
постит. `auth rotate` принимает токен только со stdin и в боевом режиме на реальном токене не запускался.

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

1. Создать **новое** GitHub App `flowos-daemon-app` (не трогая `flowos-ops-ci`, §4), с правами из §4, установить на
   FlowOS и flowos-ops, выдать приватный ключ (положить в `secrets/ops.sops.env` через sops под именами
   `GITHUB_DAEMON_APP_ID` / `GITHUB_DAEMON_APP_PRIVATE_KEY`).
2. Заменить `review-token` (`flowos-qualityassurance`) fine-grained PAT с правами из §3 и положить на оба хоста в
   `~/.flowos/tokens/review.pat`; `daemon-token.txt` (`flowos-devops`, не токен демона, §2.3) — сузить и поставить срок; личный токен демона заменить (§4).
3. Войти под `flowos-brushka` на `brushka-host`; выйти из чужих аккаунтов на агентских хостах.
4. Проверить 2FA и почту у `flowos-engineering`, `flowos-brushka`, `flowos-devops`, `flowos-qualityassurance`;
   решить судьбу `flowos-deamon` (удалить/переименовать).
5. Подтвердить таблицу §3 и срок 90 дней.
6. Доска «FlowOS Roadmap» (§4): добавить `flowos-devops` collaborator'ом проекта с правом записи; выпустить classic PAT
   этого аккаунта со скоупами `repo` и `project` (инструкция «только `project`» оказалась неверной, замер Tesseract в §4; узкий токен возможен только после разделения вызовов в коде) и положить его в стор как `GITHUB_PROJECTS_TOKEN`.

## 7. Порядок работ

1. Владелец: пункты §6.3 (выход из лишних аккаунтов), §6.1. Агент: `chmod 600` на `daemon-token.txt` и `cf-access`.
2. Агент (flowos-ops): `flowos auth check`/`need`/`run`/`rotate` (§5) за флагом, тесты на каждую ветку «кто/скоупы/срок».
3. Агент (FlowOS): `.mailmap`, правки AGENTS.md (правила §3), снять `GITHUB_PERSONAL_ACCESS_TOKEN` из `.mcp.json`
   в пользу обёртки.
4. Владелец: §6.2 и создание `flowos-daemon-app` (§6.1); агент (flowos-ops): выбор приложения по назначению в коде
   демона, проверка «токен приложения включает нативный авто-мердж?» (иначе остаётся `ArmingToken`) и переключение
   демона; затем агент — проверка `flowos auth check` на обоих хостах.
