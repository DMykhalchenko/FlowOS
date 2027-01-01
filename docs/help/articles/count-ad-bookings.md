---
slug: count-ad-bookings
title: Як бачити записи з реклами в Meta
role: space
section: Інтеграції
route: /settings?place=space&active=integrations
flag: Release.Integrations.AdsConversions
minutes: 4
updated: 2027-01-01
related: [connect-telegram, find-your-page-in-search]
steps:
  - title: Відкрийте «Інтеграції»
    text: "Меню → ваш простір → «Налаштування» (шестерня біля назви) → «Інтеграції»."
    selector: "a.sgl-item[href*='active=integrations']"
    route: /settings?place=space
    at: /settings?place=space
  - title: Торкніться «Конверсії реклами»
    text: "Рядок стоїть у групі «Інші підключення». Його бачать власник і адміністратор простору."
    selector: "button[name='ads-conversions-row']"
    route: /settings?place=space&active=integrations
  - title: Вставте ID набору даних і токен
    text: "Їх беруть у Meta: Events Manager → ваш набір даних → налаштування → Conversions API → створити токен доступу. Коротка підказка «Де це взяти» є в цьому ж вікні. Токен нікому не надсилайте: вставте його тут самі."
    selector: "input[name='ads-dataset-id']"
    route: /settings?place=space&active=integrations
    do: "click button[name='ads-conversions-row']"
  - title: Прочитайте умови й торкніться «Підключити»
    text: "Підключаючи, ви доручаєте FlowOS передавати дані у ваш акаунт Meta й відповідаєте за їх використання. Якщо Meta не прийме токен, вікно про це скаже."
    selector: "button.ar-key[aria-label='Підключити']"
    route: /settings?place=space&active=integrations
    do: "click button[name='ads-conversions-row']"
---

## Що побачить Meta

Два види подій: запис на заняття (`Schedule`) і покупка абонемента (`Purchase`) із сумою. Імені, телефону, пошти й назви заняття серед них немає. Коли Meta прийняла останню подію, видно у вікні «Конверсії реклами»: «Остання подія».

## Чому подій менше, ніж записів

- Рахуються лише люди, які прийшли з вашої реклами у Facebook чи Instagram і натиснули «Дозволити».
- Дозвіл діє 7 днів. Запис, зроблений пізніше, у Meta не потрапить.
- Записи, які зробили ви самі чи ваша команда, не передаються.
- Покупка передається, коли надійшли гроші.

## Якщо ви викладач без простору

Той самий рядок є у вас: Меню → «Налаштування» викладання → «Конверсії реклами». Передаються записи на ваші власні заняття й покупки подарункових абонементів.

## Як вимкнути

У тому ж вікні торкніться «Відключити». Передавання припиниться одразу, токен видалиться з FlowOS. Передане раніше залишиться в Meta.
