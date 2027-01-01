---
slug: space-teachers
title: Як запросити викладача в простір
description: "Як запросити викладача у свій простір: пошук за дисципліною, запрошення, розклад і записи кожного ведучого. І як додати інструкторів."
role: space
section: Простір
route: /practitioner/instructors
state: host-collaborations
minutes: 2
updated: 2026-12-29
related: [create-class, teacher-pages]
steps:
  - title: Відкрийте «Ведучі»
    text: "Меню → ваш простір → «Ведучі». Торкніться «Запросити» біля «Викладачі»."
    selector: "button[name='leader-invite-head']"
    route: /practitioner/instructors
  - title: Знайдіть викладача
    text: "Пошук серед викладачів FlowOS за дисциплінами простору. «Запросити» біля імені надсилає запрошення."
    selector: "input[name='leader-invite-search']"
    route: /practitioner/instructors
    do: "click button[name='leader-invite-head']"
  - title: Відкрийте сторінку ведучого
    text: "Торкніться імені: розклад на тиждень, наступне заняття і скільки людей записано, проведені заняття."
    selector: "[data-testid='leader-card-schedule']"
    route: /practitioner/instructors
    do: "click button[name='leader-open']"
  - title: Інструктори
    text: "«Додати» біля «Інструктори» — окремий список простору."
    selector: "button[name='leader-add-head']"
    route: /practitioner/instructors
---

## Викладач чи інструктор

Викладач — людина з власною сторінкою у FlowOS, якій ви надсилаєте запрошення. Інструкторів простір додає до свого списку сам.
