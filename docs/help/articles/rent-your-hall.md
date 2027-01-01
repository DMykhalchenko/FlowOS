---
slug: rent-your-hall
title: Як орендувати свій зал
description: "Як здавати свій зал погодинно через FlowOS: ціна за годину, вечірній тариф, правила оренди та підтвердження запитів вручну чи автоматично."
role: space
section: Зали
route: /practitioner/venues
minutes: 3
updated: 2026-12-30
state: host-first-day
overlays: [stand-help-capture]
related: [find-hall, connect-telegram]
steps:
  - title: Відкрийте «Приміщення»
    text: "Меню → ваш простір → «Приміщення». Тут усі зали вашого простору."
    selector: "button.ven-add, .dk-key--create, .fha-cell--create"
    route: /practitioner/venues
  - title: Увімкніть оренду в залі
    text: "Торкніться зали: у блоці «Оренда» увімкніть «Здавати погодинно», вкажіть ціну години та вечора й торкніться «Зберегти». Без Pro в оренду здається один зал; у просторі «Свій розклад» режим стане «Обидва»."
    selector: "[name='ven-rent-switch']"
    route: /practitioner/venues
    do: "click .ven-card-btn"
  - title: Торкніться «Правила оренди»
    text: "Рядок показує, як зараз підтверджуються запити: вручну чи автоматично."
    selector: "button[name='open-rules']"
    route: /practitioner/venues
  - title: Задайте ціну за годину
    text: "Плитка «Година» — ціна за одну годину оренди. Правила діють для всіх залів простору, окремий зал може мати свою ціну."
    selector: "button[name='rules-hour']"
    route: /practitioner/venues
    do: "click button[name='open-rules']"
  - title: Додайте вечірній тариф
    text: "Окрема ціна на вечір і, якщо треба, на вихідні."
    selector: "button[name='rules-evening']"
    route: /practitioner/venues
    do: "click button[name='open-rules']"
  - title: Торкніться «Зберегти»
    text: "Запит на оренду підтверджуєте або відхиляєте в «Актуальне» → «Потребує дії»: торкніться запиту. У шторці видно, скільки занять викладач провів на FlowOS, і є посилання на публічний профіль викладача. Далі «Підтвердити» чи «Відхилити» (відмова просить ще одне підтвердження, години звільняються, викладач бачить у «Події» рядок «Оренду відхилено» і може одразу знайти інший зал). Підтвердити можна й у «Розклад» → «Зали». За автоматичного підтвердження запитів не буде. Що оренда принесла за місяць, видно в «Актуальне» → «Оплати» → «Оренда»: торкніться суми місяця, там години, суми й відвідування по залах і файл CSV."
    selector: "button.ar-key--main[aria-label='Зберегти']"
    route: /practitioner/venues
    do: "click button[name='open-rules']"
---
