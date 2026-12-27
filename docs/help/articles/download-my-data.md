---
slug: download-my-data
title: Як завантажити копію своїх даних
role: learning
section: Приватність
route: /settings?active=privacy
minutes: 1
updated: 2026-12-27
related: [student-contacts]
steps:
  - title: Відкрийте «Приватність»
    text: "У «Налаштуваннях» відкрийте «Приватність», розділ «Дані»."
    selector: ".prv-item--export"
  - title: Торкніться «Завантажити копію даних»
    text: "Відкриється запитання: ми зберемо копію ваших персональних даних у файл. Торкніться «Так, запросити копію»."
    selector: ".prv-item--export"
  - title: Завантажте готовий файл
    text: "Коли файл буде готовий, він з’явиться тут із ключем «Завантажити». Пошта для цього не потрібна: працює для будь-якого входу, зокрема за телефоном чи Telegram."
    selector: "[data-testid=privacy-export-download]"
    do: "?click .prv-item--export ;; ?click button:has-text('Так, запросити копію')"
---
Якщо на вашому обліковому записі є підтверджена пошта, ми надішлемо на неї ще й посилання на файл. Інакше файл чекає лише тут.
