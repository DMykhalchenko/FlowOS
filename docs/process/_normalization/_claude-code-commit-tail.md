# Промпт для Claude Code — (A) коммит хвоста сессии + (B) планнинг-сессия с задачами в GitHub-проект

Две части. Часть A — зафиксировать накопленные docs через процесс (flowos-github, не raw gh).
Часть B — планнинг: завести задачи в "FlowOS Roadmap" project под открытые направления.
НИЧЕГО не проектировать и не реализовывать в коде. Только docs-коммит + создание issues.

ВАЖНО (метод): мой список файлов ниже — ориентир, НЕ истина. Сверься с `git status` сам.
Часть файлов уже закоммичена в прошлые дни (16–17 июня). Коммить только реально
изменённое/новое. Если файл уже в репо без изменений — пропусти, не дублируй.

---

## ЧАСТЬ A — коммит хвоста сессии (docs)

### A0. Подготовка
```
. ./scripts/tooling/activate.ps1
git status              # источник истины — что реально изменено/ново
```

### A1. Файловые операции ПЕРЕД коммитом (выполнить вручную/скриптом)

1. **Присоединить §18-аддендум к licensing и удалить аддендум:**
   - Файл `docs/product/_addendum-licensing-section18-free-pro-boundary.md` — это ПАТЧ-фрагмент
     (раздел §18 «Free/Pro boundary — two axes: function + capacity»).
   - Присоединить его содержимое в КОНЕЦ `docs/product/licensing-and-monetization.md`
     (после §17 Status). Проверить, что §18 ещё не вписан (избежать дубля).
   - Затем УДАЛИТЬ `_addendum-licensing-section18-free-pro-boundary.md` (его роль исчерпана).
   - Примечание: §18 намеренно уточняет §16 (граница по функции + capacity). Это не конфликт —
     §18 объявляет себя главенствующим по принципу, §16 feature-placement выравнивается под него.

2. **Удалить мусорный фрагмент:**
   - `docs/product/_archive/target-audience-section3-fragment.tmp` — временный обрывок,
     созданный по ошибке (содержимое уже интегрировано в target-audience.md). Удалить.

### A2. Файлы к коммиту (сверь с git status; коммить ТОЛЬКО изменённые)

**Сегодняшние (18 июня) — точно новые/изменённые:**
- `docs/product/target-audience.md` — НОВЫЙ (TRC-TARGET-AUDIENCE-001). Интервью-таска: ЦА по
  отношению к знанию (не роль); coverage map (плотность по локациям); линейка = один продукт +
  витрины (не отдельные продукты); Acquisition & retention (отток сводится к удержанию учителя).
- `docs/product/trust-mechanism-spec.md` — M: добавлен RES-010 (presence без независимого хоста =
  mutual confirmation, валидно и без hardening — накрученное доверие бесполезно, ≥2 разных лиц —
  единственный пол; device codes опциональны). + перекрёстная ссылка в "Host = witness anchor" +
  строка в OPEN-items.
- `docs/product/licensing-and-monetization.md` — M: §18 присоединён (см. A1.1).

**Возможно уже закоммичены (16–17 июня) — проверь git, коммить только если изменены:**
- `docs/product/funding-thesis.md` (TRC-FUNDING-001) — инвестиционная позиция.
- `docs/process/pre-launch-groundwork.md` (TRC-PRELAUNCH-001) — юр-чеклист "на земле".
- `docs/process/governance-proposal-ownership-model.md` (TRC-GOV-OWNERSHIP-001) — модель владения.
- `docs/process/_maui-discovery-report.md` — M: вердикт "MAUI отложен" в начале.
- `docs/process/_m7-discovery-prompt.md`, `_m7-discovery-report.md` — discovery-артефакты.
- `docs/product/market-thesis.md` — G0-шаблон; `design-method-bias-and-counterweights.md` — Оккам;
  `customer-journey-map.md` — CJM; `_archive/mastery-map.md` — перемещение.

### A3. Коммит через процесс
- Задача (type:task): "docs: session tail — target audience, trust RES-010, free/Pro §18".
  Привязать к docs-нормализации эпику, если открыт.
- `flowos-github work start --issue <N>`; застейдить; коммит-сообщение:
```
docs: session tail — audience, churn, RES-010, free/Pro boundary

- target-audience.md (TRC-TARGET-AUDIENCE-001): audience by relation-to-knowledge;
  coverage map (density-by-locale); one product + vertical storefronts; acquisition &
  retention (churn reduces to teacher retention). Answers interview Q1/Q2/Q3 + product-line.
- trust-mechanism-spec: RES-010 — presence without independent host = mutual confirmation,
  valid & un-hardened (inflated trust is worthless; >=2 distinct people the only floor).
- licensing §18: free/Pro boundary on two axes — function (right-to-gather vs relief-of-
  operational-pain) + capacity (base capacity free, Pro extends; bill in domain units).
- (include any uncommitted: funding-thesis, pre-launch-groundwork, governance-ownership-model,
  MAUI verdict, m7 discovery, G0 template, Occam guard, CJM, mastery-map archive)
```
- `./dev.ps1 fast` (хук; никогда `--no-verify`).
- `flowos-github work finish --issue <N>`. Trace IDs: TRC-TARGET-AUDIENCE-001,
  TRC-TRUST-MECH-SPEC-001, TRC-PRODUCT-LICENSING-001, TRC-FUNDING-001, TRC-GOV-OWNERSHIP-001,
  TRC-PRELAUNCH-001; `Closes #N`.

---

## ЧАСТЬ B — планнинг-сессия: задачи в "FlowOS Roadmap" project

Завести issues под открытые направления, выявленные/подтверждённые в сессии. Для КАЖДОГО:
type:* label, priority:P* label, milestone, parent relation (Feature/Task под Epic). Не
изобретать решения — задачи фиксируют РАБОТУ, решения уже в docs выше. Всё через flowos-github.

Сгруппировано по эпикам (создать эпики, если ещё нет):

### EPIC 1 — M7: Teacher↔Student relationship + Student feed (домен)
Контекст: `docs/process/_m7-discovery-report.md`, trust-mechanism-spec RES-009/RES-010.
Trace Scope: TRC-TRUST-MECH-SPEC-001. Coverage Goal: задать при создании.

- **Task — DECISION: student-as-platform-actor (1a vs 1b).** Развилка НЕ решена, нужен владелец.
  1a = StudentProfile (IPlatformOwned) на PlatformActorId, зеркалит PractitionerProfile (быстро,
  расходится с human-first target-state). 1b = Person-aggregate с facet-записями по human-first-
  model-spec §Data-model-note "Epic #452" (чище, рефакторит работающий practitioner-код).
  Необратимо — заблокировать остальные M7-таски до решения. type:task, priority:P1.
- **Task — Teacher↔Student relationship graph (stored, RES-009).** IPlatformOwned, без TenantId,
  направленный, два независимых ребра, может существовать без актов. Зависит от student-actor выше.
  Invariants Covered: market-thesis bond-ownership. type:task.
- **Task — Slot↔practitioner link (пробел из discovery).** ScheduleSlot не знает практика; нужен
  PractitionerActorId на слоте ИЛИ отдельная связь ИЛИ через Intent/Commitment (см.
  intent-commitment-event-spec). Discovery-вопрос A. type:task.
- **Task — Student feed projection.** relationship(student→teacher) × slots(teacher,host) [+posts
  +trust signal]. Read-model/проекция; hard-rule "no cross-module references" → собирается через
  контракты, не прямые ссылки. Зависит от трёх выше. type:task.

### EPIC 2 — Interview Q4/Q5: street sessions / host-under-event / who-runs-CRM
Контекст: target-audience.md, trust-mechanism-spec RES-005 (host ownership-agnostic) + RES-010.
Модель ПОДТВЕРЖДЕНА как поддерживающая; работа = реализация, не передоговаривание.

- **Task — Host facet activation under event (street/outdoor).** Учитель активирует грань хоста
  под событие с гео-метаданными (координаты = метаданные, НЕ proof; presence через mutual
  confirmation). Зависит от M7 slot↔practitioner. type:task.
- **Task — CRM ownership for no-studio events.** "Кто ведёт CRM" уличного события = платформенная
  связь (RES-009), не тенант-студия. Зависит от student-actor (1a/1b). type:task.

### EPIC 3 — Governance: Article V quorum prep
Контекст: `governance-proposal-ownership-model.md` + `governance-proposal-щаблі-removal.md`.

- **Task — Convene Article V quorum (обе бумаги вместе).** Решить ЧИСЛА: re-weighting cadence;
  bounded-shift X; min quorum N и P%; re-confirmation period; governance-share порог контрибьютора;
  success-trigger пороги (N контрибьюторов, "живое пользовательское тело"); immutable-core список;
  fork-right формулировка; GDPR-portability orphan (щаблі-removal Q). type:task, priority:P2.

### EPIC 4 — Pre-launch groundwork ("на земле")
Контекст: `pre-launch-groundwork.md`. Большинство — "к специалисту", не инженерные.

- **Task — Legal/financial consult.** ФОП vs компания (с учётом steward-будущего), КВЕД, налоговая
  группа, РРО/ПРРО, ФОП-счёт; ГО-устав + передача прав между контурами + golden-share эквивалент;
  ToS/Privacy/GDPR. Прояснить "НОК" (термин неясен). type:task, priority:P2.
- **Task — Fill G0 empirical-validation record.** Реальные разговоры (учителя/ученики/хосты).
  Шаблон в market-thesis.md. Прекондиция для funding-разговоров. type:task, priority:P1.
- **Task — Trademark + domains + product legal docs.** Track C. type:task.

### EPIC 5 — Doc realignment (долги нормализации)
- **Task — Realign growth-and-external-integrations.md → practitioner-first.** Документ tenant-
  центричный/дорегистрационный, рассогласован с ЦА (помечено в target-audience §Acquisition).
  Пометить superseded-in-part, выровнять как §3-5 licensing под §16. type:task, priority:P3.

### B-выход
После создания — короткий отчёт: какие эпики/таски заведены (номера), что заблокировано
(M7 student-actor решение блокирует EPIC 1 хвост и EPIC 2), приоритеты. Не начинать реализацию.

---

## Заметки (owner follow-ups, не блокеры)
- Обе governance-бумаги ждут одного кворума Article V (общие open questions).
- M7 student-actor (1a/1b) — необратимое доменное решение владельца, блокирует ленту и Q4/Q5.
- discipline-taxonomy остаётся ОДНИМ файлом (расщепление отменено 2026-06-15).
- Презентации удалены владельцем намеренно — в репо НЕ вносить.
- НЕ использовать raw `gh` — только flowos-github (work start/finish, pr open).
