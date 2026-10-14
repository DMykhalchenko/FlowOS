# Координация агентов — первая волна редизайна

Trace ID: D44-D1

Эпик [#7633](https://github.com/DMykhalchenko/FlowOS/issues/7633). Порядок этапов E0–E4, P1–P5 и правило «задача идёт в этап страницы, чей файл она меняет» — [D44 §4](../ui/redesign/decisions-D44-delivery-process.md#4-порядок-работ-и-энейблеры). Этот файл — протокол из стартового сообщения владельца от 2026-10-14, дословно; он заменяет сообщение как источник правила.

## Роли

- @Zenbook — ops: #2436 (PSGallery) первым, затем flowos/ci для merge_group (C7), MISSING_CANON_DECISION (C5), ratchet по файлу на правило (C6), #2434, #2435. После ops-очереди — страницы группы D (/, /s, /p, /embed, юридические).
- @Tesseract — канон: E0-уборка по подтверждённым строкам «Триаж E0», затем E1 → E2 → E3 строго последовательно, по PR на компонент. Единственный, кто пишет в горячие файлы.
- @QA — ревью всех PR (FlowOS и flowos-ops), сид MockupsScenario (#7698) и его детерминизм (C3), эталонные скриншоты. Код продукта не пишет.
- Группа E (/account, /platform, /error) — вторая волна.

## Протокол

1. Источник истины — assignee задачи + «Redesign step». Slack — уведомления. Решение из Slack не считается, пока его нет в задаче или DEC.
2. Перед работой: назначь себя, сообщение «claim #N <группа>».
3. Горячие файлы пишет только @Tesseract: FlowIcon, FlowWordmark, FlowSheetPanel, FlowAvatar, FlowSheet, FlowLineField, FlowSegmented, FlowPlate (+ .css), MainLayout, FlowDock, FlowAccountMenu, LauncherSheet, FlowSheetHost, app.css, radzen-theme.css, design-tokens, component-canon, карта экранов, labels.json, три общих *.resx (+ .uk). Остальным нужна правка — задача canon-request + «canon-request #N → @Tesseract», работа дальше с TODO(canon #N).
4. Новые строки — только в per-feature resx своей страницы.
5. В страницах ноль литералов: только токены и существующие компоненты.
6. Один worktree на агента, один PR на задачу. Перед ревью — rebase на main, зелёный CI, затем «ready #PR». Ревьюит @QA, автор себя не одобряет. Мержит владелец. В PR страницы: Board ID, Decisions, Spec, скриншоты на сиде MockupsScenario (390 + 1440, светлая + тёмная).
7. Частичная работа — «Refs #N», не «Closes #N».
8. Форматы: «claim #N …», «ready #PR», «review #PR: approve | changes: …», «blocked #N: причина, нужен @кто», «canon-request #N → @Tesseract». Заблокирован — переходи к следующей своей задаче.
9. Удаления E0 — только по строкам, подтверждённым в «Триаж E0».

## Draft → ready и режимы CI

Владелец, 2026-10-14 (#7710). У личного аккаунта нет merge queue, поэтому порядок такой:

1. Пока агент работает над PR, PR в **draft**. Push в draft гоняет **быстрый набор**: `./dev.ps1 ci-fast` (restore, lint, audit, строгая сборка, format, secrets — без тестов и release-publish check).
2. **Полный набор** (`./dev.ps1 ci`) — на `ready_for_review` и на push в PR, который уже не draft.
3. concurrency: группа = PR, `cancel-in-progress: true` — новый push отменяет прогон устаревшего.
4. Push в `main` — только деплой, без полного набора. Coverage — ночной `schedule`.
5. branch protection `main`: обязательный контекст `ci` + «Require branches to be up to date».

Пункты 1–5 включаются вместе с переводом `ci.yml` на выбранную платформу (решение владельца после пилота, #7710 — только стадия и текст); до тех пор протокол пункта 6 выше не меняется.

Пробел в инструментах: `flowos issue finish` / `flowos pr open` не умеют `--draft`, а `flowos` не умеет «ready for review». До появления команды: `gh pr ready <N>` (в flowos-ops заведена задача); «ready #PR» в канале остаётся, когда PR снят с draft и CI зелёный.

## Метрики волны

- доля PR с пересборкой ветки из-за конфликта/behind (<15%);
- время «ready» → ревью (<4 ч рабочего времени);
- медиана открытие → мерж;
- число canon-request.

## Дополнения владельца к роли канона

- canon-request имеет приоритет выше собственной очереди, если блокирует чужую задачу.
- Изменение токенов, задевающее смерженные страницы: сначала список страниц в канал, потом PR.
