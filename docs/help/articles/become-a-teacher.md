---
slug: become-a-teacher
title: Як відкрити свою сторінку викладача
description: "Як створити сторінку викладача у FlowOS: що ви викладаєте, адреса сторінки й місто. Три поля — і можна додавати перше заняття."
role: learning
section: Профіль
route: /activate
state: student-new
minutes: 2
updated: 2026-12-27
related: [create-class, teacher-pages]
steps:
  - title: Оберіть «Стати викладачем»
    text: "На екрані «Вітаємо» (або через Меню → «Створити») торкніться «Стати викладачем»."
    selector: "button.asr:has-text('Стати викладачем')"
    route: /activate
  - title: Заповніть три поля
    text: "Що викладаєте, адреса публічної сторінки (flowos.in.ua/p/…) і де."
    selector: "button.bt-row"
    route: /activate
    do: "click button.asr:has-text('Стати викладачем')"
  - title: Підтвердьте
    text: "Торкніться «Стати викладачем» унизу — у вас є сторінка викладача."
    selector: "button.ar-key:has-text('Стати викладачем'), button.bt-confirm"
    route: /activate
    do: "click button.asr:has-text('Стати викладачем')"
---

## Далі

Додайте фото й кілька слів про себе в «Налаштуваннях» → профіль викладача та створіть перше заняття.
