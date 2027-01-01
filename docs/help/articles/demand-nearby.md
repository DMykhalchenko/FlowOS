---
slug: demand-nearby
title: Як побачити, що шукають поруч, і зібрати запити
description: "Як викладачу побачити, яких занять шукають у його місті й онлайн, зібрати запити учнів за посиланням чи QR і створити заняття під попит."
role: teaching
section: Простір
route: /practitioner/demand
minutes: 2
updated: 2026-12-26
state: host-first-day
overlays: [stand-help-capture]
flag: Release.Relationships.Seek
related: [seek-a-class]
steps:
  - title: Поділіться своєю формою
    text: "Меню → Викладання → «Попит поруч». Угорі — «Ваша форма запиту»: «Поділитися» надсилає посилання, «QR» показує код. За ним учні залишають запит саме вам."
    selector: "[data-testid='teacher-demand-form']"
    route: /practitioner/demand
    at: /practitioner/demand
  - title: Подивіться, що шукають поруч
    text: "Спершу — ваші напрями у вашому місті та онлайн; «Усі напрями» показує решту. Показуємо лише групи від 3 людей, без імен."
    selector: ".tdn-chips"
    route: /practitioner/demand
    at: /practitioner/demand
  - title: Створіть заняття під запит
    text: "«Створити» біля групи відкриває майстер заняття з напрямом, днями, часом і форматом цієї групи — усе можна змінити."
    selector: ".tdn-pill"
    route: /practitioner/demand
    at: /practitioner/demand
---
«Попит поруч» показує викладачу, яких занять бракує учням у його місті й онлайн. Імен і телефонів там немає: тільки напрям, дні, частина дня, формат і скільки людей.

Щоб бачити попит, укажіть у профілі місто й напрями. Якщо вашого міста немає в нашому списку, ми скажемо про це й покажемо групи з усіх міст.
