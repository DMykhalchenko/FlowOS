---
slug: sell-membership
title: Як продати абонемент
description: "Як продати абонемент учневі студії: оберіть учня й вид абонемента або задайте свої умови — і візьміть оплату карткою за посиланням."
role: space
section: Гроші
route: /me/feed?group=memberships
minutes: 2
updated: 2026-12-26
state: host-membership-consumption
related: [accept-payment, invite-student]
steps:
  - title: Торкніться «Новий абонемент»
    text: "Меню → ваш простір → «Гроші» → «Абонементи». Види абонементів (з ціною) спершу створюють у налаштуваннях простору."
    selector: ".fha-cell--create, .dk-key--create"
    route: /me/feed?group=memberships
  - title: Оберіть учня
    text: "Почніть вводити ім’я — з’явиться список."
    selector: "input[name='client-picker-search']"
    route: /me/feed?group=memberships
    at: /me/feed?group=memberships&issue=true
  - title: Оберіть вид абонемента
    text: "Вид уже має кількість занять, строк, паузу й ціну — вони копіюються в абонемент учня. Потрібні інші умови — «Свій варіант»: він діє лише для цього учня і не створює вид."
    selector: ".mis-opt"
    route: /me/feed?group=memberships
    at: /me/feed?group=memberships&issue=true
  - title: Торкніться «Видати»
    text: "Абонемент з’явиться в списку. Якщо ввімкнено «Взяти оплату», далі відкриється посилання на оплату карткою."
    selector: "button.ar-key--main[aria-label='Видати']"
    route: /me/feed?group=memberships
    at: /me/feed?group=memberships&issue=true
    do: "click .mis-opt"
---
