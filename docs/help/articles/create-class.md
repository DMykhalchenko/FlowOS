---
slug: create-class
title: Як створити заняття
role: teaching
section: Розклад
route: /admin/schedule/new
minutes: 3
updated: 2026-12-11
related: [create-series, invite-student, accept-payment]
steps:
  - title: Розкажіть, що за заняття
    text: "Оберіть тип, дисципліну й назву. Опис і «що взяти з собою» можна додати пізніше."
    selector: ".wzt"
    route: /admin/schedule/new
  - title: Оберіть дні й час
    text: "Одне заняття — один день у календарі. Кілька днів тижня — серія, про неї окрема стаття."
    selector: ".wzdy-cal"
    route: /admin/schedule/new
    do: "click .op-sheet-trigger:has-text('Оберіть дисципліну') ;; ?click .op-sheet-opt button ;; ?click .op-pop-opt ;; fill input[name='wzt-title'] = Ранкова практика ;; key Tab ;; click .ar-key--main"
  - title: Вкажіть, де заняття
    text: "Офлайн у залі, онлайн за посиланням або те й інше разом."
    selector: ".wzd"
    route: /admin/schedule/new
    do: "click .op-sheet-trigger:has-text('Оберіть дисципліну') ;; ?click .op-sheet-opt button ;; ?click .op-pop-opt ;; fill input[name='wzt-title'] = Ранкова практика ;; key Tab ;; click .ar-key--main ;; click .ar-key--main"
  - title: Задайте місця й ціну
    text: "Скільки місць, скільки коштує заняття і як платять: наперед чи на місці. Якщо хочете, щоб заняття скасувалося само, коли записів мало, увімкніть «Скасувати, якщо мало записів» і оберіть мінімум та за скільки годин до початку це перевіряти — записаним повернемо оплату й напишемо чому. Початкові значення для нових занять можна задати раз і назавжди в налаштуваннях простору, «Заняття й політики» → «Мало записів»."
    selector: ".wzo"
    route: /admin/schedule/new
    do: "click .op-sheet-trigger:has-text('Оберіть дисципліну') ;; ?click .op-sheet-opt button ;; ?click .op-pop-opt ;; fill input[name='wzt-title'] = Ранкова практика ;; key Tab ;; click .ar-key--main ;; click .ar-key--main ;; click .ar-key--main"
---
Створення заняття — майстер із п’яти кроків: що, коли, де, хто й скільки, перевірка. «Чернетка» зберігає заняття без публікації; «Створити заняття» на останньому кроці одразу ставить його в розклад.

Якщо учень попросив про заняття, натисніть «Створити заняття» в його запиті. Майстер відкриється з днем, часом, форматом і дисципліною із запиту. Для індивідуального заняття на кроці «Хто й скільки» буде рядок «Для кого» з іменем учня: він отримає запис, щойно ви опублікуєте заняття, а запит позначиться відповіддю.
