---
slug: pay-by-link
title: Як оплатити за посиланням
role: learning
section: Оплата
route: /b/{token}
minutes: 1
updated: 2026-11-09
related: [book-a-class, accept-payment]
steps:
  - title: Відкрийте своє посилання на запис
    text: "Студія надсилає його в повідомленні. Воно особисте: ділитися ним не треба."
    selector: ".bkl-shell"
    at: /b/{env:FLOWOS_E2E_BOOKING_TOKEN}
  - title: Знайдіть рядок «До сплати»
    text: "У ньому сума й підказка «оплата карткою». Якщо рядка немає, студія приймає оплату на місці."
    selector: ".bkl-row--act"
    at: /b/{env:FLOWOS_E2E_BOOKING_TOKEN}
  - title: Торкніться «Оплатити карткою»
    text: "Це створює платіж на цю суму. Нічого не списується, доки ви не підтвердите в банку."
    selector: ".bkl-act"
    at: /b/{env:FLOWOS_E2E_BOOKING_TOKEN}
  - title: Сплатіть на сторінці банку
    text: "Торкніться «Сплатити» — відкриється сторінка monobank або LiqPay. Після оплати ви повернетеся на ту саму сторінку, і рядок стане «Оплачено»."
    selector: ".bkl-cta"
    at: /b/{env:FLOWOS_E2E_BOOKING_TOKEN}
    do: "click .bkl-act"
---
