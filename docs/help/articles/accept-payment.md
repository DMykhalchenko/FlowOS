---
slug: accept-payment
title: Як прийняти оплату
role: space
section: Гроші
route: /me/feed?group=payments
minutes: 2
updated: 2026-11-09
state: host-debts-and-refunds
related: [pay-by-link, sell-membership, create-class]
steps:
  - title: Відкрийте «Оплати»
    text: "Меню → ваш простір → «Оплати». Тут усі платежі: ті, що чекають підтвердження, і вже отримані."
    selector: ".fgb-tab:has-text('Оплати')"
    route: /me/feed?group=payments
  - title: Торкніться «Записати платіж»
    text: "Для готівки, терміналу чи переказу, який ви вже отримали. На телефоні ключ у кнопці «Дії»."
    selector: ".dka-key--create, .fha-cell--create"
    route: /me/feed?group=payments
    do: "?click .dk-key--actions"
  - title: Оберіть спосіб, клієнта й суму
    text: "«Готівка», «Термінал» або «Онлайн». Клієнта можна не вказувати, якщо платіж за подію. Якщо простір не приймає готівку (Налаштування → Оплата → «Готівка»), цей спосіб недоступний."
    selector: ".rps-methods"
    route: /me/feed?group=payments
    do: "?click .dk-key--actions ;; click .dka-key--create, .fha-cell--create"
  - title: Торкніться «Зафіксувати»
    text: "Платіж потрапить у список і до обліку. Щоб послати клієнтові посилання на оплату, є окремий ключ «Надіслати посилання»."
    selector: "button.ar-key--main[aria-label='Зафіксувати']"
    route: /me/feed?group=payments
    do: "?click .dk-key--actions ;; click .dka-key--create, .fha-cell--create"
---
