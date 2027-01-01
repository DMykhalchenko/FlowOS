---
slug: sign-in-ways
title: Як увійти у FlowOS: телефон, Face ID та інші способи
description: "Як увійти у FlowOS: код на телефон, Google, Facebook, Telegram, e-mail, Face ID чи ключ доступу. Кілька способів — один обліковий запис."
role: learning
section: Вхід
route: /account/sign-in
minutes: 1
updated: 2026-12-27
related: [book-a-class, student-contacts]
steps:
  - title: Оберіть «Телефон»
    text: "На першому екрані торкніться «Телефон», вкажіть номер і введіть код із повідомлення. На компʼютері номер вводять у поле праворуч і натискають «Вхід». Не приходить — перевірте, чи правильний номер, і торкніться «Надіслати ще раз»."
    selector: "[data-testid=welcome-phone], #af input[type=tel]"
  - title: Подивіться «Інші способи»
    text: "Під ключем «Телефон» — рядок «Інші способи» з тим, що доступне: Google, Facebook, Telegram чи e-mail. Торкніться його. На компʼютері ці способи вже перелічені під полем номера."
    selector: "[data-testid=welcome-more], .auth-ways"
  - title: Оберіть спосіб
    text: "Ті самі кнопки — і для входу, і для нового облікового запису. Якщо на пристрої є Face ID чи ключ доступу, вхід за ним є на першому екрані."
    selector: ".ws-rows, .auth-ways"
    do: "?click [data-testid=welcome-more]"
---
Кілька способів входу — один обліковий запис: додайте їх у «Профіль» → «Безпека». Телефон для простору можна залишити під час запису на заняття.
