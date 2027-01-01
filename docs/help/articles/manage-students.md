---
slug: manage-students
title: Як додати учня й переглянути список
description: "Як вести список учнів студії: хто ходить, хто новий і хто зник. Додайте учня за імʼям і контактом або перенесіть кількох із файлу."
role: space
section: Учні
route: /admin/crm
minutes: 2
updated: 2026-12-27
related: [invite-student, student-contacts, export-google-contacts]
steps:
  - title: Відкрийте «Учні»
    text: "Меню → ваш простір → «Учні» (якщо відкрився список — ще раз «Учні»): хто ходить, хто новий і хто зник."
    selector: "button.cs-stat--walking, button.fgb-tab:has-text('Ходять')"
    route: /admin/crm
  - title: Додайте учня
    text: "«Додати учня»: імʼя, за бажанням прізвище."
    selector: "input[name='student-first-name']"
    route: /admin/crm/new
  - title: Вкажіть контакт
    text: "Телефон або email, потім «Додати». Учень буде у списку; запросити в FlowOS можна й пізніше."
    selector: "input[name='student-contact']"
    route: /admin/crm/new
---

## Згода

Згоду учня на обробку даних простір фіксує від його імені під час створення, тож спершу отримайте її в учня.

## Багато людей одразу

У тому ж вікні є «Додати кількох — з файлу».
