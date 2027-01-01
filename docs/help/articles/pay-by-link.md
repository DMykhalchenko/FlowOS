---
slug: pay-by-link
title: Як оплатити за посиланням
description: "Як оплатити запис на заняття карткою за посиланням від студії: сума, сторінка monobank або LiqPay і стан «Оплачено» після оплати."
role: learning
section: Оплата
route: /b/{token}
minutes: 1
updated: 2026-11-09
state: student-payments
related: [book-a-class, accept-payment]
steps:
  - title: Відкрийте своє посилання на запис
    text: "Студія надсилає його в повідомленні. Воно особисте: ділитися ним не треба."
    selector: ".bkl-shell"
    at: /b/{stand:booking-link:demo-pays}
  - title: Знайдіть рядок «До сплати»
    text: "У ньому сума й підказка «оплата карткою». Якщо рядка немає, студія приймає оплату на місці."
    selector: ".bkl-row--act"
    at: /b/{stand:booking-link:demo-pays}
  - title: Торкніться «Оплатити карткою»
    text: "Це створює платіж на цю суму. Нічого не списується, доки ви не підтвердите в банку."
    selector: ".bkl-act"
    at: /b/{stand:booking-link:demo-pays}
  - title: Сплатіть на сторінці банку
    text: "Торкніться «Сплатити» — відкриється сторінка monobank або LiqPay. Після оплати ви повернетеся на ту саму сторінку, і рядок стане «Оплачено»."
    selector: ".bkl-cta"
    at: /b/{stand:booking-link:demo-pays}
    do: "click .bkl-act"
---
