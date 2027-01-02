# CI/CD: инвентаризация и дизайн реструктуризации (FlowOS + flowos-ops)

Trace ID: TRC-PROC-CI-RESTRUCTURE-001 · статус: **черновик на решение владельца** · 2026-11-25 · Brushka

Цель: снизить нагрузку на машины агентов и число сборок. Для этого PR должен мерджиться только после
своего CI, а e2e, nightly и DAST должны встать в процесс, а не висеть сбоку.

Окно замеров: `ci` FlowOS 2026-11-19 14:36Z → 2026-11-25 12:11Z, 1000 запусков (это лимит выборки),
плюс 400 смердженных PR (тоже лимит `gh`). Числа ниже относятся к этому окну, а не к «всегда».

## 1. Что есть сейчас

| Где | Что | Триггер | Раннер | Длительность |
|---|---|---|---|---|
| FlowOS `ci.yml` | `./dev.ps1 ci -ChangeScope none\|light\|full`: lint, build strict, 25 832 теста, format, gitleaks, Release publish | `pull_request`, `push: main`, dispatch | Ubicloud std-4 | PR ≈11,5 мин, main ≈16 мин |
| FlowOS `dco.yml` | sign-off | `pull_request` | std-2 | <1 мин |
| FlowOS `nightly.yml` | все сьюты + coverage → бейдж (ops#3067) | cron 01:30 | std-4 | ≈30–35 мин |
| FlowOS `e2e.yml` | build Release → Playwright (только chromium) → compose stack → E2E | cron вс 03:30 | std-4 | ни одного зелёного (2 fail, 3 cancel) |
| FlowOS `dast.yml` | ZAP baseline против compose stack | cron вс 05:30 | std-4 | ≈5 мин |
| FlowOS `history-secrets.yml` | gitleaks по истории | cron | std-4 | ≈2 мин |
| ops `ci.yml` | `dotnet run … ci` | PR, push main | std-4 | ≈2,7 мин |
| ops `cli-publish.yml` | публикация CLI | каждый push в main (181 за неделю) | ubuntu-latest | ≈1,7 мин |
| ops `stand-config-publish.yml` | образ stand-config | push main по paths | ubuntu-latest | <1 мин |
| daemon `PipelineWatchService` / `MainHealthGuard` | fleet-прогон `flowos/ci` на PR-heads и на main | опрос 60 с | build-nodes | на main сейчас `abandoned` через 10 с (узлов нет) |
| daemon `MainBranchDeployService` | staging deploy: **сборка образа из исходников** на cd-node | merge в main | flowos-ops-cd | ≈7 мин, OOM (ops#3070) |
| daemon E2E/DAST schedulers | probe staging, DAST после deploy | таймеры, DAST off по умолчанию | — | — |
| локально у агента | `pair-mode.md` → *Minimum before a push*: strict build затронутого, unit модуля, Architecture, иногда strict **solution** build и весь Component suite | вручную перед push | машина агента | минуты–десятки минут |

Обязательный контекст на `main` в обоих репо — `ci` (GitHub Actions), `enforcement_level: non_admins`.
Native auto-merge взводится при открытии PR (`GitHubIssueService`, владелец 2026-09-06). `strict: true`
включён 2026-11-21.

## 2. Что измерено

1. **PR мерджится до своего CI.** Из 400 смердженных PR у 281 зелёный `ci` на head завершился **после**
   merge, у 24 зелёного `ci` на head не было вовсе, и только у 95 CI успел до merge. Медиана open→merge
   6 мин (p25 3, p75 13), при том что PR-`ci` идёт в среднем 11,5 мин. Пример: #11457 открыт 11:51:49,
   одобрен и смерджен аккаунтом `DMykhalchenko` (admin) в 11:52:26/11:52:38, а `ci` закончился в 12:09:45.
   **Это сознательная политика владельца:** он мерджит раньше CI, чтобы экономить время раннеров, а гейтом
   служит `main`. Технически это обход для admin (`enforcement_level: non_admins`).
   **Экономия не реализуется:** PR-прогон после merge не отменяется и доходит до конца. 306 PR-прогонов
   продолжали работать после merge своего PR, это **2 894 runner-минуты (≈23 % всех)**, и их результат
   никто не читает: тот же код проверяет прогон `main`.
2. **Настоящий гейт — main, и он дорогой.** 416 push-прогонов на main за 5,9 дня (31–87 в день), из них
   138 cancelled: concurrency оставляет один pending. Всего 12 745 runner-минут, **≈51 % — прогоны main**.
   9 красных main за окно. Каждый красный main — это fix-PR и ещё два прогона.
   **Красный main сейчас никого не будит:** `main.red` публикует только `MainHealthGuardService.cs:422`,
   по вердикту *своего* fleet-прогона. Узлов нет, и каждый такой прогон `abandoned` через 10–15 с, а
   abandoned не считается вердиктом. Красные GHA-прогоны main (например 2026-11-24 20:29Z `e920e439`,
   20:46Z `4588dee3`) алерта не дают.
3. **Отсюда нагрузка на агентов.** Раз CI PR не гейт, `pair-mode.md` и `learned-gotchas.md` требуют
   перед push локально прогонять strict solution build, Component и Architecture. Это та же работа,
   которую CI потом делает ещё раз.
4. **Одно и то же собирается до четырёх раз.** CI делает «Release publish» (125 с) и выбрасывает результат.
   Staging deploy пересобирает образ из исходников на cd-node (7 мин, OOM ops#3070). e2e/DAST
   собирают решение и ещё раз образ через compose. Daemon на каждый merge ставит fleet-`ci` на main,
   который сразу `abandoned`.
5. **Расписание вне процесса.** У nightly, e2e, DAST и history-secrets нет владельца и нет реакции на
   красный: только notice в чат, и тот CLI не рисует (ops#3158). e2e ни разу не был зелёным. e2e и DAST
   гоняют свежесобранный стек, а не то, что стоит на staging или идёт в релиз.
6. **e2e: WebKit не установлен.** `e2e.yml` ставит `install-deps chromium` / `install chromium`, а
   `PlaywrightFixture.cs:51-53` запускает IPhone11/IPhone15/IPad на WebKit: «Executable doesn't exist
   at …/webkit-2311/pw_run.sh». Браузеры, apt-зависимости и сборка ставятся с нуля на каждом запуске.

## 3. Целевой дизайн

### 3.1 Гейт — `main` (решение владельца 2026-11-25), и его нужно сделать честным

Владелец мерджит раньше CI, чтобы экономить раннеры. Merge queue и `enforce_admins` отклонены.
Отсюда три следствия.

- **Отменять PR-прогон при merge.** Daemon уже видит merge (`PipelineWatchService`). На событие merge
  он отменяет in-progress GHA-прогоны `ci` по head смердженного PR (`POST …/actions/runs/{id}/cancel`).
  Это возвращает ≈2 900 runner-минут в неделю — ровно ту экономию, ради которой мерджат рано.
  Прогон PR, смердженного после зелёного, не затрагивается.
- **Прогон main — на каждый коммит** (владелец, 2027-01-02; по решению 2026-11-25 прогон шёл
  пачкой). Пачка экономила платные минуты; репозиторий теперь публичный, и стандартные
  раннеры для него бесплатны. Цена пачки измерена: из 300 прогонов main за 27.12–02.01 отменены 159, а из
  последних 40 релизов 12 ушли на прод со сборкой, чей прогон был отменён. У каждого коммита main своя
  concurrency-группа, поэтому прогон никто не вытесняет, а красный называет один merge. Прогоны могут
  закончиться не по порядку, поэтому здоровье main судят по самому новому прогону, а не по последнему
  закончившемуся (flowos-ops).
- **`main.red` из GHA** (см. 3.3): раз `main` и есть гейт, его красный обязан доходить до людей.
- PR-прогон остаётся для PR, которые ждут auto-merge, — для агентских без ручного merge.
  Для `light`/`none` он и так дешёвый.

### 3.2 Агент проверяет быстро, CI — полно

Принято владельцем (2026-11-25). Цена: часть ошибок, которые ловил локальный «пол», будет ловить
`main`. Поэтому шаг 3.2 идёт только после того, как заработает `main.red` из 3.3 (ops#3159).

Машины агентов неравны, поэтому пол — один на всех, а не «сколько выдержит самая быстрая». У Tesseract
AMD Kaveri, и его локальные прогоны идут уже 20–30 мин, со слов владельца. Не мерил. Полный `dev.ps1 ci`
на Ubicloud std-4 занимает ≈16 мин, из них тесты 636 с и сборка 186 с, — на такой машине его гонять
нельзя. Правило: локально только то, что укладывается в пару минут на самой медленной машине пары,
остальное — CI. Этот шаг идёт сразу после деплоя ops#3159, раньше build-once.

- Локально: `./dev.ps1 fast` по затронутым проектам и unit-тесты затронутого модуля. Strict solution
  build, Component, Architecture и Integration — **только в CI**. Переписать `pair-mode.md` →
  *Minimum before a push* и записи в `learned-gotchas.md`.
- ~~Ранняя обратная связь через PR **draft** (`flowos pr open --draft`, `flowos pr ready`).~~ Отказ (владелец
  2026-11-26): владелец мерджит раньше CI (решение 1 ниже), а draft GitHub не мерджит, пока его не переведут в
  ready, — это лишний шаг на стороне владельца, а локальную нагрузку уже снимает ограниченный пол выше.
- `ci-scope` (none/light/full) остаётся. Следующий шаг — `affected`: тесты только затронутых модулей
  плюс Architecture на PR, full — в очереди. Отдельная задача, после 3.1.

### 3.3 Собрать один раз, дальше продвигать digest

- Шаг «Release publish» в `ci` (на `merge_group`) собирает **образ** и пушит его в GHCR с тегом
  `sha-<commit>`. Сейчас он собирает publish и выбрасывает.
- `MainBranchDeployService` деплоит staging **по digest этого образа**, без сборки на cd-node.
  Это закрывает OOM ops#3070 и экономит ≈7 мин на merge.
- e2e и DAST поднимают стек из **того же digest**, без `dev.ps1 build` и без сборки образа в compose.
  Prod (`flowos release`) и так выбирает digest из каталога — каталог наполняется образами из CI.
- Daemon: **`main.red`/`main.recovered` выводить из GHA-сводок main**, которые `CiSummaryIngestService`
  уже читает (`ci_run_summaries`, stage `ci`, push на default branch). Переход считать так же, как
  сейчас в `MainHealthGuardService`. Fleet-`ci` на main для FlowOS при этом не нужен: сейчас он
  только `abandoned` и забивает `pipeline list`. Отключить его, но не удалять код: fleet может вернуться
  решением владельца.

### 3.4 Плановые сьюты — часть процесса

| Сьют | Когда | Против чего | Красный → |
|---|---|---|---|
| nightly (все сьюты + coverage) | 01:30 ежедневно | `main` HEAD | issue `ci:scheduled-red` |
| e2e | ежедневно после staging deploy последнего merge дня, плюс dispatch | digest, стоящий на staging | issue + блок релиза |
| DAST baseline / active | после deploy / раз в неделю | staging digest | issue `security` |
| history-secrets | раз в неделю | история | issue `security` |

- Красный: daemon заводит **одно** issue на сьют, как alert-issues инцидентов: refire переоткрывает
  то же issue, зелёный закрывает. Issue видно в SessionStart-баннере. Чат-notice остаётся
  дополнительным каналом (ops#3158).
- **Не гейт, а строка в подтверждении релиза** (владелец 2026-11-25: блок помешает hotfix). `flowos
  release` показывает для выбранного digest последний nightly и e2e: зелёный, красный (со ссылкой на
  issue) или «не гонялся». Решает владелец.

### 3.5 e2e: окружение — в образ, а не в каждый запуск

- Сразу: `install-deps chromium webkit` + `install chromium webkit`. Без этого 3 профиля из 5 не
  запускаются вовсе. Это один шаг в `e2e.yml`, в рамках #11452.
- Цель: образ `ghcr.io/…/flowos-e2e-runner:<playwright-version>` на базе
  `mcr.microsoft.com/playwright/dotnet:v1.61.0-noble` (браузеры и системные зависимости уже внутри)
  плюс pwsh. Пересобирается только при смене `Microsoft.Playwright` в `Directory.Packages.props`,
  по образцу `stand-config-publish.yml`. E2E-шаг выполняется в нём (`docker run --network host`) против
  стека из 3.3.
- Почему не «в раннер»: в Ubicloud std-раннерах свой образ не задать (ограничение, на нашем аккаунте
  не проверялось). Container-образ даёт тот же эффект и переносим на fleet-узел. Промежуточный
  вариант — `actions/cache` для `~/.cache/ms-playwright` с ключом по версии; apt-deps он всё равно
  оставляет.

### 3.6 flowos-ops

CI дешёвый (≈2,7 мин), поэтому меняется только гейт: `enforce_admins` / merge queue, как в 3.1.
`cli-publish` на каждом merge приемлем; пакетировать стоит, если число версий станет проблемой.

## 4. Порядок (один issue, стек слоёв)

1. e2e: WebKit + chromium (`e2e.yml`) — FlowOS#11461, внутри #11452.
2. ops: `main.red` из GHA-сводок main — flowos-ops#3160 (issue #3159). Fleet-`ci` на main для FlowOS
   off — отдельно: его флаг `FLOWOS_CI_ENABLED` гейтит и review-напоминания, это решение по конфигу.
3. ops: отмена PR-прогона `ci` при merge — flowos-ops#3162 (issue #3161).
4. Локальный пол: `pair-mode.md`, `learned-gotchas.md`, `learned-tests-and-build.md` — сделано (docs/local-push-floor). Копия правила в `.claude/skills/pair-work/SKILL.md` — защищённое ядро, правка владельцем. Копия в SKILL.md переписана (владелец `core-edit:ok`, 2026-11-26). `flowos pr open --draft` — отказ (владелец 2026-11-26), см. §3.2.
5. Build once: образ в GHCR из `ci` на main → staging deploy по digest → e2e/DAST по digest.
6. Плановые сьюты: issue-on-red, строка в `flowos release` — сделано: flowos-ops#3179 (#3181, #3182). Красный прогон `main` открывает один issue `scheduled-red` в flowos-ops на workflow, следующий зелёный его закрывает; `flowos release --plan` показывает строку «Scheduled suites» и предупреждение по красному, релиз не блокирует.
7. e2e-runner-образ — вместо образа кеш браузеров (владелец 2026-11-26). Замер на прогоне 45702541073: установка Playwright 48 с, из них 29 с системные библиотеки (apt под root) и 19 с скачивание браузеров. Кешируются только браузеры, по версии Playwright: прогон 45764619111 восстановил кеш за 6 с и ничего не скачал (установка 30 с против 41 с при промахе). Экономия около 12 с из 8,5 мин. Образ сэкономил бы ещё ~30 с, но требует своего образа в Ubicloud (не проверено) и его сопровождения; основное время прогона — подъём стека и демо-сид.

## 5. Решения владельца (2026-11-25; 2027-01-02 изменён прогон main, §3.1)

1. Merge раньше CI остаётся: это экономия раннеров, гейт — `main`. `enforce_admins` не включаем.
2. Merge queue не нужен — следует из п. 1.
3. Fleet-`ci`: «зачем?» Ответ: `main.red` сейчас производят только fleet-прогоны, они все `abandoned`,
   поэтому красный main не даёт алерта. Нужен не сам отказ от fleet, а `main.red` из GHA (шаг 2).
4. nightly/e2e не блокируют релиз (hotfix), только показываются в подтверждении.
5. Локальный пол ослабляем — после того, как заработает `main.red`.

## Ограничения этого замера

- Выборки упираются в лимиты: 1000 запусков и 400 PR.
- Каким путём шёл каждый admin-merge (UI, `gh` или иное), не установлено.
- Длительность полного зелёного e2e: 8 мин 26 с на прогоне 45702541073 (`main`, c604574a), из них 2,46 мин тестов; до #11503 полного зелёного прогона не было.
- Возможность задать свой образ в Ubicloud не проверялась.
- «2 894 минуты после merge» — время от merge до конца прогона, по 400 PR окна.
- Что `main.red` не сработал на красные main-прогоны 24.11, выведено из кода и `pipeline list`;
  историю событий демона я не читал.
