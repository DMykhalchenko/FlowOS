---
slug: sell-membership
title: Як продати абонемент
role: space
section: Гроші
route: /me/feed?group=memberships
minutes: 2
updated: 2026-11-09
related: [accept-payment, invite-student]
steps:
  - title: Торкніться «Новий абонемент»
    text: "Меню → ваш простір → «Абонементи». Виду абонемента (з ціною) спершу створюють у налаштуваннях простору."
    selector: ".fha-cell--create, .dk-key--actions"
    route: /me/feed?group=memberships
  - title: Оберіть учня
    text: "Почніть вводити ім’я — з’явиться список. Якщо відкрити абонемент із картки учня, його вже вибрано."
    selector: "input[name='client-picker-search']"
    route: /admin/memberships/new
  - title: Заповніть назву, тип і строк
    text: "«Кількість занять» (скільки відвідувань) або «Безліміт», і дати «Діє з» та «Діє до»."
    selector: "input[name='membership-plan-name']"
    route: /admin/memberships/new
  - title: Торкніться «Створити»
    text: "Абонемент з’явиться в списку, і учень зможе ходити за ним."
    selector: "button.ar-key[aria-label='Створити']"
    route: /admin/memberships/new
---
