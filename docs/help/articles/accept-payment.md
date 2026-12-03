---
slug: accept-payment
title: Як прийняти оплату
role: space
section: Гроші
route: /me/feed?group=payments
minutes: 2
updated: 2026-12-03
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

## Коли заплатили лише частину

Якщо людина заплатила частину, а решту ви брати не будете, відкрийте борг в «Оплатах» або рядок у «Потребує дії» й торкніться «Списати». FlowOS покаже, скільки ще винні і з якої суми. «Списати …» на наступному кроці закриває борг: решта вважатиметься сплаченою, і борг зникне з усіх списків. Уже сплачене лишається, нових грошей не записується. Списати не вийде, поки оплата ще в дорозі, наприклад клієнт саме платить карткою. Якщо не заплатили нічого, ключ інший: «Скасувати борг».
