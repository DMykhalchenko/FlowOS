---
slug: export-google-contacts
title: Як перенести учнів із Google Контактів
description: "Як перенести учнів із Google Контактів у FlowOS: файл Google CSV, імпорт без ручного налаштування колонок, перевірка повторів і згода учнів."
role: space
section: Учні
route: /me/feed?group=clients&import=true
minutes: 3
updated: 2026-11-12
state: host-clients
related: [invite-student]
steps:
  - title: Вивантажте контакти з Google
    text: "У Google Контактах: «Експортувати» → «Google CSV» → «Експортувати». Збережений файл і є вашою таблицею — нічого в ньому міняти не треба."
    selector: "a[name='client-import-howto']"
    route: /me/feed?group=clients&import=true
  - title: Оберіть файл у FlowOS
    text: "Учні → «Імпорт» → вкладка «Файл CSV». Колонки Google Контактів ми розпізнаємо самі: імʼя, телефон, email."
    selector: "button[name='client-import-tab-file']"
    route: /me/feed?group=clients&import=true
  - title: Перевірте, що розпізналося
    text: "Рядки, де телефон чи email уже є в учнів простору, можна обʼєднати (дописуємо лише порожні поля) або пропустити. Нерозпізнаний рядок — «Виправити»."
    selector: "button[name='client-import-tab-paste']"
    route: /me/feed?group=clients&import=true
  - title: Підтвердьте згоду й додайте
    text: "Згоду учнів простір підтверджує сам — без неї ключ «Додати» вимкнений. Запрошень з імпорту ми не надсилаємо: запросити можна з картки учня."
    selector: "input[name='client-import-raw'], textarea[name='client-import-raw']"
    route: /me/feed?group=clients&import=true
---
Імпорт додає людей зі списку: імʼя, телефон і email — у будь-якому порядку. Той самий шлях працює для вставленої таблиці, файлу CSV і вивантаження з Google Контактів.
