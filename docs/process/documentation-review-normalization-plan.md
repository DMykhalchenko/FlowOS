# Documentation Review & Normalization Plan (Per-Session)

Trace ID: TRC-DOCS-NORM-001
Status: S1–S7 closed (S1: 2026-06-14; S2–S7: 2026-08-19). All PRs merged
(#4192/#4196/#4194/#4198/#4213/#4215/#4217). S7 was a corpus-wide mechanical sweep,
not an exhaustive per-file review — see S7 and the DoD re-check below. **Plan is now
in periodic mode**, not "Completed" (that would overclaim a full-corpus read that
didn't happen). T6 executed (2026-06-15) — see
docs/process/_normalization/claude-code-cleanup-prompt.md and the T6 epic #1150
(tasks #1151–#1156). Normalization artifacts committed into repo via PR. Continues the existing
`docs-cleanup` effort (трейс-карта сгенерирована "docs-cleanup T3", skill-кандидаты —
"T4"). Этот план — **T5+**: повторяемый посессийный цикл, не разовая уборка.
S3–S6 ещё в очереди; S7 (post-growth sweep) добавлен как срез после них.
**Опечатка выше исправлена (2026-08-19):** "S1–S5 complete" было неточно — журнал сессий
ниже показывал только S1 как реально выполненный; S2–S6 стояли в очереди
("Следующий шаг: S1 выполнен. Дальше — S2..."). Расхождение между статус-строкой и
журналом сессий — само по себе пример того, что этот план призван предотвращать.
Related (canon this plan normalizes TO — not invented here):
- `docs/process/context-routing.md` (TRC-KNOWLEDGE-ROUTING) — один источник истины на категорию
- `docs/architecture/documentation-governance.md` (TRC-GOV-003) — append-only, docs as DoD, drift
- `docs/process/ai-assisted-engineering/documentation-freshness.md` — freshness, context-index
- `docs/process/ai-assisted-engineering/context-index-schema.md` — схема индекса (sourceOfTruthRank)
- `docs/adr/0006-...` (TRC-ADR-0006) — диаграммы (Mermaid/Structurizr); durable artefact
- `docs/architecture/domain-design-process.md` — порядок доменного дизайна, ubiquitous language
- `docs/trace-map.md` — authoritative path→TraceID→topic (выход docs-cleanup T3)

---

## Зачем этот план (наблюдаемая проблема)

Симптом: в рабочих сессиях мы **повторно упираемся в уже решённое** (payment↔присутствие
двоилось в spec; DEC-027/029/030 покрывали то, что собирались «решать»; «природа слота
сразу» уже реализована как `weightVersion` per-entry в DEC-030). Это создаёт когнитивную
нагрузку и риск зафиксировать как новое то, что уже Decided — а на необратимом
trust-этапе это опасно.

Корневая причина (диагноз, не догадка): `documentation-governance.md` принцип 3 предписывает
агенту **начинать каждую сессию с context-index** (`.tmp/flowos/context-index/flowos-context-guide.md`),
а не блуждать по папкам. Этого не делалось — отсюда реактивное чтение и натыкания.

Цель плана: **(1)** сделать «сначала индекс» железным первым шагом каждой сессии;
**(2)** привести документацию к правилу «один источник истины на категорию»
(`context-routing.md`: *"No knowledge category has multiple authoritative locations…
duplicated definitions are not [allowed]"*); **(3)** довести начатый docs-cleanup до
согласованного состояния, дописывая находки append-only.

---

## Принципы нормализации (извлечены из канона, НЕ изобретены)

1. **Один источник истины на категорию.** Дубли определений запрещены; кросс-ссылки — да.
   (`context-routing.md`.) Любой второй «канонический» носитель одной категории — дефект.
2. **Append-only история.** ADR/решения не правятся на месте — только superseding-запись.
   (`documentation-governance.md`: *"ADRs are immutable once accepted… superseded by a new
   entry, never edited in place"*.) Резолюции → логи → консолидация в чистовик.
3. **Docs — проекция реальности; при расхождении docs устарели, не код.** Обновлять doc к
   реальности, не откладывать. (`documentation-governance.md`, принцип 2.)
4. **Durable artefact отделён от рабочего входа.** `.md` с диаграммами — истина; FigJam,
   черновики, RES-логи — вход. (ADR-0006.)
5. **Конституционные доки не править молча.** `product-constitution.md`, `vision.md`,
   `trust-economy.md`, `constitution-governance.md` — изменения только как governance-задача
   с тем же кворумом, что конституционная поправка. Расхождение — флаг, не правка.
6. **Минимум абстракций / не плодить файлы.** (Hard-rule №6.) Нормализация чаще *сливает и
   архивирует*, чем создаёт.
7. **Терминологическая дисциплина.** Код-термины `Practitioner/Studio/Student`. Новые
   объясняющие слова — не модельные термины без явного принятия. (`domain-design-process.md`
   §1 ubiquitous language; `ubiquitous-language.md` — носитель.)

---

## Разделение ответственности (что где исполняется)

Этот план — диагностика и маршрутизация. **Исполнение правок документации идёт по процессу:**

| Действие | Где исполняется | Почему |
|---|---|---|
| Чтение, сверка, поиск расхождений, ведение реестра, ведение этого плана | **Эта сессия (Filesystem read/append)** | read-only + append; безопасно; local≠remote до PR |
| Консолидация RES-логов в чистовики, удаление/архивация файлов, слияние дублей, правка spec/блюпринтов | **Claude Code** | по процессу docs-cleanup; CLI-операции; нужен build/test |
| Правка конституционных доков | **Governance-задача** (кворум) | принцип 5 |
| Создание/изменение задач | **`flowos` CLI**, не сырой `gh` | процессное правило |
| Объявление решения Decided (DEC-NNN) | **Owner** явно | агент не объявляет Decided за owner |
| Rebuild context-index | **Claude Code** (`flowos context rebuild`) | `.tmp/` артефакт, CLI |

Запись в Filesystem из сессии = local-черновик на машине Danylo (Drive — его зеркало).
В remote попадает **только через PR** — сессия PR не открывает.

---

## Артефакты плана

1. **Этот план** (`documentation-review-normalization-plan.md`, TRC-DOCS-NORM-001) — очередь
   сессий, статусы, правила. Обновляется по завершении каждой сессии.
2. **Реестр расхождений** (создать в S1): `docs/process/_normalization/discrepancy-register.md`
   — единый append-only список находок (дубли, drift, висячие ссылки, устаревшее). Каждая
   находка: ID, файл(ы), тип, правило-нарушено, предлагаемое действие, исполнитель
   (Claude Code / governance / owner), статус.
3. **Обновляемый cleanup-промпт для Claude Code** (создать в фазе исполнения): извлекается
   из реестра — конкретные слияния/архивации/консолидации, которые Claude Code выполнит.
4. **Перенесённые сюда из рабочих сессий открытые флаги** (см. ниже) — встают в реестр.

---

## Процедура ОДНОЙ сессии (повторяемая)

Каждая нормализационная сессия проходит ровно эти шаги, со стоп-точкой в конце:

```
0. INDEX FIRST  — прочитать context-guide; проверить freshness (>7 дней = [STALE] →
                  перечитать источник). Никакого блуждания по папкам.
1. SCOPE        — взять ОДИН срез из очереди (ниже). Не «весь corpus».
2. READ         — прочитать rank-1 источники среза + подозреваемые дубли.
3. DIFF         — сверить против правил нормализации; записать находки в реестр (append).
4. ROUTE        — каждой находке назначить исполнителя (Claude Code / governance / owner).
5. STOP         — резюме среза + обновить статус в этом плане. Ждать решения Danylo
                  перед правками-исполнением.
```

Никакая сессия не правит чистовики напрямую — она *диагностирует и маршрутизирует*.
Исполнение — отдельным проходом Claude Code по обновлённому cleanup-промпту.

---

## Очередь сессий (от несущего к периферии)

Порядок — по нагруженности и необратимости: сначала конституция и trust (где ошибка
дороже всего), потом живая тема, потом подозреваемые дубли, потом периферия.

### S1 — Конституционный слой + bootstrap реестра  [ВЫПОЛНЕНО 2026-06-14]
- **Scope:** `product-constitution.md` (TRC-CONSTITUTION-001), `trust-economy.md`
  (7 инвариантов), `process/constitution-governance.md`, `domain/invariants.md`.
- **Цель:** зафиксировать букву, к которой сверяется всё остальное; создать реестр
  расхождений; перенести в него висячий Щаблі-триггер в constitution-governance
  (governance-флаг из gap-map).
- **Особое:** конституционные — read-only; любое расхождение → governance-флаг.
- **Результат:** реестр создан, DISC-001..007 зафиксированы. Артефакт `docs/process/_normalization/discrepancy-register.md` с тех пор удалён (рабочий файл сессии, не предназначен жить постоянно) — находки DISC-001..007 нужно сверять по PR-истории T6 (#1150, задачи #1151–#1156), не по этому пути.

### S2 — Trust-корпус (консолидация проверки)  [ВЫПОЛНЕНО 2026-08-19]
- **Scope:** `trust-mechanism-spec.md`, `_archive/product/trust-mechanism-resolution-*`,
  `constitutional-mechanism-gap-map.md`, `platform-hardening-roadmap.md`,
  `trust-hardening-milestones.md`, `architecture/domain/trust-ledger-blueprint.md`,
  `decision-log.md` (DEC-017,022,023,024,025,027,029,030).
- **Цель:** убедиться, что RES-логи **полностью** консолидированы в spec и согласованы с
  DEC-записями; зафиксировать §Act терминологическую двусмысленность (см. перенос ниже).
- **Известное:** §Act таблица («Payment/resource») расходится с sequence-диаграммой
  («client presence») — внести в реестр как термин-правку (GOV-FLAG-A ниже).
- **Результат:** реестр пересоздан (`docs/process/_normalization/discrepancy-register.md`,
  DISC-008..012). GOV-FLAG-A и GOV-FLAG-B — **закрыты** (уже разрешены в
  `trust-mechanism-spec.md`, без правок в эту сессию). GOV-FLAG-C — на момент S2 оставался
  открытым (см. ниже — закрыт отдельной governance-сессией тем же днём, #4194). Найдены и
  исполнены как SafeToApply два новых расхождения: устаревшая формулировка «payment/Student»
  вместо «presence» в `constitutional-mechanism-gap-map.md` (GAP-1) и
  `platform-hardening-roadmap.md` (обе приведены к языку trust-mechanism-spec.md); и
  устаревшая цитата «DEC-001..028» в шапке gap-map (decision-log дошёл до DEC-082) —
  переформулирована без захардкоженного номера. *(DEC-082 здесь — просто самый высокий
  номер журнала на тот момент, а не ссылка на его содержание; само решение DEC-082 позже
  частично отменено — DEC-093. Историческая запись сессии, правке не подлежит.)*

**GOV-FLAG-C — закрыт 2026-08-19 (#4194, PR #4196), отдельной governance-сессией сразу
после S2 (не частью самой сессии S2).** Owner ruling: «Щаблі is a rudiment, remove it».
Найден и разрешён конфликт двух предложений для одних статей — `governance-proposal-
щаблі-removal.md` (T6-5, простой текст) vs `governance-transfer-trigger-blueprint.md`
(issue #1307, dual-gate Option C) — owner выбрал blueprint. Применено через Article V
quorum: III-B.2 перевязан на активную Довіра-несущую базу; Expansion-триггер заменён на
dual-gate skeleton/flesh сигнал (**DEC-068**, decided); trust-economy.md §Щаблі
заархивирована (Option A). GDPR-портативность (DEC-026) не брошена — отдельная задача
#4195. См. DISC-008 в реестре и `governance-transfer-trigger-blueprint.md` §7 для полного
текста.

### S3 — Human-first / facet / spaces / authorization (живая тема)  [ВЫПОЛНЕНО 2026-08-19]
- **Scope:** `human-first-model-spec.md`, `personas-human-first.md`,
  `narrative-foundation-the-why.md`, `role-as-activated-facet-ux-entry.md`,
  `role-spaces-ux.md`, `ui/blueprints/settings-ux.md`, `architecture/authorization-model.md`,
  `market-thesis.md`.
- **Цель:** согласовать устаревшую роле-иерархию settings-ux с facet-моделью; разрешить
  4 открытых вопроса role-spaces (активация пространства, охват ленты, роле-таблица,
  authorization-model — самоактивируемые пространства vs тенант-роли).
- **Известное:** settings-ux роле-таблица (Instructor/Client под StudioOwner) помечена
  устаревшей в facet-entry — это доменное решение об идентичности до UX. INV-AUTH-001
  (Critical) — ограничение для этого узла (см. DISC-007).
- **Результат:** «живая тема» оказалась уже мёртвой — все 4 вопроса role-spaces давно
  решены и выпущены отдельными эпиками/фичами (epic #1175 Facet Identity CLOSED), но
  `role-as-activated-facet-ux-entry.md` и `role-spaces-ux.md` — оба помеченные «Resolved
  and shipped, do not treat as open question» — всё ещё несли секцию «Open (carry to next
  session)» с этими вопросами, плюс `role-as-activated-facet-ux-entry.md` ложно утверждал,
  что settings-ux.md «carries OLD role model». Найдено и исполнено как SafeToApply
  (DISC-013, #4197, PR #4198): обе секции переписаны в resolved-with-pointers на
  `authorization-model.md` (activation flow + authz impact), `ui/pages/me/feed/spec.md`
  (охват ленты) и `settings-ux.md` (роле-таблица уже согласована). Остальные 4 файла
  среза (`human-first-model-spec.md`, `personas-human-first.md`,
  `narrative-foundation-the-why.md`, `market-thesis.md`) прочитаны и чисты — правок не
  потребовалось.

### S4 — Payment / place / onboarding (сегодняшний рабочий узел)  [ВЫПОЛНЕНО 2026-08-19]
- **Scope:** `patterns/payment-patterns.md` (TRC-PATTERN-PAYMENT-001),
  `domain/place-characteristics-schema.md` (TRC-PLACE-SCHEMA-001),
  `product/onboarding-spec.md` (TRC-ONBOARDING-001),
  `ui/blueprints/onboarding-first-run-blueprint.md` (TRC-ONBOARDING-STUDIO-001 — возможный дубль
  с product/onboarding-spec), `domain/intent-commitment-event-spec.md`.
- **Цель:** зафиксировать расчётный контур (деньги) как **отдельный** от trust; проверить
  гео-носитель (place-schema); разрешить, дублируются ли два onboarding-дока.
- **Известное:** деньги⊥доверие (GOV-FLAG-B ниже); вклад ученика = присутствие, не платёж.
- **Результат:** payment-patterns.md чист (уже верно разделяет деньги и trust). Дубль
  onboarding-доков — **ложная тревога**, разный scope (общая регистрация vs studio/host
  setup), уже верно перекрёстно сослан. Найдено и исполнено как SafeToApply (DISC-014..017,
  #4212): устаревшие ссылки на superseded `information-architecture.md` в двух doc'ах →
  current-truth `information-architecture-and-navigation.md`; мёртвый route-claim
  `/platform/onboarding` (нет `@page` нигде в src/Web) получил тот же superseded-баннер,
  что и остальной контент блюпринта после его #2854; устаревшие ссылки на закрытый
  Epic #452 в place-characteristics-schema.md и intent-commitment-event-spec.md
  переведены на «нужен живой issue» — суть «authoring pending» проверена и осталась
  верной, менялся только routing pointer. **Флаг, не правка (DISC-021):**
  trust-economy.md тоже цитирует закрытый Epic #452 (×2), но это CODEOWNERS
  quorum-gated конституционный файл — правка отложена до отдельного, явно
  анонсированного прохода, не бандлится в рутинную citation-freshness сессию.

### S5 — Подозреваемые дубли / устаревшее (нарушения «один источник»)  [ВЫПОЛНЕНО 2026-08-19]
- **Scope и гипотезы:**
  - `mastery-map.md` (TRC-MASTERY-MAP-001) — **проверить:** труп удалённых Щаблі
    (trust≠mastery, RES-007) ИЛИ легитимный practice/discipline-домен (spec допускает
    mastery вне trust-леджера). Если труп → archive; если жив → явно отграничить от trust.
  - ~~`information-architecture.md` ×2 + `ux-ia.md`: trace-map показывает **коллизию
    Trace ID** — `product/information-architecture.md`=TRC-UX-IA-001,
    `ui/contracts/information-architecture.md`=TRC-UI-BLUEPRINT-001+TRC-UX-IA-001,
    `product/ux-ia.md`=TRC-PRODUCT-UX-IA-001. Один TRC-UX-IA-001 на два файла = нарушение.
    Определить единственный носитель IA-категории, остальные → кросс-ссылка/archive.~~
    **RESOLVED (#1851, 2026-07-08):** collision was already cleared (DISC-018 — `ui/contracts`
    file *references*, does not own, TRC-UX-IA-001). Single IA carrier = `information-architecture-and-navigation.md`
    (TRC-IA-NAV-001, current-truth); `product/information-architecture.md` (TRC-UX-IA-001) and
    `ux-ia.md` (TRC-PRODUCT-UX-IA-001) marked **SUPERSEDED/historical** with pointers; trace-map updated.
  - `domain/` vs `domains/`: вероятно **легитимно** (DDD-ядро vs отдельные доменные модели
    gamification/shop) — понизить, подтвердить соглашение, не трогать если намеренно.
  - discovery ×3 (`product/search-discovery.md`, `ui/blueprints/public-storefront-discovery-ux.md`,
    `architecture/seo-geo-local-discovery-guide.md` + `operations/seo-geo-discovery-guide.md`)
    — проверить на дублирование содержимого vs легитимное разделение (product/UI/arch/ops).
  - `quality-evaluation-model.md` (TRC-GOV-004) — **проверить:** это quality-GATES/governance
    (чисто), НЕ «система оценивает участников» (что нарушило бы инвариант 3). Вероятно ложная
    тревога; подтвердить.
  - seo: `architecture/seo-geo-local-discovery-guide.md` и `operations/seo-geo-discovery-guide.md`
    — оба TRC-SEO-001/TRC-DISCOVERY-SEO-001; почти одноимённые в разных папках — проверить дубль.
- **Результат:** почти все гипотезы — **ложные тревоги**, подтверждённые чтением, а не
  снятые с полки (DISC-020, #4214). `mastery-map.md` — труп, уже верно заархивирован; но
  trace-map.md указывал на несуществующий путь `product/mastery-map.md` и держал
  **коллизию Trace ID** с `discipline-taxonomy.md` (оба claim'или TRC-MASTERY-MAP-001 как
  два живых носителя) — исправлено (DISC-019), запись перенесена в Archive Index.
  `domain/` vs `domains/` — второй директории не существует, вопрос снят. discovery×3 и
  seo×2 — подтверждена легитимная разбивка по слою (product/UI/arch/ops), без коллизии
  Trace ID, уже перекрёстно сосланы. `quality-evaluation-model.md` — подтверждено:
  quality-gates для `flowos audit`/`drift`, не оценка участников, инвариант 3 не задет.
  **Побочная находка:** при аллокации нового DISC-номера для S4 обнаружена коллизия
  (пересозданный в S2 реестр не знал полного диапазона старого — DISC-018 уже занят
  IA-коллизией 2026-07-08). Исправлено в #4213 (renumbered → DISC-021) до мёржа.

### S6 — Периферия по индексу (точечно)  [ВЫПОЛНЕНО 2026-08-19]
- **Scope:** всё остальное — **не** читать валом. Открывать конкретный файл только когда
  реестр требует разрешить ссылку/дубль. context-index — карта; источник — по требованию.
- **Цель:** закрыть остаточные находки реестра; пометить skill-кандидатов (T4 уже наметил
  `trust-economy-interpreter`, `context-index-builder`).
- **Результат:** единственная открытая находка реестра (DISC-021, trust-economy.md)
  подтверждена как корректно оставленная governance-adjacent — не трогалась. T4
  skill-кандидаты сверены с реальным `.claude/skills/`: оба всё ещё не построены,
  запись верна без изменений. Найдена и исполнена как SafeToApply (DISC-023, #4216)
  реальная находка вне исходных гипотез: таблица Skills в `trace-map.md` нарушала
  свой же заявленный инвариант («каждый SKILL.md на диске = ровно одна строка выше») —
  несла строку для `flowos-deploy` (переехал в flowos-ops, flowos-ops#909) и не имела
  строки для `verify` (есть на диске, load-bearing). Исправлено.

### S7 — Post-growth sweep (добавлено 2026-08-19)  [ВЫПОЛНЕНО механически, 2026-08-19]
- **Scope:** файлы, добавленные/сильно изменённые под `docs/` с момента исходного снимка
  плана (S1, 2026-06-14) и **вне** исходной очереди S1–S6 — т.е. весь прирост корпуса
  (450 файлов на 2026-08-19, 278 добавлено с S1). Отдельная задача обнаружения периметра,
  не входит в S1–S6.
- **Цель:** дать плану основание объявить «вся документация актуализирована и
  структурирована» (цель open-core readiness), а не только исходно намеченные срезы.
- **Результат: механическая проверка выполнена, построчное чтение 278 файлов — нет.**
  278 файлов слишком много для чтения за одну сессию (это уже отмечал сам план). Вместо
  этого: (1) grep по всему корпусу на маркеры устаревания, которые реально ловили дрифт
  в S1–S6 («to reconcile», «carries OLD», «carry to next session») — 3 кандидата вне
  scope S1–S6, все проверены чтением и закрыты без правок (DISC-024): один — уже точный
  самоосознанный note, один — реальный открытый design-вопрос (не doc-дрифт), один —
  ложное срабатывание grep'а. (2) Проверка коллизий Trace ID по всему корпусу (тот же
  механизм, что поймал реальную коллизию mastery-map/discipline-taxonomy в S5) — найдено
  10 пар/троек с общим Trace ID, все прочитаны, все — легитимные, явно
  самообозначенные companion/addendum/research-snapshot связи, не необозначенное
  дублирование владения (DISC-025). **Чистый результат: механические проверки корпуса
  чисты.** Построчная семантическая ревизия всех 278 файлов НЕ проведена и не
  заявляется как проведённая — остаётся отдельной, гораздо большей будущей работой,
  если вообще потребуется.

---

## Перенесённые открытые флаги (из рабочих сессий → в реестр S1/S2/S4)

Зафиксированы в обсуждении; вносятся в реестр расхождений при S1, разрешаются в указанной сессии.

**GOV-FLAG-A (термин §Act) → S2.**
Таблица вкладов §Act в `trust-mechanism-spec.md` называет вклад ученика «Payment / resource
(nature: resource)»; sequence-диаграмма того же файла называет его «client presence».
Расходятся внутри одного файла → денежная интерпретация. Разрешение (по воле owner): вклад
ученика = **присутствие**; «payment» = очный расчёт как форма присутствия, не «деньги
конституируют акт». Действие: привести таблицу §Act к языку присутствия при консолидации
(Claude Code). Не править молча — терминологическая правка spec. Проверить против инв. 2/3.
Подтверждено конституцией (trust-economy §"Public Act" — акт через присутствие). См. DISC-004.

**GOV-FLAG-B (платёж ⊥ доверие, уточнён) → S2/S4.**
Доверие движется не за факт и не за платёж, а за **соответствие слова и дела**, оба поступки:
слово = намерение (Намір — поступок-обещание природы акта); дело = реализация намерения.
Говоришь и делаешь → доверие может расти; говоришь, но не делаешь → риск потери доверия —
но это **решение участников**, не системы. Система записывает намерение и сигналы участников
(факты); ценность движут участники (инвариант 3). Платёж вне этой картины: fee — лишь один
из объективных атрибутов, который участники могут учесть, оценивая подлинность объявленного
намерения. Расчётный контур (оплата занятий, аренда учитель↔хост) — отдельный, вне trust.
«Неоплата» = факт расчётного контура, не trust-факт, не суждение. Это переформулировка
инварианта 3 в денежном контексте, НЕ новый DEC. См. DISC-003, DISC-005.

**GOV-FLAG-C (висячий Щаблі-триггер, расширен) → S1/governance.**
Щаблі удалены (RES-007), но конституционный слой строит на них governance в ТРЁХ местах:
trust-economy §Щаблі (живой раздел); product-constitution Article III-B.2 (кворум «Майстер»
для весов); constitution-governance Expansion («100 практиков с Майстер»). Следствие: механизм
community-governance весов лишился триггера. **Разрешение (по воле owner, для кворума):** веса
формируются **опросом участников** — актёров, что зарабатывают/тратят доверие; принцип
неизменен (участники, не платформа); механика опроса (канал, форма, порог) адаптивна; опрос
формирует ТОЛЬКО веса-параметры, не доверие конкретных актёров (граница инв. 2); порог участия —
часть механики (позиция отложена), с требованием анти-накрутки. Governance-задача (кворум,
Article V) — не править молча. См. DISC-001.

---

## Известное состояние docs-cleanup (чтобы не начинать заново)

- **T3** (2026-06-11): сгенерирована `trace-map.md` — authoritative path→TraceID→topic;
  выполнена архивация (`_archive/product/` непустые, с причинами); выставлены governance-флаги.
- **T4**: помечены skill-кандидаты (не созданы) — вкл. `trust-economy-interpreter`.
- **RES-логи trust** уже в `_archive/product/trust-mechanism-resolution-*` —
  консолидированы в spec (проверить полноту в S2).
- **Дубли spec на Google Drive** (папка вне репо-зеркала) — артефакт Drive-контура, НЕ
  репозитория; в репозитории `trust-mechanism-spec.md` единственный. Игнорировать Drive-дубли.
- **context-index свежий** (на git-хуке, валиден: 388 записей, 0 stale) — стартовый слой сессий.

---

## Definition of Done плана — пересмотрено 2026-08-19 после S7

План считается отработавшим, когда:
1. Каждый срез S1–S6 пройден; реестр расхождений полон. **✅ Выполнено** — все 6 PR
   смёржены (#4192/#4196/#4194/#4198/#4213/#4215/#4217), реестр полон DISC-001..025.
2. Все находки маршрутизированы и исполнены по своим каналам. **✅ Выполнено** —
   единственная не-исполненная находка (DISC-021, trust-economy.md) сознательно
   оставлена governance-adjacent с причиной, а не забыта.
3. Нет двух «канонических» носителей одной категории. **✅ Проверено корпус-вайд в
   S7** (DISC-025) — не только в scope S1–S6: все 10 найденных пар/троек с общим
   Trace ID оказались легитимными companion/addendum связями.
4. Все переносные флаги (A/B/C) разрешены или явно отложены с причиной. **✅
   Выполнено** — все три (GOV-FLAG-A/B/C) закрыты.
5. `trace-map.md` и context-index перегенерированы после исполнения. **✅
   Выполнено** — на каждой сессии, последний раз при S6/S7.
6. Статус: Completed либо периодический режим. **→ Периодический режим,
   объявляется этой правкой.** Не «Completed» в буквальном смысле — S7 механически
   чист, но построчная ревизия 278 новых файлов не проведена и не заявляется
   проведённой (см. S7 выше). «Completed» означало бы, что весь корпус вычитан;
   это неправда. Периодический режим — честнее: план возвращается к процедуре
   ОДНОЙ сессии (INDEX FIRST → SCOPE → READ → DIFF → ROUTE → STOP) при следующем
   поводе, без предустановленной очереди — очередь S1–S7 отработана.

---

## Следующий шаг

**Исходная очередь плана (S1–S7) закрыта.** Все 7 PR смёржены
(#4192/#4196/#4194/#4198/#4213/#4215/#4217). GOV-FLAG-C закрыт отдельной
governance-сессией (#4194). Механическая проверка всего корпуса (S7, DISC-024/025)
не нашла новых нарушений «один источник истины», кроме уже исправленного
trace-map-дрифта (S6, DISC-023) и mastery-map-коллизии (S5, DISC-019).

**План переходит в периодический режим.** Следующая сессия начинается с
INDEX FIRST, берёт один SCOPE (конкретный файл/область, которая реально
понадобилась по работе — не «весь corpus»), и проходит DIFF → ROUTE → STOP как
обычно. Полная построчная ревизия 278 файлов, добавленных с S1, остаётся открытой
будущей работой — не запланирована как отдельный срез, потому что сама по себе
это многосессийный объём (см. S7 выше).

**S7 — Post-growth sweep:** корпус вырос с момента исходного снимка плана (450
файлов `.md` под `docs/` на 2026-08-19 против ~120 на момент составления плана), и
часть работы вне очереди уже случилась отдельными PR (IA-коллизия #1851, чистка
trace-map #3811, prune #3247). Это отдельная задача обнаружения периметра
(какие файлы вне S1–S6 scope реально нуждаются в проверке), не импровизация полного
аудита 450 файлов за один присест — сама по себе session-sized работа.

## Реестр расхождений удалён повторно (#4348)

`docs/process/_normalization/discrepancy-register.md` (пересозданный в S2, см. выше)
удалён снова в #4348 — тот же класс артефакта, что и S1's register (сессионный
рабочий файл, не предназначен жить постоянно), тем же решением. Все находки
DISC-008..025 к моменту удаления были **Closed/Executed**, кроме одной: **DISC-021**
(`trust-economy.md`, закрытые Epic #451/#452 цитаты) остаётся **In review (#4222)** —
CODEOWNERS quorum-gated, требует отдельного owner review pass, отслеживается тем
issue, а не этим файлом. Полный текст всех находок восстановим через git history
(`git log`/`git show` на путь `docs/process/_normalization/discrepancy-register.md`)
или через PR-номера, уже перечисленные при каждом S1–S7 срезе выше.
