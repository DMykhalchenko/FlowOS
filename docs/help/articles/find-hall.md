---
slug: find-hall
title: Як знайти зал на годину
description: "Як викладачу знайти й забронювати зал погодинно: дата й час, від 1 до 8 годин, район і відстань. Ціна за годину — біля кожного залу."
role: teaching
section: Зали
route: /practitioner/find-hall
minutes: 2
updated: 2026-12-18
state: host-first-day
overlays: [host-collaborations, stand-help-capture]
related: [rent-your-hall, create-class]
steps:
  - title: Вкажіть, коли
    text: "Дата (до 14 днів уперед) і час початку."
    selector: "button[name='fh-open-when']"
    route: /practitioner/find-hall
  - title: Вкажіть, на скільки
    text: "Від 1 до 8 годин."
    selector: "button[name='fh-open-duration']"
    route: /practitioner/find-hall
  - title: Вкажіть, де
    text: "Район чи адреса й відстань. Доки не обрано район, зали не показуються."
    selector: "button[name='fh-open-where']"
    route: /practitioner/find-hall
  - title: Оберіть зал і торкніться «Забронювати»
    text: "Праворуч від залу — ціна за годину. Якщо власник підтверджує вручну, ви побачите «Запит надіслано», а після підтвердження — подію «Оренду підтверджено», з якої створюється заняття («Створити заняття»). Якщо автоматично — «Зал заброньовано», і перемикач «Одразу створити заняття» відразу відкриває нове заняття в цьому залі."
    selector: "button.fh-item-btn"
    route: /practitioner/find-hall
    do: "click button[name='fh-open-where'] ;; fill input#fh-where = Київ ;; click .fh-opt ;; click input#fh-where ;; key Escape ;; click .fh-summary"
---
Шукати зал можуть викладачі з профілем. Оплата залу — напряму його власнику, не через FlowOS.

Скасувати бронь можна, поки її час не почався: «Скасувати оренду» на аркуші щойно заброньованого залу або в «Просторах» → «Оренда приміщень» на своїй броні. Перед підтвердженням видно, чи минуло безкоштовне скасування і скільки залишиться до сплати. Якщо в цьому часі є ваше заняття, його можна скасувати або перенести онлайн — тоді записи збережуться.
