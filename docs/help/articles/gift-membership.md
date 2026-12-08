---
slug: gift-membership
title: Як подарувати абонемент і активувати подарунок
role: learning
section: Абонементи
route: /s/{slug}/buy/{planId}
minutes: 2
updated: 2026-12-08
flag: Release.Memberships.Gift
state: student-payments
related: [my-payments, book-a-class]
steps:
  - title: Відкрийте абонемент на сторінці простору
    text: "Відкрийте «Абонементи» на сторінці простору й торкніться того, який хочете подарувати. Подарунком продаються лише ті, де простір це дозволив."
    selector: "a[href*='/buy/']"
    route: /s/{slug}
    at: /s/demo-pays
    do: "?click a.pub-desk-tab:has-text('Абонементи') ;; ?click .sh-phone a[href$='sheet=plans']"
  - title: Оберіть «У подарунок»
    text: "Угорі сторінки — «Для кого абонемент»: «Собі» або «У подарунок»."
    selector: ".mp-tabs"
    route: /s/{slug}
    at: /s/demo-pays
    do: "?click a.pub-desk-tab:has-text('Абонементи') ;; ?click .sh-phone a[href$='sheet=plans'] ;; click a[href*='/buy/']"
  - title: Впишіть, кому, і оплатіть
    text: "Імʼя буде на подарунку; побажання — за бажанням. Оплата карткою. Нижче видно, до якого дня подарунок дійсний."
    selector: "input[name='gift-recipient']"
    route: /s/{slug}
    at: /s/demo-pays
    do: "?click a.pub-desk-tab:has-text('Абонементи') ;; ?click .sh-phone a[href$='sheet=plans'] ;; click a[href*='/buy/'] ;; click .mp-tabs button:has-text('У подарунок')"
  - title: Надішліть посилання
    text: "Коли банк підтвердив оплату, сторінка показує «Подарунок готовий»: посиланням можна поділитися або показати QR. Пізніше подарунок і його стан — у «Мої оплати»."
    selector: ".mp-row"
    route: /me/payments
---
**Отримувачу:** відкрийте посилання, увійдіть (або створіть акаунт за номером телефону) і торкніться «Активувати» — абонемент стане вашим, а його строк почнеться з цього дня. Той, хто подарував, дізнається про активацію.

Посилання відкриває подарунок кожному, хто його має, тож надсилайте його лише отримувачу. Якщо подарунок не активувати до вказаного дня, він перестає діяти, а гроші простір повертає тому, хто платив.
