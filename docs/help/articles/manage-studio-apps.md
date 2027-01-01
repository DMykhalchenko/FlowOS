---
slug: manage-studio-apps
title: Застосунки простору — що їм дозволено і як відкликати доступ
description: "Як перевірити, до чого мають доступ застосунки, підключені до простору: розклад, записи, дані учнів. І як одразу відкликати дозвіл."
role: space
section: Інтеграції
route: /admin/apps
state: host-first-day
overlays: [stand-help-capture]
minutes: 2
updated: 2026-12-16
related: [connect-telegram]
steps:
  - title: Відкрийте «Застосунки»
    text: "Меню → ваш простір → «Налаштування» (шестерня біля назви) → «Інтеграції» → «Застосунки». Тут ті застосунки, яким ви дозволили доступ до простору, і скільки подій їм не вдалося доставити."
    selector: "a[name='studio-apps-row']"
    route: /settings?place=space&active=integrations
    at: /settings?place=space&active=integrations
  - title: Відкрийте застосунок
    text: "Побачите, що саме йому дозволено — розклад, записи, відвідування, дані учнів — і події, яких він не отримав."
    selector: "a[name='studio-app-open']"
    route: /admin/apps
  - title: Скаржтеся або відкликайте
    text: "«Поскаржитися» надсилає опис команді FlowOS. «Відкликати дозвіл» одразу закриває доступ: ключ застосунку перестає працювати, нові події йому не надсилаємо."
    selector: "button.sas-revoke-open"
    route: /admin/apps
    do: "click a[name='studio-app-open']"
---
Застосунками простору керує його власник або адміністратор. Щоб повернути доступ, застосунок просить дозвіл ще раз.
