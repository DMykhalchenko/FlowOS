---
slug: find-your-page-in-search
title: Як зробити свою сторінку видимою в пошуку
role: space
section: Простір
route: /settings?active=space-profile
minutes: 2
updated: 2026-12-03
related: [rent-your-hall, create-class]
steps:
  - title: Відкрийте «Профіль і сторінка»
    text: "Меню → «Налаштування» простору → «Профіль і сторінка». Під карткою перегляду стоїть рядок «Видимість у пошуку» і скільки пунктів уже готово. Коротший шлях: поки не все готово, у «Меню» біля назви простору стоїть «Профіль · N з 8 ›» — він одразу відкриває цей перелік. Те саме нагадування стоїть в «Актуальне» → «Потребує дії»: «Профіль · назва простору · N з 8 · Заповнити»; у переліку, відкритому з нього, «Більше не нагадувати» прибирає цей рядок назавжди."
    selector: "[data-testid='visibility-row']"
    route: /settings?active=space-profile
  - title: Торкніться «Видимість у пошуку»
    text: "Відкриється перелік із восьми речей, які бачать Google і каталог: головне фото, опис, адреса з точкою на мапі, телефон, напрями, заняття на два тижні, посилання на Google Maps і адреса сторінки."
    selector: "[data-testid='visibility-sheet']"
    route: /settings?active=space-profile
    do: "click [data-testid='visibility-row']"
  - title: Торкніться «Додати» біля порожнього пункту
    text: "Зелена галочка — пункт уже на сторінці. Порожнє коло — чого ще немає; «Додати ›» відкриває місце, де це виправити. Коли готово 8 з 8, лічильник стає зеленим."
    selector: "[data-item] .vcs-fix"
    route: /settings?active=space-profile
    do: "click [data-testid='visibility-row']"
---
