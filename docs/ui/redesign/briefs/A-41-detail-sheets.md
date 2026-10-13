# Заготовка ТЗ · A-41…A-63 + B-13…B-16 · Detail-шторки и действия-шторки ленты/календаря (T1)

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`
Источники: `../registry/A-feed-calendar-sheets.md` §1.3, §2, §3; `../registry/B-forms-pickers.md` §2 (B-13…B-16); `../registry/F-system-offroute.md` (F-25). Индивидуальные спеки `*Detail` не проверялись (только общий `docs/ui/components/DetailSheet/spec.md`).

## 1. Назначение
Семейство из 18 detail-панелей (`EventDetail`, `StudentDetail`, `SpaceDetail`, `PractitionerDetail`, `DebtDetail`, `RentChargeDetail`, `CreditDetail`, `HostLeaseDetail`, `CollaborationRequestDetail`, `SessionInterestDetail`, `EnrollmentDetail`, `PaymentDetail`, `WaitlistDetail`, `ClientDetail`(+`CrmClientDetail`), `BookingDetail`, `SlotDetail`, `MembershipDetail`, `OrderDetail`) и 4 действий-шторок (`RecordPaymentSheet`, `SendNotificationSheet`, `EnrolSheet`, `JoinWaitlistSheet`). Хост — `FeedPage.razor:1368–1554` (слот `<Detail>` `FlowMasterDetail Sheet="true"`, `:87`) и `CalendarPage.razor:34`; `EventDetail` также страницей `/me/event/{SlotId}` (`Pages/Student/EventDetailPage.razor:5`, A-13). Видят: Student / Teacher / Host, own. Входы: тап по FlowCard/AssistRow ячейки, `?item=`, deep-link.

## 2. Данные
Поля у каждой панели свои; сводно (рег. A §1.3): событие, студент/CRM-клиент, платёж/долг/кредит, аренда зала, заявки (collaboration, session interest), абонемент, заказ. Двойной редактор: `ClientDetail` вкладывает `CrmClientDetail` (своего `Dock.Enter` нет). Поля без редактора — не обследовались на уровне панелей (*не проверено*).

## 3. Действия
Док в режиме `Keys` — 39 вызовов `Dock.Enter` в 35 файлах (рег. A §2: `EventDetail.razor:1735,1770,1929`, `StudentDetail.razor:249,265`, `HostLeaseDetail.razor:453,486` …). Действия-шторки: док `Назад · <действие>`, ключ подтверждения **disabled до готовности** (create-формы держат активным, #3650 — расхождение, рег. B §2 B-13…B-16). Danger-ключ дока подменяет док внутри шторки (`SlotDetail.razor:328`, `MembershipDetail.razor:134`, `OrderDetail.razor:5`, F-25) — единственный вид, где акт не в теле. Сохранение — действием (одним вызовом), батча нет.

## 4. Состояния
Loading/empty/error/forbidden — по общему `DetailSheet/spec.md`; частичные сбои: `RecordPaymentSheet` терминал с поллингом (`:314`), три последовательных вызова в `CreateVenuelessEventPage` — не здесь. «Сужение называет себя» — не применимо. P10: EventDetail — формат Hybrid и Paused («Пауза · продовжимо о …», HO R17).

## 5. Адаптив
390: шторка снизу; ≥880: панель рядом (`FlowMasterDetail.razor:1-30`); 844×390 и 1440 — канон молчит. ≥640 для FlowSheet-пикеров — диалог (`FlowTimeField.razor:15-17`).

## 6. Что меняет v3.1 (по решениям D12)
| Код | Было → станет | Решение |
|---|---|---|
| P1 | detail-шторки на `FlowMasterDetail Sheet` — вне R5 → **подпадают под R5**: ручка, заголовок в теле, закрытие свайпом и скримом, действия на доке | D12-A1 (DEC-187) |
| P3 | P3 («Скасувати · Зберегти», батч) — только профиль; detail-шторки сохраняют док `Keys`; Danger-ключ дока — единственный вид подтверждения в detail | D12-A3, A5 |
| P10 | формат «Онлайн + офлайн» в `EventDetail`; ключ «Пауза» в доке шторки слота, время продолжения через `FlowTimeField`, подтверждение `FlowSheet`, причина не нужна | D12-F1, F2 (DEC-192, DEC-196) |
| P8 | заголовки шторок — `--display` | D12-H2 |

## 7. Конфликты и зависимости
`SheetCloseContractGuardTests` (внутри `<FlowSheet>` запрещены `FlowIcon Name="close"`, `*-close`, `Common.Close`), `DetailSheetExitKeyGuardTests`, `DockLifetimeGuardTests`, `DockKeyIconGuardTests`, `DockKeyLocalizationGuardTests`, `DockBottomReserveGuardTests`; Enrol/JoinWaitlist/SendNotification/RecordPayment-тесты. CC §4d (`:467` «dismissal is swipe / outside tap; the act itself stays a body key»). Зависит от: F-19/F-21 (док и FlowSheet), P6 (кнопка и веер должны сосуществовать с док-ключами шторки), HO шаг 5.

## 8. Новые строки локализации
Заголовки шторок не меняются по составу; кандидаты — только подписи ключей, если док-контекст перераспределится (Q14). Бюджет ≤ 40 симв.

## 9. Открытые вопросы (после D12)
- **R22** — остаётся ли ключ «Назад» (`component-canon.md:551`) на доке detail-шторки при контракте 4d («neither is a button»).
- Реально ли вкладывать `CrmClientDetail` в `ClientDetail` без своего `Dock.Enter` — вопрос структуры, не решён.

## 10. Что нарисовать (артборды)
**Волна 1:** M2-1 `FlowSheet`-эталон (светлая), M2-2 тёмная, M2-3 `EventDetail`, M2-4 шторка + кнопка фильтра, M2-5 подтверждение на `FlowSheet`.
**Волна 2:** `RecordPaymentSheet` (готов/не готов), detail с Danger-ключом, ошибка, ≥880 панель рядом, `EventDetail` c паузой/Hybrid (после доменных шагов).

## 11. Данные для макета
Профиль сида `mockups` (часть 5 задания D12; состав — `mockup-wave-1.md` §«Сид»): `mock.host` (Host + Teacher, студия «Простір Дихання»), `mock.teacher` (независимый преподаватель с профилем), `mock.student` (ученик с абонементом), `mock.hostnp` (Host без PractitionerProfile, но с именем), `mock.s1…s5` (ученики), 2 клиента CRM без аккаунтов, 3 подписчика.
- **Аккаунты:** `mock.host` (EventDetail студии, платежи, клиенты), `mock.student` (EventDetail ученика).
- **Строки:** открытое занятие с участниками; полное с очередью; завершённое с присутствием; платёж (оплачено / ожидание).

## Дельта D13 (2026-10-12, #7304)

DEC-202 L1–L3: док над шторкой; шторка — градиент низа фона, скрим ≈50% с блюром 2px; обложка + плашка лого, полоса статистики, строки «преподаватель»/«студія», условия отмены; «Пауза» — ключ дока шторки слота (DEC-192 F2). С 768 шторка — панель справа (DEC-207 A2). Источник: `decisions-D13-canvas-wave1.md`.

## Дельта D14/D15 (2026-10-12, #7324)

DEC-213: короткие шторки одного выбора или ввода («Взяти місце», «Відповідь»); DEC-212: шторка оплаты со списком способов и суммой в ключе; DEC-211: «Хто прийшов» с переключателем, «Прийняти» и «+ Прийшла без запису». Условия отмены остаются в шторке занятия (D13-L2).

## Дельта D17 (2026-10-12, #7365)

DEC-230 K1–K5: единое правило короткой шторки (§4e) — название и «кто/где», строка времени, строки фактов, цвет значения вместо eyebrow; применено к «Приєднатися», гибриду, аренде зала, «Оплата», «Взяти місце» (уточняет D14-P1, D14-S1, D16-R5).

## Дельта D18 (2026-10-12, #7382)

DEC-235 H2: шторка запроса аренды по правилу K; DEC-236 T1–T3: шторка отмены аренды показывает последствия до действия, выбор «Скасувати заняття · Перенести онлайн» применяется ко всем занятиям окна, док «Назад · Скасувати оренду».

## Дельта D20 (2026-10-12, #7390)

DEC-245 T3…T9: шторка «Як пройшло?» — один вопрос за раз, присутствие только если не отмечен, «Чи вплинуло? Ні / Так», таблица ролей «Зміцнило · Послабило» после «Так», строка «Простір» только при хосте-человеке, затем «Зараховано».

## Дельта D21 (2026-10-13, #7416)

DEC-253: блок «Додати в календар» в шторке «Записано» (Google, `.ics`, без комнаты); DEC-255: шторка «Заміна викладача», запрос викладачу, уведомление записанным и бесплатная отмена.
