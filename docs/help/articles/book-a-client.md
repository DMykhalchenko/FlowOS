---
slug: book-a-client
title: Як записати учня на заняття
description: "Як простору записати учня на заняття, якщо він зателефонував чи написав у чат: знайдіть учня, позначте заняття й створіть запис."
role: space
section: Учні
route: /admin/bookings/new
minutes: 2
updated: 2026-12-25
related: [manage-students, accept-payment]
steps:
  - title: Знайдіть учня
    text: "Почніть вводити імʼя в полі «Пошук». З картки учня в «Учнях» те саме відкриває «Записати»."
    selector: "input[name='client-picker-search']"
    route: /admin/bookings/new
  - title: Позначте заняття
    text: "Під «Подія» торкніться потрібного заняття."
    selector: "button.fep-result-btn"
    route: /admin/bookings/new
  - title: Створіть запис
    text: "Торкніться «Створити»."
    selector: "button.ar-key:has-text('Створити'), button.fpa-key:has-text('Створити')"
    route: /admin/bookings/new
---

## Коли це потрібно

Коли людина записалася телефоном чи в чаті, а не сама в застосунку. Заняття, яке вже почалося, так записати не можна.
