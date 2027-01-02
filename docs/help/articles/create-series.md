---
slug: create-series
title: Як створити серію занять
description: "Як створити серію занять на кілька тижнів: оберіть дні тижня й термін, приберіть свята та відпустку одним дотиком — і серія вже в календарі."
role: teaching
section: Розклад
route: /calendar
minutes: 1
updated: 2027-01-02
state: host-first-day
related: [create-class]
steps:
  - title: Відкрийте «Календар» і торкніться «+» на дні
    text: "«+» є на сьогодні й на днях попереду. Новий запис одразу стане на цей день."
    selector: ".fcal-byday-add, .fha-cell--create"
    route: /calendar
  - title: Оберіть дні тижня й термін
    text: "Ведете від себе, без студії? Спершу натисніть «Усі налаштування». Наприклад, пн і ср, 6 тижнів. Календар під ними одразу показує кожне заняття."
    selector: ".wzdy-pills"
    route: /admin/schedule/new
    do: "?click .eqf-all ;; click .wzt-part ;; ?click .wzp-pill ;; ?click .op-sheet-trigger:has-text('Оберіть дисципліну') ;; ?click .op-sheet-opt button ;; ?click .op-pop-opt ;; click .ar-key--main ;; fill input[name='wzt-title'] = Ранкова практика ;; key Tab ;; click .ar-key--main"
  - title: Приберіть зайві дні одним дотиком
    text: "Свято чи відпустка — торкніться дня в календарі. Число занять під ним оновиться."
    selector: ".wzdy-cal"
    route: /admin/schedule/new
    do: "?click .eqf-all ;; click .wzt-part ;; ?click .wzp-pill ;; ?click .op-sheet-trigger:has-text('Оберіть дисципліну') ;; ?click .op-sheet-opt button ;; ?click .op-pop-opt ;; click .ar-key--main ;; fill input[name='wzt-title'] = Ранкова практика ;; key Tab ;; click .ar-key--main"
  - title: Торкніться «Далі» й перевірте
    text: "На останньому кроці — «Створити заняття». Серія з’явиться в календарі одразу."
    selector: ".ar-key--main"
    route: /admin/schedule/new
---
