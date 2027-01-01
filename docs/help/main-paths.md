# Help centre — the main paths of each role

Trace ID: TRC-UI-HELP-001

The list #10626 asks for: one article per main path. «Main» means a thing the role comes to the product to do, not every screen. A path with no slug has no article yet. N17 pages (the ones D52-N17 moved from «Налаштування» to «Меню») are written first. `/guides` are not listed: they are not help.

| Role | Path | Route | Article |
|------|------|-------|---------|
| learning | Увійти у FlowOS | `/account/sign-in` | `sign-in-ways` |
| learning | Заповнити профіль | `/settings` | `profile-checklist` |
| learning | Знайти заняття в каталозі | `/classes/{City}/{Group}` | `browse-class-catalogue` |
| learning | Записатися на заняття | `/s/{Slug}/classes` | `book-a-class` |
| learning | Скасувати чи перенести свій запис | `/me/event/{SlotId}` | `cancel-or-move-booking` |
| learning | Оплатити за посиланням | `/b/{Token}` | `pay-by-link` |
| learning | Мої оплати (N17) | `/me/payments` | `my-payments` |
| learning | Мої абонементи | `/me/memberships` | `my-memberships` |
| learning | Подарувати й активувати абонемент | `/s/{Slug}/buy/{PlanId}` | `gift-membership` |
| learning | Мої викладачі (N17) | `/me/teachers` | `my-teachers` |
| learning | Написати викладачу чи простору | `/me/messages` | `write-a-message` |
| learning | Попросити заняття, якого бракує | `/шукаю` | `seek-a-class` |
| learning | Відповісти на те, що чекає | `/me/notifications` | `waiting-for-your-answer` |
| learning | Хто бачить телефон і пошту | `/settings` | `student-contacts` |
| learning | Копія своїх даних | `/settings` | `download-my-data` |
| learning | Розклад без інтернету | `/settings` | `offline-schedule` |
| learning | Створити свою сторінку викладача | `/practitioner/profile` | `become-a-teacher` |
| learning | Відкрити простір | `/onboarding/host` | `open-a-space` |
| teaching | Сторінки (N17) | `/practitioner/content` | `teacher-pages` |
| teaching | Створити заняття | `/admin/schedule/new` | `create-class` |
| teaching | Створити серію | `/calendar` | `create-series` |
| teaching | Провести заняття й відмітити | `/calendar` | `mark-who-came` |
| teaching | Запросити учня | `/practitioner/students` | `invite-student` |
| teaching | Продати абонемент учневі | `/practitioner/packages` | `sell-teacher-abonement` |
| teaching | Плани навчання (N17) | `/practitioner/learning-paths` | `learning-plans` |
| teaching | Знайти зал | `/practitioner/find-hall` | `find-hall`, `seek-a-hall` |
| teaching | Відгукнутися простору | `/шукають-викладачів` | `answer-a-space-request` |
| teaching | Подивитися попит поруч | `/practitioner/demand` | `demand-nearby` |
| space | Клієнти: додати й знайти | `/admin/crm` | `manage-students` |
| space | Перенести контакти з Google | `/me/feed` | `export-google-contacts` |
| space | Викладачі простору | `/practitioner/instructors` | `space-teachers` |
| space | Записати клієнта на заняття | `/admin/bookings` | `book-a-client` |
| space | Прийняти оплату | `/me/feed` | `accept-payment` |
| space | Види абонементів і умови (N17) | `/admin/memberships/plans` | `plan-terms` |
| space | Продати абонемент | `/me/feed` | `sell-membership`, `sell-gift-membership` |
| space | Сторінки (N17) | `/admin/content` | `space-pages` |
| space | Магазин: товар і замовлення | `/admin/shop/products` | `sell-in-shop` |
| space | Зали й оренда (N17) | `/practitioner/venues` | `rent-your-hall` |
| space | Знайти викладача | `/admin/demand` | `seek-a-teacher` |
| space | Видимість сторінки в пошуку | `/settings` | `find-your-page-in-search` |
| space | Telegram-бот | `/settings` | `connect-telegram` |
| space | Застосунки простору | `/admin/apps` | `manage-studio-apps` |
| space | Тариф і ліміти | `/admin/settings/billing/plans` | `pro-limits` |
| space | Бачити записи з реклами в Meta | `/settings` | `count-ad-bookings` |
