---
slug: invite-student
title: Як запросити учня
description: "Як викладачу запросити учня у FlowOS: достатньо імені й телефону або email. Посилання чи QR діє 14 днів, надіслати його можна будь-де."
role: teaching
section: Учні
route: /practitioner/students
minutes: 1
updated: 2026-11-09
related: [create-class, accept-payment]
steps:
  - title: Торкніться «Запросити учня»
    text: "Він у списку «Мої учні»: меню → «Викладання» → «Мої учні». На телефоні — ключ «Запросити» внизу."
    selector: "a.ts-invite--desk, a.ts-invite, button.ar-key--main[aria-label='Запросити']"
    route: /practitioner/students
  - title: Вкажіть, кого запрошуєте
    text: "Ім’я й телефон або email — вистачить одного з двох. Прізвище необов’язкове."
    selector: "input[name='student-contact']"
    route: /practitioner/students
    at: /practitioner/students?add=true
  - title: Торкніться «Запросити»
    text: "Побачите QR і посилання, що діє 14 днів. FlowOS нічого не надсилає сам: поділіться посиланням у своєму месенджері, SMS чи email."
    selector: "button.ar-key--main[aria-label='Запросити']"
    route: /practitioner/students
    at: /practitioner/students?add=true
---
