---
slug: sell-teacher-abonement
title: Як продати абонемент своєму учневі
description: "Як викладачу продавати власні абонементи: кількість занять, строк і ціна, продаж з картки учня й оплата готівкою чи терміналом."
role: teaching
section: Гроші
route: /practitioner/packages
minutes: 3
updated: 2026-12-27
state: teacher-solo-regular-cycle
flag: Release.Memberships.TeacherSales
related: [accept-payment, sell-membership]
steps:
  - title: Створіть свій абонемент
    text: "Меню → «Викладання» → «Виплати» → «Мої абонементи» → «Новий абонемент». Назва, кількість занять, строк і ціна. Такі абонементи бачите лише ви і ваші учні: абонементи простору сюди не потрапляють, а ваші — у простір."
    selector: "[data-testid=teacher-plan-new], button[aria-label='Новий абонемент'], button:has-text('Новий абонемент')"
    route: /practitioner/packages
  - title: Відкрийте картку учня й торкніться «Продати абонемент»
    text: "«Учні» → учень → «Продати абонемент». Оберіть абонемент і день початку; сьогодні стоїть за замовчуванням."
    selector: "[data-testid=my-student-card-sell]"
    route: /practitioner/students
    do: "click [data-testid=my-student-open]"
  - title: Торкніться «Продати»
    text: "Продаж з’являється в «Оплатах» зі станом «очікує». Абонемент учень отримає, щойно ви приймете оплату. Якщо оплату не підключено, у вікні є рядок «Підключити оплату» — «Продати» працює і без нього, оплату тоді приймаєте на місці."
    selector: "button.ar-key:has-text('Продати'), button.fpa-key:has-text('Продати')"
    route: /practitioner/students
    do: "click [data-testid=my-student-open] ;; click [data-testid=my-student-card-sell]"
  - title: Прийміть оплату в «Оплатах»
    text: "Відкрийте продаж, оберіть «Готівка» чи «Термінал» і підтвердьте. Або «Скасувати продаж», якщо учень передумав. Після оплати абонемент з’являється в учня, а в його картці — рядок «Абонемент» із залишком занять. Відмітка «був» на вашому занятті списує з нього один візит."
    selector: "[data-testid=teacher-sale-method]"
    route: /me/feed?group=payments
    do: "click button:has-text('Прийняти')"
---
