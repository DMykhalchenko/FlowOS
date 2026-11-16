---
slug: book-a-class
title: Як записатися на заняття
role: learning
section: Запис
route: /s/{slug}/classes
minutes: 2
updated: 2026-11-09
related: [pay-by-link]
steps:
  - title: Відкрийте розклад студії
    text: "Біля кожного заняття — його ціна або «безкоштовно». Торкніться її, щоб записатися."
    selector: ".pcr-chip"
    at: /s/demo-stand/classes
  - title: Оберіть спосіб оплати
    text: "Разово, на місці чи за абонементом — залежно від того, що дозволяє студія. Якщо заняття безкоштовне, цей крок буде пропущено."
    selector: ".bk-pay-ways"
    route: /s/{slug}/classes
    at: /s/demo-stand/classes
    do: "click .pcr-chip"
  - title: Підтвердіть запис
    text: "Торкніться «Записатися». Якщо ви без акаунта, спершу введіть ім’я та телефон, а потім код із SMS. На код є три спроби; «Надіслати ще раз» стає доступним через хвилину."
    selector: ".bk-confirm-btn"
    route: /s/{slug}/classes
    at: /s/demo-stand/classes
    do: "click .pcr-chip"
---
Запис на заняття працює однаково з телефона й комп’ютера, з акаунтом і без нього.
