---
slug: connect-telegram
title: Як підключити Telegram
description: "Як підключити Telegram-бота студії до FlowOS: створити бота в @BotFather, вставити токен і додати канали чи групи."
role: space
section: Інтеграції
route: /settings?place=space&active=integrations
minutes: 2
updated: 2026-12-31
related: [rent-your-hall, invite-student]
steps:
  - title: Відкрийте «Інтеграції»
    text: "Меню → ваш простір → «Налаштування» (шестерня біля назви) → «Інтеграції»."
    selector: "a.sgl-item[href*='active=integrations']"
    route: /settings?place=space
    at: /settings?place=space
  - title: Торкніться «Підключити» біля Telegram-бота
    text: "Бота створюють у Telegram через @BotFather. Він потрібен, щоб надсилати учням повідомлення від імені простору."
    selector: "button[name='telegram-connect']"
    route: /settings?place=space&active=integrations
  - title: Вставте токен бота
    text: "Токен дає @BotFather після команди /newbot. Підказка «Як отримати токен» — у цьому ж вікні."
    selector: "input[name='telegram-bot-token']"
    route: /settings?place=space&active=integrations
    do: "click button[name='telegram-connect']"
  - title: Торкніться «Підключити»
    text: "Рядок стане «підключено» з іменем бота. Канали й групи додають там само: «+ Додати канал»."
    selector: "button.ar-key[aria-label='Підключити']"
    route: /settings?place=space&active=integrations
    do: "click button[name='telegram-connect']"
---
Це бот простору (для власника простору). Свій особистий Telegram підключають в «Налаштування» → «Безпека».
