---
slug: seek-a-teacher
title: Як знайти викладача для напряму, який ніхто не веде
role: space
section: Попит
route: /admin/demand
minutes: 2
updated: 2026-12-26
state: host-first-day
overlays: [stand-help-capture]
flag: Release.Relationships.SeekTeacher
related: [answer-a-space-request, rent-your-hall]
steps:
  - title: Знайдіть напрям без ведучого в «Попиті»
    text: "У «Попиті» біля напряму, який у вашому просторі ніхто не веде, замість «Створити» стоїть «Шукати викладача». Поки запит відкритий, там написано «Шукаємо викладача · до» і дату."
    selector: "[name=demand-seek-teacher], [data-testid=demand-row]"
    at: /admin/demand
  - title: Опишіть, кого шукаєте
    text: "У листі «Шукаємо викладача» напрям уже вказано. Оберіть, коли (дні й частину дня), формат і «Як працюватимемо», за бажанням додайте, скільки учнів цього хочуть. Запит видно з назвою вашого простору — у застосунку й на публічній сторінці «Простори шукають викладачів»; він діє 30 днів."
    selector: ".sts-body"
    at: /admin/demand
    do: "click [data-testid=demand-row] ;; click button.dgp-key"
  - title: Дивіться, хто відгукнувся
    text: "На сторінці «Ведучі» запит стоїть окремим блоком: «Відгукнулись» і кількість. У кожного — ім’я з посиланням на профіль і «Написати»; можна й запросити викладача до простору."
    selector: "[data-testid=leaders-seek]"
    route: /practitioner/instructors
    at: /practitioner/instructors
  - title: Змініть, подовжте або закрийте запит
    text: "Під блоком — «Змінити», «Подовжити» і «Закрити запит». Через 30 днів запит закривається сам; «Подовжити» продовжує його ще на строк."
    selector: "[name=leaders-seek-renew]"
    route: /practitioner/instructors
    at: /practitioner/instructors
---
Якщо у вашому просторі напрям є в попиті, а викладача на нього немає, відкрийте запит: викладачі цього напряму у вашому місті побачать його й зможуть відгукнутися. Простір бачить, хто відгукнувся, і пише їм сам; грошових умов у запиті немає — їх домовляєтеся в розмові.
