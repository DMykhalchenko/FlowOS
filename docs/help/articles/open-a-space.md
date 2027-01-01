---
slug: open-a-space
title: Як відкрити свій простір
description: "Як додати свій простір у FlowOS: тип приміщення і хто проводить заняття — оренда погодинно, свій розклад або і те, і те."
role: learning
section: Профіль
route: /onboarding/host
state: student-new
minutes: 2
updated: 2026-12-25
related: [rent-your-hall, create-class, find-your-page-in-search]
steps:
  - title: Почніть нове приміщення
    text: "На екрані «Вітаємо» оберіть «Додати своє приміщення»."
    selector: "a.asr[href='/onboarding/host']"
    route: /activate
  - title: Оберіть тип приміщення
    text: "Крок 1 з 5. Спершу тип, наприклад «Студія»."
    selector: "button.op-sheet-trigger"
    route: /onboarding/host
  - title: Хто проводить заняття
    text: "«Оренда погодинно» — викладачі самі бронюють години залу. «Свій розклад» — заняття веде простір. «Обидва» — і те, і те. Далі «Далі»."
    selector: "button.seg-item:has-text('Обидва')"
    route: /onboarding/host
---

## Чого тут не треба

Онлайн — це формат заняття, його обирає викладач. Для виїзного заняття простір не потрібен.
