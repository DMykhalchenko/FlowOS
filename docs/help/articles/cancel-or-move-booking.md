---
slug: cancel-or-move-booking
title: Як скасувати чи перенести свій запис
description: "Як скасувати запис на заняття або перенести його на інше: де побачити, до коли скасування безкоштовне, і що буде з оплатою."
role: learning
section: Запис
route: /me/event/{SlotId}
minutes: 2
updated: 2026-12-27
related: [book-a-class, my-payments]
steps:
  - title: Оберіть день
    text: "Унизу «Календар», далі торкніться дня заняття."
    selector: ".fcal-cell--today"
    route: /calendar
  - title: Відкрийте заняття
    text: "Торкніться заняття, на яке записані."
    selector: "button.cr--clickable, .fcal-ev:has(.fcal-ev-dot--attending):not(.fcal-ev--past)"
    route: /calendar
    do: "?click .fcal-cell:not(.fcal-cell--past):has(.fcal-dot--attending)"
  - title: Перевірте умови
    text: "На занятті написано, до коли скасування безкоштовне. Якщо ви записані, внизу є «Скасувати запис» і «Перенести»."
    selector: "[data-testid='esv-cancel']"
    route: /calendar
    do: "?click .fcal-cell:not(.fcal-cell--past):has(.fcal-dot--attending) ;; click button.cr--clickable, .fcal-ev:has(.fcal-ev-dot--attending):not(.fcal-ev--past)"
---

## Скасувати чи перенести

«Скасувати запис» звільняє місце для черги. «Перенести» пропонує інші заняття. Поточне місце зберігається, доки новий запис не підтверджено; оплата переходить разом із записом. Якщо інших відкритих занять немає, застосунок так і скаже.

## Після терміну

Пізнє скасування чи перенесення списує заняття з абонемента, а сплачені гроші не повертаються. Про це сказано на самому занятті до того, як ви підтвердите.
