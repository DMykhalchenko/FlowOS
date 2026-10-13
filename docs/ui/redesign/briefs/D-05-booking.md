# Заготовка ТЗ · D-05 · D-06 · D-07 · D-17 · Бронирование и покупка (T1)

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`
Источник: `../registry/D-public-auth.md` (§2, §4.3, §5). Ссылки без префикса — от `src/Web/FlowOS.Web/Components/Pages/`. Тир T1: ключевой путь публичного бронирования и платёжный путь.

## 1. Назначение
Публичное бронирование слота студии `/s/{Slug}/book/{SlotId}` (`Public/BookingPage.razor:2`, 1827 строк, D-05), события без студии `/events/{SlotId}/book` (`Public/VenuelessBookingPage.razor:2`, D-06, вариант D-05), покупка абонемента `/s/{Slug}/buy/{PlanId}` (`Public/MembershipPurchasePage.razor:2`, D-07), встраиваемый виджет `/embed/s/{Slug}` (`Embed/BookingWidgetPage.razor:9`, D-17, T2, за флагом `ReleaseFlags.BookingEmbedWidget`, #7258). Layout `LandingLayout` (embed — `EmbedLayout`), anon; guest → auth. Входы: CTA `/s`, карточки `/classes`, ссылки практика, iframe на чужом сайте.

## 2. Данные
Слот (карточка, `og:image` картинка слота `BookingPage.razor:73-83`), способ оплаты («Онлайн / у студії», `.bk-pay-opt` `:429-438`), форма гостя (телефон → имя → код → подтверждение; embed: `widget-phone`/`widget-name`/`widget-code` `:104-235`), абонемент (`PurchaseState.GateClosed`, `MembershipPurchasePage.razor:50-53,294,543`). Метка формата и «ссылка за 30 мин» (`MeetingLinkUnlockLead`) читают `ClassFormat` (CI §5 №12) — **Hybrid затрагивает публичные карточки**, публичного пикера формата нет. Embed: параметры `host`, `tz`, UTM — пять (`:302-315`); `postMessage` только на origin списка студии (`:60-67`).

## 3. Действия
Одно primary: ключ подтверждения **в потоке** (`.bk-confirm-btn` `BookingPage.razor:464`, `BookingPage.razor.css:269`; `.vlb-btn`; `.mp-buy`), не foot action (P4 «!»). Embed: `.bw-foot` внутри шторки, ключ цветом студии (`_view.ColourHex`, SVG-fill), `bw-ghost` «Забронювати ще» (`:241-269`). Модель: действие (бронь/покупка), батча нет; embed никого не логинит (ADR-0024 §5), hand-off на `/s/{slug}/book/{slotId}` при предоплате (`:246-253`).

## 4. Состояния
guest/auth; окно закрыто (D-07 GateClosed); `SignInRequired` у D-06; embed: шаги `Stage` First/Second/Classes/Chosen (`:274`), `Form` Terms/HandOff/Phone/Name/Code/Confirm/Done (`:277`). Empty/error — в теле страниц (спека D-05 «scaffolded — spec pending»; `verification-6378`).

## 5. Адаптив
390 — канон; embed: bottom-sheet <640, диалог 480px ≥640, `max-height:88dvh` (`.css:5-52`), iframe произвольного размера — макета нет.

## 6. Что меняет v3.1 (по решениям D12)
| Код | Было → станет | Решение |
|---|---|---|
| P4 | ключ подтверждения в потоке (`.bk-confirm-btn`, `.vlb-btn`, `.mp-buy`) — вопрос Q25 | D12-E1: foot action — только для публичных витрин; ключ формы бронирования в D12 не упомянут |
| P1 | embed — явное исключение: iframe без оболочки сохраняет свою шторку и foot | D12-A4 (DEC-187) |
| P8 | заголовки — `--display` | D12-H2 |
| P10 | метка формата Hybrid; ссылка за 30 мин для Online и Hybrid | D12-F1 |

## 7. Конфликты и зависимости
Тесты: `PublicChromeOwnershipGuardTests`, `PublicFunnelLandingLayoutGuardTests` (по CI; индивидуальные тесты `BookingPage` не обследовались, *не проверено*); `EmbedLayout` без хедера/футера (`Layout/EmbedLayout.razor`). Зависит от D-18 (вход) и HO шагов 3a, 6.

## 8. Новые строки локализации
Метка формата «Онлайн + офлайн» (публичные карточки), подсказка про ссылку для Hybrid; бюджет ≤ 40 симв.

## 9. Открытые вопросы (после D12)
- Считать ли ключ подтверждения бронирования foot action (E1 не называет `BookingPage`/`MembershipPurchasePage`).
- Как показывать гостю Hybrid (ссылка + адрес) на карточке слота.

## 10. Что нарисовать (артборды)
**Волна 1:** артбордов нет (бронирование — T1, но макет ждёт Hybrid и решения по ключу).
**Волна 2:** D-05 карточка слота + способ оплаты + ключ; гость: телефон/код; Hybrid-карточка; D-07 окно закрыто; embed 4 шага.

## 11. Данные для макета
Профиль сида `mockups` (часть 5 задания D12; состав — `mockup-wave-1.md` §«Сид»): `mock.host` (Host + Teacher, студия «Простір Дихання»), `mock.teacher` (независимый преподаватель с профилем), `mock.student` (ученик с абонементом), `mock.hostnp` (Host без PractitionerProfile, но с именем), `mock.s1…s5` (ученики), 2 клиента CRM без аккаунтов, 3 подписчика.
- **Аккаунты:** гость; `mock.student` (с абонементом — `D-07` и бронь на абонемент).
- **Строки:** слот с оплатой онлайн; слот без оплаты; слот с абонементом; студия с платёжным провайдером (для `MembershipPurchase`).

## Дельта D19 (2026-10-13, #7403)

DEC-240: одна шторка гостевой записи — выбор оплаты, имя и телефон, код по SMS; строка-ссылка согласий — исключение из K4 только для публичных шторок; право на «Перше заняття» проверяется после OTP.

## Дельта D28 (2026-10-13, #7491)

DEC-281: переключатель «Обліковий запис FlowOS», «Новини простору» (выкл.), строка «умови FlowOS і політика приватності»; DEC-282: плашка «Останнє місце щойно зайняли» и «Стати в чергу», код SMS (3 попытки, «Надіслати ще раз через 0:42», «Змінити номер»).
