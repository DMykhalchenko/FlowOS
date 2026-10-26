# Индекс досок: маршрут или компонент → утверждённая доска

Trace ID: TRC-UI-BOARD-INDEX-001 · Задача #8174 (под #7960) · Основание: решение владельца 2026-10-21 11:00 («реализация строго по утверждённым доскам»).

## Правило

1. **Визуальный источник один — утверждённая доска** в [`canvas/`](canvas/README.md) с учётом D-решений, которые её уточняют (`decisions-D*.md`, DEC). Для 1440 px — `Desk*`-доска; если её нет — мобильная доска плюс правила раскладки из канона.
2. **Агент не додумывает в коде**: в `src/Web/**` нет раскладки, отступов, цветов, состояний и текстов, которых нет на утверждённой доске. Не хватает — сначала доска, потом код.
3. **Доски нет или она не покрывает состояние → агент рисует или правит доску сам** по [`board-authoring.md`](board-authoring.md) (с 2026-10-26, решение владельца): ветка `docs/canvas-boards-…`, рендер 390/1440, docs-PR с картинками. **Утверждает владелец** — его approve в этом PR; ревью агентов не утверждает доску. Код ссылается на доску только после влития. Продуктовые вопросы и споры двух утверждённых источников — в чат дизайна владельца.
4. Решать самому можно только невидимое: домен, данные, тесты, нарезку, порядок, технику.
5. Тексты на досках — канон (кроме помеченных примером данных); если на доске другой текст, чем в черновике, побеждает доска.
6. PR с `src/Web/**` несёт строку `Board:` с файлом доски и скриншоты 390 и 1440 px рядом с доской, теми же состояниями. Ревьюер сравнивает с доской, а не со спекой.

## Как читать

- Строка ведёт от маршрута или компонента к доскам: **телефон** (390), **десктоп** (`Desk*`, 1440), **состояния / связанное** (пусто, тёмная, ошибка, шторки, свайпы). Имя доски — ссылка на файл.
- **`нет доски`** — доски для этого места нет в снимке `canvas/`. Вместо `—` в колонке «Десктоп»: отдельной десктопной доски нет, работает правило 1 (мобильная доска + раскладка из канона).
- **Колонка D** собрана по факту: какие `decisions-D*.md` называют эту доску по имени (до трёх, по числу упоминаний). Это не «решение, которое её породило», а «где о ней говорят»; DEC/номера задач — из заметок строки.
- Сопоставление маршрута и доски сделано по названию экрана на доске и по назначению маршрута; **где оно неочевидно, строка говорит об этом в «Заметке»**. Ошибку в строке — исправлять тут же, доской по факту открытой.
- Дерево маршрутов редизайна (что куда уходит) — [`route-map.md`](route-map.md); этот индекс описывает **сегодняшние** маршруты.
- Дальше (срезы #8174): замена `mockup.html` строкой `Board:` в спеках и тест-гард в `tests/Architecture`; `flowos canon` / `ui canon-check` через этот индекс (задача в flowos-ops).

## Шаблоны компонентов: первыми

Агент, которому нужен лист выбора, дата или время, находит доску **здесь**, а не рисует. Главное:

| Нужно | Доска | Что она требует |
|---|---|---|
| Выбор из списка (один) | [`SelectPhone`](canvas/SelectPhone.html), [`SelectDesk`](canvas/SelectDesk.html), [`PickerRules`](canvas/PickerRules.html) | телефон — шторка снизу, пошук від 8 пунктів, ✓ у вибраному, недоступне приглушено з причиною, а не скрито; десктоп — список під полем, один — галочка и закрыть |
| Выбор нескольких | те же + [`SelectPhoneMulti`](canvas/SelectPhoneMulti.html) | десктоп: «кілька — галочки; вибране — чипи в полі з ×; «Очистити» внизу; список не закривається після вибору»; телефон — по `SelectPhoneMulti`: шторка з заголовком, «Скасувати» ліворуч і «Готово» праворуч угорі, пошук від 8 пунктів, під пунктом роль («викладач», «інструктор»), внизу «N обрано · Очистити»; шторка не закривається після вибору, «Скасувати» — без змін. Компонент один — `FlowSelect`, телефон и десктоп отличаются только оболочкой |
| Дата | [`DatePhone`](canvas/DatePhone.html), [`DateTimeDesk`](canvas/DateTimeDesk.html) | швидкі чипи, місяць з понеділка; десктоп — календар під полем з клавіатурою |
| Час | [`TimePhone`](canvas/TimePhone.html), [`DateTimeDesk`](canvas/DateTimeDesk.html) | чипи по 15 хв (ранок · день · вечір), зайняте закреслене |
| Прокрутка | [`ScrollRules`](canvas/ScrollRules.html) | тонка смуга в кольорах теми, тінь на краю |
| Стани элементов | [`StatesLight`](canvas/StatesLight.html), [`StatesDark`](canvas/StatesDark.html), [`FocusFlow`](canvas/FocusFlow.html), [`Cursors`](canvas/Cursors.html) | наведення, натиск, фокус, недоступна |
| Валидация | [`ValidationRules`](canvas/ValidationRules.html), [`ValidationPhone`](canvas/ValidationPhone.html), [`ValidationDesk`](canvas/ValidationDesk.html) | D45 |
| Движение | [`MotionTokens`](canvas/MotionTokens.html), [`MotionSheet`](canvas/MotionSheet.html) | кривые, длительности, шторка |
| Навигация | [`NavRules`](canvas/NavRules.html) | телефон, планшет, десктоп |

Код `FlowSelect` в режиме multi на сегодня есть не весь (D44 K1: «спека є, коду немає») — это отдельная задача на компонент по этим доскам; листы, которые его ждут (напр. «Безкоштовно для», #8160), не рисуют свой вариант.

## Доски, утверждённые после снимка (2026-10-21, 13:00)

Семь досок владельца лежат в `canvas/` рядом со снимком (README снимка их не перечисляет): [`EventWherePersonal`](canvas/EventWherePersonal.html), [`EventWherePersonalEmpty`](canvas/EventWherePersonalEmpty.html) — шаг «Де» мастера для «особисто»; [`OrgReqSent`](canvas/OrgReqSent.html) — «запит надіслано»; [`EditScopeSheet`](canvas/EditScopeSheet.html) — область правки серії; [`MyRequestsCalendar`](canvas/MyRequestsCalendar.html) — запити й чернетки в «Календарі»; [`HostingRequest`](canvas/HostingRequest.html) — запит у «Розкладі» хоста; [`SelectPhoneMulti`](canvas/SelectPhoneMulti.html) — вибір кількох на телефоні. Строки ниже на них ссылаются.

## Маршруты

### Вхід, реєстрація, акаунт

| Маршрут | Телефон | Десктоп | Состояния / связанное | D | Спека | Заметка |
|---|---|---|---|---|---|---|
| `/account/sign-in` | [`SignInCode`](canvas/SignInCode.html), [`SignInMore`](canvas/SignInMore.html), [`SignUpName`](canvas/SignUpName.html), [`A11yCode`](canvas/A11yCode.html) | [`DeskSignIn`](canvas/DeskSignIn.html), [`Welcome`](canvas/Welcome.html) (тел.) | [`ValidationPhone`](canvas/ValidationPhone.html), [`SignInCodeSms`](canvas/SignInCodeSms.html), [`PasskeyOffer`](canvas/PasskeyOffer.html), [`PasskeyAdded`](canvas/PasskeyAdded.html), [`WelcomePasskey`](canvas/WelcomePasskey.html) | — | [spec](../pages/account/sign-in/spec.md) | SMS один раз, затем ключ доступа (владелец 23.10); размещение четырёх досок на этой строке — чтение агента, владельцу поправить |
| `/account/register` | [`SignUpName`](canvas/SignUpName.html), [`SignInMore`](canvas/SignInMore.html) | [`DeskSignIn`](canvas/DeskSignIn.html) | — | — | [spec](../pages/account/register/spec.md) | — |
| `/account/complete-phone-signup-form` | [`SignUpName`](canvas/SignUpName.html) | [`DeskSignIn`](canvas/DeskSignIn.html) | — | — | [spec](../pages/account/complete-phone-signup-form/spec.md) | — |
| `/account/complete-facebook-signup-form` | [`SignUpName`](canvas/SignUpName.html), [`SignInMore`](canvas/SignInMore.html) | [`DeskSignIn`](canvas/DeskSignIn.html) | — | — | [spec](../pages/account/complete-facebook-signup-form/spec.md) | — |
| `/account/telegram-signin/waiting` | [`TgWait`](canvas/TgWait.html) | [`DeskSignIn`](canvas/DeskSignIn.html) | — | — | [spec](../pages/account/telegram-signin-waiting/spec.md) | — |
| `/account/forgot-password` | [`EmailSignIn`](canvas/EmailSignIn.html), [`CheckMail`](canvas/CheckMail.html), [`ForgotPassword`](canvas/ForgotPassword.html) | [`DeskSignIn`](canvas/DeskSignIn.html), [`DeskForgotPassword`](canvas/DeskForgotPassword.html) | — | — | [spec](../pages/account/forgot-password/spec.md) | — |
| `/account/reset-password` | [`NewPassword`](canvas/NewPassword.html), [`LinkExpired`](canvas/LinkExpired.html) | [`DeskSignIn`](canvas/DeskSignIn.html) | — | — | [spec](../pages/account/reset-password/spec.md) | — |
| `/account/verify-email` | [`VerifyEmail`](canvas/VerifyEmail.html), [`VerifyEmailSent`](canvas/VerifyEmailSent.html), [`LinkExpired`](canvas/LinkExpired.html) | [`DeskVerifyEmail`](canvas/DeskVerifyEmail.html), [`DeskVerifyEmailSent`](canvas/DeskVerifyEmailSent.html) | — | — | [spec](../pages/account/verify-email/spec.md) | три состояния, «нет доски» по маршруту снято (владелец 25.10): «Пошту підтверджено» (24.10); «Перевірте пошту» — `VerifyEmailSent` (повторяет `CheckMail`: иконка письма, адрес жирным, подсказка про «Спам», «Надіслати ще раз · через 0:42», тихая «Змінити адресу», основной кнопки нет); «Посилання застаріло» — общая `LinkExpired` (DEC-292/294), покрывает все ссылки из писем |
| `/account/phone-claim` | **нет доски** | — | — | — | [spec](../pages/account/phone-claim/spec.md) | — |
| `/account/sign-out` | **нет доски** | — | — | — | [spec](../pages/account/sign-out/spec.md) | — |
| `/account/tenant-unavailable` | [`SpaceOffOwner`](canvas/SpaceOffOwner.html) | — | — | — | [spec](../pages/account/tenant-unavailable/spec.md) | — |
| `/account/settings` | переадресация на `/settings` (#8355), своих досок нет — доски в строке `/settings` | — | — | D34 | [spec](../pages/account/settings/spec.md) | страницы нет; до #8355 отвечала 404 |
| `/account/settings/security` | переадресация на `/settings?active=security` (#8355), своих досок нет — `Security`, `SecurityFull` и его шторки в строке `/settings` | — | [`A11yChecklist`](canvas/A11yChecklist.html) | — | [spec](../pages/account/settings/security/spec.md) | страницы нет; запрос (`success=`, `error=`) переносится, баннер Google/Facebook живёт в теле «Безпека» |
| `/settings` | [`Settings`](canvas/Settings.html) | [`DeskSettings`](canvas/DeskSettings.html) | [`Security`](canvas/Security.html), [`DataDeletion`](canvas/DataDeletion.html), [`NavProfile`](canvas/NavProfile.html), [`NotifSettings`](canvas/NotifSettings.html), [`QuietHours`](canvas/QuietHours.html), [`PushAsk`](canvas/PushAsk.html), [`SpacePage`](canvas/SpacePage.html), [`SpacePageBad`](canvas/SpacePageBad.html), [`Policies`](canvas/Policies.html), [`SpaceDisc`](canvas/SpaceDisc.html), [`DiscTaxonomy`](canvas/DiscTaxonomy.html), [`Integrations`](canvas/Integrations.html), [`MessengersAgg`](canvas/MessengersAgg.html), [`Leaders`](canvas/Leaders.html), [`LeaderSheet`](canvas/LeaderSheet.html), [`LeaderRemove`](canvas/LeaderRemove.html), [`Access`](canvas/Access.html), [`Shop`](canvas/Shop.html), [`ShopIssue`](canvas/ShopIssue.html), [`SettingsFull`](canvas/SettingsFull.html), [`SecurityFull`](canvas/SecurityFull.html), [`SecurityStates`](canvas/SecurityStates.html), [`PhoneChangeNew`](canvas/PhoneChangeNew.html), [`PhoneChangeCode`](canvas/PhoneChangeCode.html), [`EmailChange`](canvas/EmailChange.html), [`PasswordSet`](canvas/PasswordSet.html), [`LogoutOthers`](canvas/LogoutOthers.html), [`Privacy`](canvas/Privacy.html) | D34 | [spec](../pages/settings/spec.md) | категория «Сповіщення» (`NotificationsSettingsBody`, #7460): «Тихі години» есть, шторки `PushAsk` нет — разрешение push просится только из настроек; `SpacePage*`, `Policies`, `SpaceDisc`, `DiscTaxonomy`, `Integrations` — категории «Простір» (переехали из `/admin/settings/*`); `MessengersAgg` — десктопная таблица-решение о каналах, не экран вкладки; `Leaders`, `LeaderSheet`, `LeaderRemove`, `Access` — пункты простора «Ведучі» и «Доступи» (решение владельца 22.10; были на `/admin/practitioners`); `Shop`, `ShopIssue` — один экран «Магазин» (заказы + товары); в приложении разнесён на категорию «Магазин» и ячейку «Замовлення» (#8334) |
| `/activate` | [`FirstRun`](canvas/FirstRun.html), [`BecomeTeacher`](canvas/BecomeTeacher.html) | [`DeskFirstRun`](canvas/DeskFirstRun.html), [`DeskBecomeTeacher`](canvas/DeskBecomeTeacher.html) | — | — | [spec](../pages/activate/spec.md) | на 1440 — рамка приложения с рейлом, справа карточки ролей с тем, что каждая открывает (утверждено 24.10) |
| `/onboarding/host` | [`FirstRun`](canvas/FirstRun.html), [`NewSpace`](canvas/NewSpace.html) | [`DeskWizard`](canvas/DeskWizard.html) | — | — | [spec](../pages/onboarding/host/spec.md) | — |
| `/telegram-miniapp/` | **нет доски** | — | — | — | [spec](../pages/telegram-miniapp/spec.md) | — |

### Ученик: Моё

| Маршрут | Телефон | Десктоп | Состояния / связанное | D | Спека | Заметка |
|---|---|---|---|---|---|---|
| `/me/feed` | [`Actual`](canvas/Actual.html), [`ActualStudent`](canvas/ActualStudent.html), [`ActualDone`](canvas/ActualDone.html), [`ActualSoon`](canvas/ActualSoon.html), [`ActualOnline`](canvas/ActualOnline.html), [`ActualReflect`](canvas/ActualReflect.html), [`ActualAlarm`](canvas/ActualAlarm.html), [`ActualDark`](canvas/ActualDark.html), [`Main`](canvas/Main.html), [`FeedFan`](canvas/FeedFan.html), [`FeedCard`](canvas/FeedCard.html), [`FeedSearch`](canvas/FeedSearch.html), [`FeedFull`](canvas/FeedFull.html), [`FeedNarrowedDark`](canvas/FeedNarrowedDark.html), [`ActualRent`](canvas/ActualRent.html), [`ActualSubst`](canvas/ActualSubst.html), [`OnlineJoin`](canvas/OnlineJoin.html), [`OnlineHyb`](canvas/OnlineHyb.html), [`OnlineJoinDark`](canvas/OnlineJoinDark.html), [`PayDark`](canvas/PayDark.html), [`AchievementsDark`](canvas/AchievementsDark.html), [`Booked`](canvas/Booked.html), [`BookedSheet`](canvas/BookedSheet.html), [`Offline`](canvas/Offline.html), [`Learning`](canvas/Learning.html), [`Achievements`](canvas/Achievements.html), [`Payments`](canvas/Payments.html), [`PaymentsDark`](canvas/PaymentsDark.html), [`SwipePayments`](canvas/SwipePayments.html), [`Memberships`](canvas/Memberships.html), [`SwipePlans`](canvas/SwipePlans.html), [`TakeSeat`](canvas/TakeSeat.html), [`Pay`](canvas/Pay.html) | [`DeskActual`](canvas/DeskActual.html), [`DeskSpace`](canvas/DeskSpace.html), [`TabletSlot`](canvas/TabletSlot.html), [`DeskBooked`](canvas/DeskBooked.html) | [`Statuses`](canvas/Statuses.html), [`Swipe`](canvas/Swipe.html), [`SwipeStudent`](canvas/SwipeStudent.html), [`SwipeDays`](canvas/SwipeDays.html), [`ActualEmpty`](canvas/ActualEmpty.html), [`Favorites`](canvas/Favorites.html), [`CancelDone`](canvas/CancelDone.html), [`ConfirmCancel`](canvas/ConfirmCancel.html), [`WalletPass`](canvas/WalletPass.html) | D16, D26, D27 | [spec](../pages/me/feed/spec.md) | ячейки «Актуальне» и «Розклад»; `Booked*`, `DeskBooked`, `Offline`, `CancelDone`, `ConfirmCancel`, `WalletPass` — шторка записанного занятия (`BookingDetail`), переехали из `/me/bookings` (#2903); `Learning` — ячейка «Навчання» (`enrollments`: планы есть, «Серія» / «Нагороди» / «Значки» нет), `Achievements` — ячейки «Досягнення» пока нет (скрыта #6945 до модели геймификации #6274) — обе переехали из `/me/history` (#2903); `Payments*`, `Memberships`, `SwipePlans` — ячейки «Оплати» и «Абонементи» (переехали из `/admin/payments`, `/admin/memberships`); `RentLedger` остаётся у аренды; `TakeSeat` — действие строки ленты ученика «Взяти місце» (было на `/admin/bookings/waitlist`) |
| `/calendar` | [`Calendar`](canvas/Calendar.html), [`CalendarMonth`](canvas/CalendarMonth.html), [`RoleFilter`](canvas/RoleFilter.html), [`RoleFilterFollow`](canvas/RoleFilterFollow.html), [`CalendarMonthFollow`](canvas/CalendarMonthFollow.html) | [`DeskCalWeek`](canvas/DeskCalWeek.html), [`DeskCalMonth`](canvas/DeskCalMonth.html), [`DeskCalWeekHours`](canvas/DeskCalWeekHours.html), [`DeskCalList`](canvas/DeskCalList.html), [`DeskCalStatus`](canvas/DeskCalStatus.html), [`DeskCalMonthCreate`](canvas/DeskCalMonthCreate.html), [`DeskCalWeekCreate`](canvas/DeskCalWeekCreate.html), [`DeskCalMonthDetail`](canvas/DeskCalMonthDetail.html), [`DeskCalMonthDetailDark`](canvas/DeskCalMonthDetailDark.html), [`DeskCalMonthFollow`](canvas/DeskCalMonthFollow.html) | [`CalendarMonthEmpty`](canvas/CalendarMonthEmpty.html), [`CalendarMonthLoading`](canvas/CalendarMonthLoading.html), [`CalendarMonthError`](canvas/CalendarMonthError.html), [`FeedFan`](canvas/FeedFan.html), [`SwipeDays`](canvas/SwipeDays.html), [`SwipeMap`](canvas/SwipeMap.html), [`SwipeTeachers`](canvas/SwipeTeachers.html), [`MyRequestsCalendar`](canvas/MyRequestsCalendar.html), [`CalendarWeekEmpty`](canvas/CalendarWeekEmpty.html), [`CalendarWeekError`](canvas/CalendarWeekError.html), [`CalendarWeekLoading`](canvas/CalendarWeekLoading.html) | — | [spec](../pages/calendar/spec.md) | календарь — тот же FlowFilter |
| `/me/bookings` | переадресация на `/me/feed` (#2903), своих досок нет — её доски в строке `/me/feed` | — | — | D16, D26 | [spec](../pages/me/bookings/spec.md) | страницы нет; шторка записанного занятия — `BookingDetail` над «Актуальне» |
| `/me/event/{SlotId}` | [`Detail`](canvas/Detail.html), [`EventStudent`](canvas/EventStudent.html), [`EventQueue`](canvas/EventQueue.html), [`EventMoveReceive`](canvas/EventMoveReceive.html), [`EventFollower`](canvas/EventFollower.html), [`EventOwnerLeads`](canvas/EventOwnerLeads.html), [`EventOwnerBooked`](canvas/EventOwnerBooked.html), [`EventOwnerBookedStudent`](canvas/EventOwnerBookedStudent.html) | [`DeskBooked`](canvas/DeskBooked.html), [`DeskPayQr`](canvas/DeskPayQr.html) | [`Pay`](canvas/Pay.html), [`TakeSeat`](canvas/TakeSeat.html), [`SubstStudent`](canvas/SubstStudent.html), [`PayOnSite`](canvas/PayOnSite.html), [`PayQr`](canvas/PayQr.html), [`PayQrPaid`](canvas/PayQrPaid.html) | D23 | [spec](../pages/me/event/[SlotId]/spec.md) | — |
| `/me/close/{OccurrenceId}` | [`Reflect`](canvas/Reflect.html), [`ReflectNo`](canvas/ReflectNo.html), [`ReflectPresence`](canvas/ReflectPresence.html), [`ReflectDone`](canvas/ReflectDone.html) | [`DeskReflect`](canvas/DeskReflect.html) | [`ReflectDark`](canvas/ReflectDark.html) | — | [spec](../pages/me/close/[OccurrenceId]/spec.md) | — |
| `/me/history` | переадресация на `/me/feed` (#2903), своих досок нет — её доски в строке `/me/feed` | — | — | — | [spec](../pages/me/history/spec.md) | страницы нет; «Навчання» — ячейка `enrollments` ленты |
| `/me/membership` | переадресация на `/me/profile` (#2903), своих досок нет — `Memberships` живёт у `/admin/memberships`, `BuyPlan` у `/s/{Slug}/buy/{PlanId}` | — | — | D19, D21, D15 | [spec](../pages/me/membership/spec.md) | страницы нет; блок «Абонемент» профиля ждёт доски `MeProfile` |
| `/me/notifications` | [`InboxMsgs`](canvas/InboxMsgs.html), [`Inbox`](canvas/Inbox.html), [`Convo`](canvas/Convo.html), [`ConvoTpl`](canvas/ConvoTpl.html), [`Reply`](canvas/Reply.html), [`Broadcast`](canvas/Broadcast.html), [`InboxDark`](canvas/InboxDark.html) | [`DeskInbox`](canvas/DeskInbox.html) | [`InboxMsgsEmpty`](canvas/InboxMsgsEmpty.html), [`SwipeInbox`](canvas/SwipeInbox.html), [`SwipeConvos`](canvas/SwipeConvos.html) | — | [spec](../pages/me/notifications/spec.md) | — |
| `/me/whats-new` | [`WhatsNew`](canvas/WhatsNew.html) | — | — | #6974 | [spec](../pages/me/whats-new/spec.md) | — |
| `/me/account` | [`Profile`](canvas/Profile.html), [`NavProfile`](canvas/NavProfile.html) | [`DeskSettings`](canvas/DeskSettings.html) | — | D34 | [spec](../pages/me/account/spec.md) | страница уже ссылается на доску |
| `/me/profile` | переадресация на `/me/account` (решение владельца 22.10, #8337; флаг `Release.Shell.NoActiveRole` снят, страница `StudentProfilePage` удалена), своих досок нет — `Profile`, `NavProfile` в строке `/me/account` | — | — | — | [spec](../pages/me/profile/spec.md) | страницы нет; содержимое имеет места на досках: дисциплины — `/settings?active=disciplines`, абонемент и визиты — «Меню → Навчання» (`Learning`, #8307) |
| `/me/settings` | переадресация на `/settings` (#6951), своих досок нет — её доски в строке `/settings` | — | — | D34 | [spec](../pages/me/settings/spec.md) | страницы нет |
| `/me/settings/disciplines` | **нет доски** — переадресация на `/settings?active=disciplines` (#6951); пункт дерева «Дисципліни» учня ждёт доски | — | — | — | [spec](../pages/me/settings/disciplines/spec.md) | страницы нет; «Дисципліни» учня — категория дерева, ждёт доски |
| `/me/settings/profile` | переадресация на `/settings?active=profile` (#6951), своих досок нет — `SignUpName` — режим gate нового аккаунта, он остаётся у `/account/register` и `/account/complete-phone-signup-form` | — | — | — | [spec](../pages/me/settings/profile/spec.md) | страницы нет; открытый пункт дерева — «Профіль» |
| `/me/feedback` | [`FeedbackForm`](canvas/FeedbackForm.html), [`FeedbackSent`](canvas/FeedbackSent.html) | — | — | — | [spec](../pages/me/feedback/spec.md) | — |
| `/feedback` | [`FeedbackForm`](canvas/FeedbackForm.html), [`FeedbackSent`](canvas/FeedbackSent.html) | — | — | — | [spec](../pages/feedback/spec.md) | — |
| `/practitioner/find-hall` | [`FindHall`](canvas/FindHall.html), [`BookHall`](canvas/BookHall.html) | — | — | — | [spec](../pages/me/find-hall/spec.md) | страница уже ссылается на доску |

### Викладач / простір

| Маршрут | Телефон | Десктоп | Состояния / связанное | D | Спека | Заметка |
|---|---|---|---|---|---|---|
| `/practitioner/schedule` | [`Main`](canvas/Main.html), [`Calendar`](canvas/Calendar.html), [`MainAlarm`](canvas/MainAlarm.html), [`SlotPause`](canvas/SlotPause.html), [`PauseSheet`](canvas/PauseSheet.html), [`Swipe`](canvas/Swipe.html), [`OnlineLive`](canvas/OnlineLive.html), [`ActualSubst`](canvas/ActualSubst.html) | [`DeskSpace`](canvas/DeskSpace.html), [`DeskCalWeek`](canvas/DeskCalWeek.html), [`DeskSubst`](canvas/DeskSubst.html) | [`SpaceEmpty`](canvas/SpaceEmpty.html), [`Subst`](canvas/Subst.html), [`SwipeDays`](canvas/SwipeDays.html), [`HostingRequest`](canvas/HostingRequest.html) | D27 | [spec](../pages/practitioner/schedule/spec.md) | ячейка «Розклад» |
| `/practitioner/calendar` | [`Calendar`](canvas/Calendar.html), [`CalendarMonth`](canvas/CalendarMonth.html) | [`DeskCalWeek`](canvas/DeskCalWeek.html), [`DeskCalMonth`](canvas/DeskCalMonth.html), [`DeskCalMonthDetail`](canvas/DeskCalMonthDetail.html), [`DeskCalMonthDetailDark`](canvas/DeskCalMonthDetailDark.html) | [`RoleFilter`](canvas/RoleFilter.html), [`MyRequestsCalendar`](canvas/MyRequestsCalendar.html), [`CalendarWeekEmpty`](canvas/CalendarWeekEmpty.html), [`CalendarWeekError`](canvas/CalendarWeekError.html), [`CalendarWeekLoading`](canvas/CalendarWeekLoading.html) | — | [spec](../pages/practitioner/calendar/spec.md) | — |
| `/practitioner/events/new` | [`EventForm`](canvas/EventForm.html), [`EventWhen`](canvas/EventWhen.html), [`EventWhere`](canvas/EventWhere.html), [`EventWho`](canvas/EventWho.html), [`EventReview`](canvas/EventReview.html), [`EventOrg`](canvas/EventOrg.html), [`EventTeach`](canvas/EventTeach.html), [`EventPayTerms`](canvas/EventPayTerms.html), [`EventWhereOut`](canvas/EventWhereOut.html), [`EventWhereOnline`](canvas/EventWhereOnline.html), [`EventWhereQuota`](canvas/EventWhereQuota.html), [`EventWherePersonal`](canvas/EventWherePersonal.html), [`EventWherePersonalEmpty`](canvas/EventWherePersonalEmpty.html), [`OrgReqSent`](canvas/OrgReqSent.html) | [`DeskWizard`](canvas/DeskWizard.html), [`DeskWizPay`](canvas/DeskWizPay.html), [`DeskWizReq`](canvas/DeskWizReq.html) | [`EventOrgReq`](canvas/EventOrgReq.html), [`ImportSched`](canvas/ImportSched.html), [`EventPayTermsNoChannel`](canvas/EventPayTermsNoChannel.html) | — | [spec](../pages/practitioner/events/new/spec.md) | — |
| `/practitioner/events/{SlotId}/edit` | [`EditOverview`](canvas/EditOverview.html), [`EditWhen`](canvas/EditWhen.html), [`EventPayLocked`](canvas/EventPayLocked.html), [`EditOverviewFeed`](canvas/EditOverviewFeed.html) | [`EventDesk`](canvas/EventDesk.html) | [`Subst`](canvas/Subst.html), [`SubstReq`](canvas/SubstReq.html), [`EventStudentActions`](canvas/EventStudentActions.html), [`EventMoveStudent`](canvas/EventMoveStudent.html), [`ScnBook`](canvas/ScnBook.html), [`ScnCancel`](canvas/ScnCancel.html), [`ScnNotify`](canvas/ScnNotify.html), [`ScnWarn`](canvas/ScnWarn.html), [`EditScopeSheet`](canvas/EditScopeSheet.html), [`EditOverviewClone`](canvas/EditOverviewClone.html) | — | [spec](../pages/practitioner/events/[SlotId]/edit/spec.md) | — |
| `/practitioner/spaces` | [`NewSpace`](canvas/NewSpace.html), [`NewSpace2`](canvas/NewSpace2.html), [`NewSpace3`](canvas/NewSpace3.html), [`NewSpace4`](canvas/NewSpace4.html), [`NewSpace5`](canvas/NewSpace5.html), [`NewSpaceQuota`](canvas/NewSpaceQuota.html) | [`DeskWizard`](canvas/DeskWizard.html) | [`SpaceCond`](canvas/SpaceCond.html), [`NewSpaceError`](canvas/NewSpaceError.html), [`NewSpaceNoRent`](canvas/NewSpaceNoRent.html) | — | [spec](../pages/practitioner/spaces/spec.md) | мастер «Новое приміщення» |
| `/practitioner/venues` | [`Halls`](canvas/Halls.html), [`HallRules`](canvas/HallRules.html), [`HallEvening`](canvas/HallEvening.html), [`HallDay`](canvas/HallDay.html), [`AmenEdit`](canvas/AmenEdit.html), [`AmenDetail`](canvas/AmenDetail.html), [`AmenCustom`](canvas/AmenCustom.html), [`AmenTaxonomy`](canvas/AmenTaxonomy.html) | [`DeskHalls`](canvas/DeskHalls.html) | [`NewSpaceNoRent`](canvas/NewSpaceNoRent.html) | — | [spec](../pages/practitioner/venues/spec.md) | список залов и правила аренды |
| `/practitioner/find-space` | **нет доски** | — | — | — | [spec](../pages/practitioner/find-space/spec.md) | привязка снята 23.10 (владелец): доска `FindHall` — «Знайти зал» (зал для занятия), а экран — «Знайти простір»; привязка неверна (#8226) |
| `/practitioner/host-leases` | [`RentRequest`](canvas/RentRequest.html), [`RentLedger`](canvas/RentLedger.html), [`HallDay`](canvas/HallDay.html), [`Halls`](canvas/Halls.html), [`ActualRent`](canvas/ActualRent.html) | — | [`RentLedgerDark`](canvas/RentLedgerDark.html) | — | [spec](../pages/practitioner/host-leases/spec.md) | — |
| `/practitioner/host-leases/new` | [`RentRequest`](canvas/RentRequest.html) | — | — | — | [spec](../pages/practitioner/host-leases/new/spec.md) | — |
| `/practitioner/rent-charges` | [`RentLedger`](canvas/RentLedger.html), [`RentCancel`](canvas/RentCancel.html) | — | — | — | [spec](../pages/practitioner/rent-charges/spec.md) | — |
| `/practitioner/payments` | [`Payments`](canvas/Payments.html), [`PaymentsDark`](canvas/PaymentsDark.html), [`PayProviders`](canvas/PayProviders.html), [`SwipePayments`](canvas/SwipePayments.html) | — | — | D14, D30, D25 | [spec](../pages/practitioner/payments/spec.md) | — |
| `/practitioner/collaborations` | **нет доски** | — | [`LeadersPersonRow`](canvas/LeadersPersonRow.html) | — | [spec](../pages/practitioner/collaborations/spec.md) | привязка снята 23.10 (владелец): `Leaders` — «Ведучі» со списками людей, экран — список приглашений студий; привязка неверна (#8226) |
| `/practitioner/instructors` | [`Leaders`](canvas/Leaders.html), [`LeaderSheet`](canvas/LeaderSheet.html), [`LeaderRemove`](canvas/LeaderRemove.html) | — | [`LeadersPersonRow`](canvas/LeadersPersonRow.html) | — | [spec](../pages/practitioner/instructors/spec.md) | — |
| `/practitioner/students/invite` | [`InviteStudent`](canvas/InviteStudent.html), [`InviteStudentCreated`](canvas/InviteStudentCreated.html) | — | — | — | [spec](../pages/practitioner/students/invite/spec.md) | по DEC-186 I8 — шторка из «Контакти»: форма «Запросити учня» с «Очікують відповіді» и состояние «Запрошення створено» (ссылка + QR, ключ «Готово»); `Invite` — экран приглашённого, не эта форма (#8226) |
| `/practitioner/trust` | **нет доски** | — | — | — | [spec](../pages/practitioner/trust/spec.md) | привязка снята 23.10 (владелец): `RewardRules` — «Нагороди» с правилами, экран — «Довіра» с «Напрям довіри»; привязка неверна (#8226) |
| `/practitioner/profile` | **нет доски** | — | — | — | [spec](../pages/practitioner/profile/spec.md) | привязка снята 23.10 (владелец): `TeachDisc` — выбор «Що викладаю», экран — hero профиля; нужна доска профиля (#8226) |
| `/practitioner/profile/edit` | [`TeachDisc`](canvas/TeachDisc.html), [`TeachDiscDetail`](canvas/TeachDiscDetail.html) | — | — | — | [spec](../pages/practitioner/profile/edit/spec.md) | — |
| `/practitioner/settings` | [`Settings`](canvas/Settings.html), [`Tariff`](canvas/Tariff.html), [`PayProviders`](canvas/PayProviders.html), [`Integrations`](canvas/Integrations.html), [`Policies`](canvas/Policies.html), [`SpaceOffOwner`](canvas/SpaceOffOwner.html) | [`DeskSettings`](canvas/DeskSettings.html) | — | D21, D23, D26 | [spec](../pages/practitioner/settings/spec.md) | — |
| `/practitioner/settings/disciplines` | [`TeachDisc`](canvas/TeachDisc.html), [`TeachDiscDetail`](canvas/TeachDiscDetail.html), [`DiscTaxonomy`](canvas/DiscTaxonomy.html) | — | — | — | [spec](../pages/practitioner/settings/disciplines/spec.md) | — |
| `/practitioner/content` | **нет доски** | — | — | — | [spec](../pages/practitioner/content/spec.md) | только публичная страница; редактор — нет доски; привязка снята 23.10 (владелец): `ContentPage` — публичная страница простору, экран — список «Створити сторінку»; привязка неверна, как `/admin/content` (#8336, #8226) |
| `/practitioner/content/new` | **нет доски** | — | — | — | [spec](../pages/practitioner/content/new/spec.md) | — |
| `/practitioner/content/{Id}` | **нет доски** | — | — | — | [spec](../pages/practitioner/content/[Id]/spec.md) | — |
| `/practitioner/media-library` | **нет доски** | — | — | — | [spec](../pages/practitioner/media-library/spec.md) | — |

### Простір (хост, бывший /admin)

| Маршрут | Телефон | Десктоп | Состояния / связанное | D | Спека | Заметка |
|---|---|---|---|---|---|---|
| `/admin/schedule` | [`Main`](canvas/Main.html), [`MainAlarm`](canvas/MainAlarm.html), [`SlotPause`](canvas/SlotPause.html) | [`DeskSpace`](canvas/DeskSpace.html) | [`SpaceEmpty`](canvas/SpaceEmpty.html), [`HostingRequest`](canvas/HostingRequest.html) | D27 | [spec](../pages/admin/schedule/spec.md) | страница уже ссылается на доску |
| `/admin/schedule/new` | [`EventForm`](canvas/EventForm.html), [`EventWhen`](canvas/EventWhen.html), [`EventWhere`](canvas/EventWhere.html), [`EventWho`](canvas/EventWho.html), [`EventReview`](canvas/EventReview.html), [`EventWherePersonal`](canvas/EventWherePersonal.html), [`EventWherePersonalEmpty`](canvas/EventWherePersonalEmpty.html), [`OrgReqSent`](canvas/OrgReqSent.html) | [`DeskWizard`](canvas/DeskWizard.html), [`EventOrg`](canvas/EventOrg.html), [`EventTeach`](canvas/EventTeach.html), [`EventPayTerms`](canvas/EventPayTerms.html), [`EventOrgReq`](canvas/EventOrgReq.html) | [`ImportSched`](canvas/ImportSched.html), [`DeskWizPay`](canvas/DeskWizPay.html), [`DeskWizReq`](canvas/DeskWizReq.html), [`EventPayTermsNoChannel`](canvas/EventPayTermsNoChannel.html) | — | [spec](../pages/admin/schedule/new/spec.md) | один мастер, один маршрут: те же доски, что у `/practitioner/events/new` |
| `/admin/schedule/{SlotId}/edit` | [`EditOverview`](canvas/EditOverview.html), [`EditWhen`](canvas/EditWhen.html), [`EventPayLocked`](canvas/EventPayLocked.html), [`EditOverviewFeed`](canvas/EditOverviewFeed.html) | — | [`Subst`](canvas/Subst.html), [`SubstReq`](canvas/SubstReq.html), [`EditScopeSheet`](canvas/EditScopeSheet.html), [`EditOverviewClone`](canvas/EditOverviewClone.html) | — | [spec](../pages/admin/schedule/new/spec.md) | та же страница, что `/practitioner/events/{SlotId}/edit` |
| `/admin/schedule/import` | [`ImportSched`](canvas/ImportSched.html), [`ImportAsk`](canvas/ImportAsk.html), [`ImportAskName`](canvas/ImportAskName.html) | — | — | #4335 | [spec](../pages/admin/schedule/import/spec.md) | — |
| `/admin/bookings` | ячейка убирается (21c §2.2), своих досок нет — брони и очередь видны в детали занятия: `EventOwner`, `EventDesk` («Записані», «Ще N · Черга N») | — | — | — | — | убрать (#8329); `Attend` — у `/admin/attendance` |
| `/admin/bookings/new` | форма убирается (21f), своих досок нет — «Нове бронювання» = «+ Додати» в заголовке «Записані» детали занятия: `EventOwnerAdd` | — | — | — | [spec](../pages/admin/bookings/new/spec.md) | убрать (#8329); `SpaceBook` — публичная запись, строка `/s/{Slug}/book/{SlotId}` |
| `/admin/bookings/waitlist` | ячейка убирается (21c §2.2), своих досок нет — очередь в детали занятия: `EventOwner`, `EventDesk` | — | — | — | — | убрать (#8329); `TakeSeat` — действие ленты ученика, в строке `/me/feed` |
| `/admin/attendance` | [`Attend`](canvas/Attend.html), [`AttendDark`](canvas/AttendDark.html) | — | — | — | [spec](../pages/admin/attendance/spec.md) | — |
| `/admin/crm` | [`Students`](canvas/Students.html), [`StudentCard`](canvas/StudentCard.html), [`StudentCardNoContact`](canvas/StudentCardNoContact.html), [`ImportClients`](canvas/ImportClients.html), [`MyStudentCard`](canvas/MyStudentCard.html), [`StudentCardEdit`](canvas/StudentCardEdit.html), [`StudentCardNoAccount`](canvas/StudentCardNoAccount.html) | [`DeskStudents`](canvas/DeskStudents.html), [`DeskMyStudents`](canvas/DeskMyStudents.html), [`DeskPeopleMap`](canvas/DeskPeopleMap.html), [`DeskStudentsNoMore`](canvas/DeskStudentsNoMore.html) | [`MyStudents`](canvas/MyStudents.html), [`MyStudentsEmpty`](canvas/MyStudentsEmpty.html) | D34 | [spec](../pages/admin/crm/spec.md) | — |
| `/admin/crm/new` | [`ImportClients`](canvas/ImportClients.html) | — | — | — | [spec](../pages/admin/crm/new/spec.md) | — |
| `/admin/crm/{ClientId}` | [`StudentCard`](canvas/StudentCard.html), [`StudentCardNoContact`](canvas/StudentCardNoContact.html), [`MyStudentCard`](canvas/MyStudentCard.html), [`StudentCardEdit`](canvas/StudentCardEdit.html), [`StudentCardNoAccount`](canvas/StudentCardNoAccount.html) | [`DeskStudents`](canvas/DeskStudents.html) | — | D34 | [spec](../pages/admin/crm/[ClientId]/spec.md) | — |
| `/admin/memberships` | переадресация на `/me/feed?group=memberships` (#2529), своих досок нет — доски в строке `/me/feed` | — | — | D19, D21, D15 | [spec](../pages/admin/memberships/spec.md) | страницы нет; «Абонементи» — ячейка ленты |
| `/admin/memberships/new` | [`Memberships`](canvas/Memberships.html) | — | — | D19, D21, D15 | [spec](../pages/admin/memberships/new/spec.md) | — |
| `/admin/memberships/plans` | переадресация на `/settings?active=membership-plans` (#6955), своих досок нет — `PlanNew*` у `/admin/memberships/plans/new`, список — в дереве | — | — | D19, D21, D15 | [spec](../pages/admin/memberships/plans/spec.md) | страницы нет; форма нового вида — `/admin/memberships/plans/new` |
| `/admin/memberships/plans/new` | [`PlanNew`](canvas/PlanNew.html), [`PlanNewUnlim`](canvas/PlanNewUnlim.html) | [`ValidationDesk`](canvas/ValidationDesk.html) | — | — | [spec](../pages/admin/memberships/plans/new/spec.md) | — |
| `/admin/payments` | переадресация на `/me/feed?group=payments` (#2479), своих досок нет — доски в строке `/me/feed` | — | — | D14, D30, D25 | [spec](../pages/admin/payments/spec.md) | страницы нет; «Оплати» — ячейка ленты |
| `/admin/payments/checkout` | переадресация в «Оплати», своей формы нет: «Нова оплата» заменена пунктом «Прийняти оплату» в деталі заняття (`PayOnSite`, `PayQr`, `PayQrPaid`, `DeskPayQr`); провайдер не підключений — рядок «QR monobank» неактивний, «Підключіть оплату ›» | — | — | D23 | [spec](../pages/admin/payments/checkout/spec.md) | `Pay` — шторка оплати *учня*, на цей маршрут не привʼязана (22o, 22p) |
| `/admin/shop/products` | переадресация на `/settings?active=shop` (#6956), своих досок нет — `Shop`, `ShopIssue` в строке `/settings` | — | — | D30, D15, D36 | [spec](../pages/admin/shop/products/spec.md) | страницы нет; на доске один экран «Магазин», в приложении два места — #8334 |
| `/admin/shop/products/new` | переадресация на `/me/feed`, своих досок нет — `Shop` в строке `/settings` | — | — | D30, D15, D36 | [spec](../pages/admin/shop/products/new/spec.md) | страницы нет; новый товар — «Новий товар» категории «Магазин» |
| `/admin/shop/orders` | переадресация на `/me/feed?group=orders` (ячейка «Замовлення», только Pro), своих досок нет — `Shop`, `ShopIssue` в строке `/settings` | — | — | D30, D15, D36 | [spec](../pages/admin/shop/orders/spec.md) | страницы нет; ячейка и категория — #8334 |
| `/admin/shop/orders/new` | переадресация на `/me/feed`, своих досок нет — `ShopIssue` в строке `/settings` | — | — | — | [spec](../pages/admin/shop/orders/new/spec.md) | страницы нет; «Нове замовлення» — действие ячейки «Замовлення» |
| `/admin/analytics` | [`Overview`](canvas/Overview.html), [`OverviewEmpty`](canvas/OverviewEmpty.html), [`OverviewTeacher`](canvas/OverviewTeacher.html) | [`DeskOverview`](canvas/DeskOverview.html) | — | — | [spec](../pages/admin/analytics/spec.md) | — |
| `/admin/gamification` | [`RewardRules`](canvas/RewardRules.html), [`Achievements`](canvas/Achievements.html) | — | — | — | [spec](../pages/admin/gamification/spec.md) | — |
| `/admin/learning-paths` | [`Learning`](canvas/Learning.html) | — | — | — | [spec](../pages/admin/learning-paths/spec.md) | — |
| `/admin/practitioners` | переадресация на `/settings?active=leaders` (решение владельца 22.10), своих досок нет — `Leaders`, `Access` в строке `/settings` | — | — | — | [spec](../pages/admin/practitioners/spec.md) | страницы нет; код пока ведёт в ячейку «Викладачі» ленты — дефект #8328, экран должен жить в дереве |
| `/admin/notifications` | ячейка убирается (21c §2.2), своих досок нет — сообщения во «Вхідні» под колокольчиком (D24: `Inbox`, `InboxMsgs`) | — | — | — | — | убрать (#8329); `NotifSettings` — в строке `/settings`, `MsgCatalog` — источник текстов без маршрута (таблица компонентов) |
| `/admin/settings` | переадресация на `/settings` (#6951), своих досок нет — доски в строке `/settings` | — | — | D34 | [spec](../pages/admin/settings/spec.md) | страницы нет |
| `/admin/settings/studio` | переадресация на `/settings?active=space-profile` (#1890), своих досок нет — доски в строке `/settings` | — | — | — | [spec](../pages/admin/settings/studio/spec.md) | страницы нет; «Профіль і сторінка» простору — категория дерева |
| `/admin/settings/disciplines` | переадресация на `/settings?active=space-disciplines` (#1890), своих досок нет — доски в строке `/settings` | — | — | — | [spec](../pages/admin/settings/disciplines/spec.md) | страницы нет; «Дисципліни» простору — категория дерева |
| `/admin/settings/messenger` | переадресация на `/settings?active=messenger` (#1890), своих досок нет — вкладке «Facebook / Instagram» доски нет, `MessengersAgg` — таблица-решение, не экран | — | — | — | [spec](../pages/admin/settings/messenger/spec.md) | страницы нет |
| `/admin/settings/telegram` | переадресация на `/settings?active=telegram` (#1890), своих досок нет — доски в строке `/settings` | — | — | D21, D23, D26 | [spec](../pages/admin/settings/telegram/spec.md) | страницы нет; вкладки «Telegram-бот», «Facebook / Instagram», «Інтеграції» |
| `/admin/settings/billing/plans` | [`Tariff`](canvas/Tariff.html), [`Pricing`](canvas/Pricing.html) | — | — | D51 | [spec](../pages/admin/settings/billing/plans/spec.md) | — |
| `/admin/content` | переадресация на `/settings?active=space-pages` (#6954), своих досок нет — `ContentPage` рисует публичную страницу простору, она в строках `/p/{ActorSlug}/pages/{PageSlug}` и `/pages/{TenantSlug}/{Slug}` | — | — | — | [spec](../pages/admin/content/spec.md) | страницы нет; список «Сторінки студії» — категория дерева, ждёт доски; редактор — нет доски |
| `/admin/content/new` | **нет доски** | — | — | — | [spec](../pages/admin/content/new/spec.md) | — |
| `/admin/content/{Id}` | **нет доски** | — | — | — | [spec](../pages/admin/content/[Id]/spec.md) | — |

### Публичное

| Маршрут | Телефон | Десктоп | Состояния / связанное | D | Спека | Заметка |
|---|---|---|---|---|---|---|
| `/` | [`LandingPhoneHero`](canvas/LandingPhoneHero.html), [`LandingPhoneTeacher`](canvas/LandingPhoneTeacher.html), [`LandingPhoneSpace`](canvas/LandingPhoneSpace.html), [`LandingPhoneStudent`](canvas/LandingPhoneStudent.html), [`LandingPhoneFeatures`](canvas/LandingPhoneFeatures.html), [`LandingPhoneFeaturesOpen`](canvas/LandingPhoneFeaturesOpen.html), [`LandingPhoneTrust`](canvas/LandingPhoneTrust.html), [`LandingPhoneDirections`](canvas/LandingPhoneDirections.html) | [`LandingHero`](canvas/LandingHero.html), [`LandingTeacher`](canvas/LandingTeacher.html), [`LandingSpace`](canvas/LandingSpace.html), [`LandingStudent`](canvas/LandingStudent.html), [`LandingDirections`](canvas/LandingDirections.html), [`LandingFeatures`](canvas/LandingFeatures.html), [`LandingTrust`](canvas/LandingTrust.html) | [`CookieBanner`](canvas/CookieBanner.html) | — | [spec](../pages/index/spec.md) | — |
| `/pricing` | [`PricingPhone`](canvas/PricingPhone.html) | [`Pricing`](canvas/Pricing.html) | — | D51 | [spec](../pages/pricing/spec.md) | — |
| `/bring-flowos` | [`BringFlowOS`](canvas/BringFlowOS.html) | [`BringFlowOS`](canvas/BringFlowOS.html) | [`BringFlowOSError`](canvas/BringFlowOSError.html), [`BringFlowOSDone`](canvas/BringFlowOSDone.html) | — | [spec](../pages/bring-flowos/spec.md) | — |
| `/discover` | переадресация на `/practitioners` (решение владельца 24.10), своих досок нет — `PractitionersPhone`, `Practitioners` в строке `/practitioners` | — | — | — | [spec](../pages/discover/spec.md) | страницы нет; `/discover` вёл в `/me/feed?group=discover`, а такой ячейки в «Актуальне» больше нет; вход в каталог для вошедшего — «Шукати в каталозі ›» в `FeedSearch` и «Знайти ще заняття ›» последней строкой `Actual`, `ActualStudent`, `DeskActual`, `Favorites` |
| `/practitioners` | [`PractitionersPhone`](canvas/PractitionersPhone.html) | [`Practitioners`](canvas/Practitioners.html) | — | — | [spec](../pages/practitioners/spec.md) | — |
| `/contacts` | [`Contacts`](canvas/Contacts.html) | — | — | — | [spec](../pages/contacts/spec.md) | — |
| `/data-deletion` | [`DataDeletion`](canvas/DataDeletion.html), [`DataDeletionStatus`](canvas/DataDeletionStatus.html) | — | — | — | [spec](../pages/data-deletion/spec.md) | — |
| `/privacy, /terms, /offer, /refund-policy` | [`LegalDoc`](canvas/LegalDoc.html), [`PrivacyNext`](canvas/PrivacyNext.html) | [`LegalDesk`](canvas/LegalDesk.html) | — | — | [spec](../pages/privacy/spec.md) | — |
| `/error/403` | [`Error403`](canvas/Error403.html) | [`DeskError403`](canvas/DeskError403.html) | — | — | [spec](../pages/error/403/spec.md) | — |
| `/error/404` | [`Error404`](canvas/Error404.html) | — | — | — | [spec](../pages/error/404/spec.md) | — |
| `/error/500` | [`Error500`](canvas/Error500.html), [`Maintenance`](canvas/Maintenance.html) | — | — | — | [spec](../pages/error/500/spec.md) | — |
| `/p/{slug}` | [`PublicProfile`](canvas/PublicProfile.html), [`PublicProfileQuiet`](canvas/PublicProfileQuiet.html), [`PublicLogin`](canvas/PublicLogin.html), [`TeachDiscPublic`](canvas/TeachDiscPublic.html), [`SpacePropose`](canvas/SpacePropose.html) | [`DeskPublic`](canvas/DeskPublic.html), [`DeskPublicAbout`](canvas/DeskPublicAbout.html), [`DeskPublicGallery`](canvas/DeskPublicGallery.html), [`DeskPublicContact`](canvas/DeskPublicContact.html) | — | D36 | [spec](../pages/p/[slug]/spec.md) | вкладки «Розклад / Про мене / Галерея / Зв'язок» на 1440; в «Зв'язок» у Instagram действие «Відкрити», у Telegram — «Написати», телефон преподавателя не показывается (утверждено 24.10) |
| `/p/{ActorSlug}/pages/{PageSlug}` | [`ContentPage`](canvas/ContentPage.html) | — | — | — | [spec](../pages/p/[ActorSlug]/pages/[PageSlug]/spec.md) | — |
| `/pages/{TenantSlug}/{Slug}` | [`ContentPage`](canvas/ContentPage.html) | — | — | — | [spec](../pages/pages/[TenantSlug]/[Slug]/spec.md) | — |
| `/s/{slug}` | [`SpacePublic`](canvas/SpacePublic.html), [`SpaceSched`](canvas/SpaceSched.html), [`SpaceCond`](canvas/SpaceCond.html), [`SpaceTeachers`](canvas/SpaceTeachers.html), [`SpaceHalls`](canvas/SpaceHalls.html), [`SpacePlans`](canvas/SpacePlans.html), [`SpaceFollow`](canvas/SpaceFollow.html), [`SpacePublicRent`](canvas/SpacePublicRent.html), [`SpaceOff`](canvas/SpaceOff.html) | [`DeskSpacePublic`](canvas/DeskSpacePublic.html) | [`AmenPublic`](canvas/AmenPublic.html), [`SpaceCondDark`](canvas/SpaceCondDark.html) | D51 | [spec](../pages/s/[Slug]/spec.md) | — |
| `/s/{Slug}/classes` | [`SpaceSched`](canvas/SpaceSched.html) | [`DeskSpacePublic`](canvas/DeskSpacePublic.html) | — | D51 | [spec](../pages/s/[Slug]/classes/spec.md) | — |
| `/s/{Slug}/shop` | [`SpaceShop`](canvas/SpaceShop.html), [`SpaceShopItem`](canvas/SpaceShopItem.html) | — | — | — | [spec](../pages/s/[Slug]/shop/spec.md) | — |
| `/s/{Slug}/book/{SlotId}` | [`SpaceBook`](canvas/SpaceBook.html), [`SpaceBookTaken`](canvas/SpaceBookTaken.html), [`SpaceBookCode`](canvas/SpaceBookCode.html), [`BookingLink`](canvas/BookingLink.html), [`CancelDone`](canvas/CancelDone.html) | — | — | — | [spec](../pages/s/[Slug]/book/[SlotId]/spec.md) | — |
| `/s/{Slug}/buy/{PlanId}` | [`BuyPlan`](canvas/BuyPlan.html) | — | — | — | [spec](../pages/s/[Slug]/buy/[PlanId]/spec.md) | — |
| `/events/{SlotId}/book` | [`EventBook`](canvas/EventBook.html) | — | — | — | [spec](../pages/events/[SlotId]/book/spec.md) | — |
| `/embed/s/{Slug}` | [`Widget`](canvas/Widget.html), [`WidgetBook`](canvas/WidgetBook.html), [`WidgetSettings`](canvas/WidgetSettings.html), [`EmbedButton`](canvas/EmbedButton.html) | — | — | — | [spec](../pages/embed/s/[Slug]/spec.md) | — |
| `/payments/mono-terminal/return/{paymentId}` | **нет доски** | — | — | — | [spec](../pages/payments/mono-terminal/return/spec.md) | — |
| `(шторка «Меню»)` | [`Menu`](canvas/Menu.html), [`NavPhoneHost`](canvas/NavPhoneHost.html), [`NavPhoneStudent`](canvas/NavPhoneStudent.html), [`MenuStudent`](canvas/MenuStudent.html), [`MenuTeachDisc`](canvas/MenuTeachDisc.html) | [`DeskMenu`](canvas/DeskMenu.html), [`NavDesk`](canvas/NavDesk.html), [`NavDeskItems`](canvas/NavDeskItems.html), [`Wide`](canvas/Wide.html) | [`NavRules`](canvas/NavRules.html), [`NavProfile`](canvas/NavProfile.html) | D46 | [spec](../pages/workspace/spec.md) | — |

### Платформа

| Маршрут | Телефон | Десктоп | Состояния / связанное | D | Спека | Заметка |
|---|---|---|---|---|---|---|
| `/platform` | — | [`PlatformOverview`](canvas/PlatformOverview.html) | — | — | [spec](../pages/platform/home/spec.md) | — |
| `/platform/audit` | — | [`PlatformAudit`](canvas/PlatformAudit.html) | — | — | [spec](../pages/platform/audit/spec.md) | — |
| `/platform/conversion-leads` | — | [`PlatformLeads`](canvas/PlatformLeads.html) | — | — | [spec](../pages/platform/conversion-leads/spec.md) | — |
| `/platform/feedback` | — | [`PlatformFeedback`](canvas/PlatformFeedback.html) | — | — | [spec](../pages/platform/feedback/spec.md) | — |
| `/platform/integrations` | — | [`PlatformIntegrations`](canvas/PlatformIntegrations.html) | — | — | [spec](../pages/platform/integrations/spec.md) | — |
| `/platform/legal` | — | [`PlatformLegal`](canvas/PlatformLegal.html) | — | — | [spec](../pages/platform/legal/spec.md) | — |
| `/platform/metrics` | — | [`PlatformMetrics`](canvas/PlatformMetrics.html) | — | — | [spec](../pages/platform/metrics/spec.md) | — |
| `/platform/notifications` | — | [`PlatformDelivery`](canvas/PlatformDelivery.html) | — | — | [spec](../pages/platform/notifications/spec.md) | — |
| `/platform/outbox` | — | [`PlatformDelivery`](canvas/PlatformDelivery.html) | — | — | [spec](../pages/platform/outbox/spec.md) | — |
| `/platform/practitioners` | — | [`PlatformTeachers`](canvas/PlatformTeachers.html) | — | — | [spec](../pages/platform/practitioners/spec.md) | — |
| `/platform/privacy-requests` | — | [`PlatformPrivacy`](canvas/PlatformPrivacy.html) | — | — | [spec](../pages/platform/privacy-requests/spec.md) | — |
| `/platform/roles` | — | [`PlatformRoles`](canvas/PlatformRoles.html) | — | — | [spec](../pages/platform/roles/spec.md) | — |
| `/platform/studios` | — | [`PlatformSpaces`](canvas/PlatformSpaces.html) | — | — | [spec](../pages/platform/studios/spec.md) | — |
| `/platform/subscriptions` | — | [`PlatformSubs`](canvas/PlatformSubs.html) | — | — | [spec](../pages/platform/subscriptions/spec.md) | — |
| `/platform/users` | — | [`PlatformUsers`](canvas/PlatformUsers.html) | — | — | [spec](../pages/platform/users/spec.md) | — |

## Компоненты

### Шаблоны: выбор, дата, время, прокрутка

| Компонент | Телефон | Десктоп | Состояния / связанное | D | Спека | Заметка |
|---|---|---|---|---|---|---|
| `FlowSelect` | [`SelectPhone`](canvas/SelectPhone.html), [`SelectPhoneMulti`](canvas/SelectPhoneMulti.html) | [`SelectDesk`](canvas/SelectDesk.html) | [`PickerRules`](canvas/PickerRules.html), [`ScrollRules`](canvas/ScrollRules.html) | — | [spec](../components/FlowSelect/spec.md) | одна компонента, телефон и десктоп отличаются оболочкой; multi — галочки в списке, выбранное — чипы в поле с ×, «Очистити» внизу, поиск от 8 пунктов; код multi ещё нет (D44-K1) |
| `OptionPicker` | [`SelectPhone`](canvas/SelectPhone.html), [`SelectPhoneMulti`](canvas/SelectPhoneMulti.html) | [`SelectDesk`](canvas/SelectDesk.html) | [`PickerRules`](canvas/PickerRules.html) | — | [spec](../components/OptionPicker/spec.md) | заменяется FlowSelect |
| `DisciplineMultiSelect` | [`SelectPhone`](canvas/SelectPhone.html) | [`SelectDesk`](canvas/SelectDesk.html) | [`TeachDisc`](canvas/TeachDisc.html), [`TeachDiscDetail`](canvas/TeachDiscDetail.html), [`DiscTaxonomy`](canvas/DiscTaxonomy.html) | — | [spec](../components/DisciplineMultiSelect/spec.md) | — |
| `DisciplinePicker` | [`SelectPhone`](canvas/SelectPhone.html) | [`SelectDesk`](canvas/SelectDesk.html) | [`TeachDisc`](canvas/TeachDisc.html), [`DiscTaxonomy`](canvas/DiscTaxonomy.html) | — | [spec](../components/DisciplinePicker/spec.md) | — |
| `DisciplineChips` | [`TeachDisc`](canvas/TeachDisc.html), [`TeachDiscPublic`](canvas/TeachDiscPublic.html) | — | [`TeachDiscDetail`](canvas/TeachDiscDetail.html) | — | [spec](../components/DisciplineChips/spec.md) | — |
| `DisciplineGate` | **нет доски** | — | ученические дисциплины | — | [spec](../components/DisciplineGate/spec.md) | — |
| `FlowEntityPicker` | [`SelectPhone`](canvas/SelectPhone.html) | [`SelectDesk`](canvas/SelectDesk.html) | [`PickerRules`](canvas/PickerRules.html) | — | [spec](../components/FlowEntityPicker/spec.md) | — |
| `FlowClientPicker` | [`SelectPhone`](canvas/SelectPhone.html) | [`SelectDesk`](canvas/SelectDesk.html) | [`PickerRules`](canvas/PickerRules.html) | — | [spec](../components/FlowClientPicker/spec.md) | — |
| `FlowProductPicker` | [`SelectPhone`](canvas/SelectPhone.html) | [`SelectDesk`](canvas/SelectDesk.html) | [`PickerRules`](canvas/PickerRules.html) | — | [spec](../components/FlowProductPicker/spec.md) | — |
| `FlowSlotPicker` | [`SelectPhone`](canvas/SelectPhone.html), [`DatePhone`](canvas/DatePhone.html), [`TimePhone`](canvas/TimePhone.html) | [`SelectDesk`](canvas/SelectDesk.html), [`DateTimeDesk`](canvas/DateTimeDesk.html) | [`PickerRules`](canvas/PickerRules.html) | — | [spec](../components/FlowSlotPicker/spec.md) | — |
| `FlowClassCheckoutPicker` | [`SelectPhone`](canvas/SelectPhone.html) | [`SelectDesk`](canvas/SelectDesk.html) | [`PickerRules`](canvas/PickerRules.html) | — | [spec](../components/FlowClassCheckoutPicker/spec.md) | — |
| `FlowShopOrderCheckoutPicker` | [`SelectPhone`](canvas/SelectPhone.html) | [`SelectDesk`](canvas/SelectDesk.html) | [`PickerRules`](canvas/PickerRules.html) | — | [spec](../components/FlowShopOrderCheckoutPicker/spec.md) | — |
| `FlowCalendar` | [`DatePhone`](canvas/DatePhone.html) | [`DateTimeDesk`](canvas/DateTimeDesk.html) | [`PickerRules`](canvas/PickerRules.html) | — | [spec](../components/FlowCalendar/spec.md) | — |
| `FlowCalendarGrid` | [`DatePhone`](canvas/DatePhone.html), [`CalendarMonth`](canvas/CalendarMonth.html) | [`DateTimeDesk`](canvas/DateTimeDesk.html), [`DeskCalMonth`](canvas/DeskCalMonth.html) | — | — | [spec](../components/FlowCalendarGrid/spec.md) | — |
| `FlowMonthGrid` | [`CalendarMonth`](canvas/CalendarMonth.html), [`DatePhone`](canvas/DatePhone.html) | [`DeskCalMonth`](canvas/DeskCalMonth.html), [`DateTimeDesk`](canvas/DateTimeDesk.html) | — | — | [spec](../components/FlowMonthGrid/spec.md) | — |
| `FlowDateTimeField` | [`DatePhone`](canvas/DatePhone.html), [`TimePhone`](canvas/TimePhone.html) | [`DateTimeDesk`](canvas/DateTimeDesk.html) | [`PickerRules`](canvas/PickerRules.html) | — | [spec](../components/FlowDateTimeField/spec.md) | — |
| `FlowTimeField` | [`TimePhone`](canvas/TimePhone.html) | [`DateTimeDesk`](canvas/DateTimeDesk.html) | [`PickerRules`](canvas/PickerRules.html) | — | [spec](../components/FlowTimeField/spec.md) | — |
| `EventTimingFields` | [`DatePhone`](canvas/DatePhone.html), [`TimePhone`](canvas/TimePhone.html), [`EventWhen`](canvas/EventWhen.html) | [`DateTimeDesk`](canvas/DateTimeDesk.html) | [`PickerRules`](canvas/PickerRules.html) | — | [spec](../components/EventTimingFields/spec.md) | — |
| `PlaceSuggestField` | [`EventWhereOut`](canvas/EventWhereOut.html) | [`DeskWizard`](canvas/DeskWizard.html) | — | — | [spec](../components/PlaceSuggestField/spec.md) | — |
| `AddressMapPicker` | [`EventWhereOut`](canvas/EventWhereOut.html) | — | — | — | [spec](../components/AddressMapPicker/spec.md) | — |

### Фильтр, лента, строки

| Компонент | Телефон | Десктоп | Состояния / связанное | D | Спека | Заметка |
|---|---|---|---|---|---|---|
| `FlowFilter` | [`Main`](canvas/Main.html), [`FeedFan`](canvas/FeedFan.html), [`FeedCard`](canvas/FeedCard.html), [`FeedSearch`](canvas/FeedSearch.html), [`FeedNarrowedDark`](canvas/FeedNarrowedDark.html), [`RoleFilter`](canvas/RoleFilter.html), [`Calendar`](canvas/Calendar.html) | [`DeskSpace`](canvas/DeskSpace.html), [`DeskCalWeek`](canvas/DeskCalWeek.html) | [`FlowV4`](canvas/FlowV4.html) | D13, D27, D41 | [spec](../components/FlowFilter/spec.md) | компонент уже ссылается на доску; список сносимого — FlowFilter/spec.md → S2 |
| `FlowFeedToolbar` | [`Main`](canvas/Main.html), [`FeedFan`](canvas/FeedFan.html) | [`DeskSpace`](canvas/DeskSpace.html) | — | D27 | [spec](../components/FlowFeedToolbar/spec.md) | уходит целиком в S2 (QA #8170) |
| `FlowFeedItem` | [`Statuses`](canvas/Statuses.html), [`Main`](canvas/Main.html), [`FeedFull`](canvas/FeedFull.html), [`Swipe`](canvas/Swipe.html) | [`DeskSpace`](canvas/DeskSpace.html) | [`StatesLight`](canvas/StatesLight.html), [`StatesDark`](canvas/StatesDark.html) | D27 | [spec](../components/FlowFeedItem/spec.md) | — |
| `FlowFeedGroupBar` | [`Payments`](canvas/Payments.html), [`PaymentsDark`](canvas/PaymentsDark.html), [`Main`](canvas/Main.html), [`Actual`](canvas/Actual.html) | [`DeskSpace`](canvas/DeskSpace.html), [`DeskActual`](canvas/DeskActual.html) | — | D27 | [spec](../components/FlowFeedGroupBar/spec.md) | — |
| `FlowFeedTerminus` | [`Actual`](canvas/Actual.html), [`ActualDone`](canvas/ActualDone.html) | [`DeskActual`](canvas/DeskActual.html) | — | D27 | [spec](../components/FlowFeedTerminus/spec.md) | — |
| `FlowFeedAssist` | [`Actual`](canvas/Actual.html) | [`DeskActual`](canvas/DeskActual.html) | — | D27 | [spec](../components/FlowFeedAssist/spec.md) | — |
| `AssistRow` | [`Actual`](canvas/Actual.html), [`ActualDone`](canvas/ActualDone.html) | [`DeskActual`](canvas/DeskActual.html) | — | D27 | [spec](../components/AssistRow/spec.md) | — |
| `NeedsActionBlock` | [`Actual`](canvas/Actual.html), [`ActualDone`](canvas/ActualDone.html) | [`DeskActual`](canvas/DeskActual.html) | — | D27 | [spec](../components/NeedsActionBlock/spec.md) | компонент уже ссылается на доску |
| `CalendarDayRow` | [`Calendar`](canvas/Calendar.html), [`CalendarMonth`](canvas/CalendarMonth.html) | [`DeskCalWeek`](canvas/DeskCalWeek.html), [`DeskCalMonth`](canvas/DeskCalMonth.html) | — | — | [spec](../components/CalendarDayRow/spec.md) | — |
| `PublicClassCard` | [`SpaceSched`](canvas/SpaceSched.html), [`SpacePublic`](canvas/SpacePublic.html) | [`DeskSpacePublic`](canvas/DeskSpacePublic.html) | — | D51 | [spec](../components/PublicClassCard/spec.md) | — |
| `ProfileEventRow` | [`PublicProfile`](canvas/PublicProfile.html) | [`DeskPublic`](canvas/DeskPublic.html) | — | D36 | [spec](../components/ProfileEventRow/spec.md) | — |
| `FlowEventFacts` | [`Detail`](canvas/Detail.html), [`EventStudent`](canvas/EventStudent.html), [`EventTeacher`](canvas/EventTeacher.html) | [`EventDesk`](canvas/EventDesk.html) | [`EventFacets`](canvas/EventFacets.html) | — | [spec](../components/FlowEventFacts/spec.md) | — |
| `FlowParticipants` | [`EventTeacher`](canvas/EventTeacher.html), [`EventOwner`](canvas/EventOwner.html), [`EventConfidential`](canvas/EventConfidential.html) | [`EventDesk`](canvas/EventDesk.html) | [`EventFacets`](canvas/EventFacets.html) | — | [spec](../components/FlowParticipants/spec.md) | — |
| `RoleFacetMenu` | [`RoleFilter`](canvas/RoleFilter.html), [`Calendar`](canvas/Calendar.html), [`RoleFilterFollow`](canvas/RoleFilterFollow.html) | — | [`FeedFan`](canvas/FeedFan.html) | — | [spec](../components/RoleFacetMenu/spec.md) | — |

### Шторки и детали

| Компонент | Телефон | Десктоп | Состояния / связанное | D | Спека | Заметка |
|---|---|---|---|---|---|---|
| `DetailSheet` | [`Detail`](canvas/Detail.html), [`SlotPause`](canvas/SlotPause.html), [`BookedSheet`](canvas/BookedSheet.html) | [`DeskActual`](canvas/DeskActual.html), [`EventDesk`](canvas/EventDesk.html) | [`MotionSheet`](canvas/MotionSheet.html), [`FocusSheet`](canvas/FocusSheet.html) | D27 | [spec](../components/DetailSheet/spec.md) | семейство |
| `SlotDetail` | [`SlotPause`](canvas/SlotPause.html), [`Detail`](canvas/Detail.html), [`SlotPaused`](canvas/SlotPaused.html) | [`EventDesk`](canvas/EventDesk.html) | — | — | [spec](../components/SlotDetail/spec.md) | — |
| `EventDetail` | [`EventStudent`](canvas/EventStudent.html), [`EventTeacher`](canvas/EventTeacher.html), [`EventOwner`](canvas/EventOwner.html), [`EventRentOwner`](canvas/EventRentOwner.html), [`EventFollower`](canvas/EventFollower.html), [`EventOwnerLeads`](canvas/EventOwnerLeads.html), [`EventOwnerBooked`](canvas/EventOwnerBooked.html), [`EventOwnerBookedStudent`](canvas/EventOwnerBookedStudent.html), [`EventOwnerSoonOnline`](canvas/EventOwnerSoonOnline.html), [`EventOwnerPast`](canvas/EventOwnerPast.html), [`EventOwnerDraft`](canvas/EventOwnerDraft.html), [`EventStudentUnpaid`](canvas/EventStudentUnpaid.html) | [`EventDesk`](canvas/EventDesk.html), [`DeskPayQr`](canvas/DeskPayQr.html) | [`EventFacets`](canvas/EventFacets.html), [`EventOwnerAdd`](canvas/EventOwnerAdd.html), [`EventOwnerStarted`](canvas/EventOwnerStarted.html), [`EventDeskDark`](canvas/EventDeskDark.html), [`AddByPhoneDone`](canvas/AddByPhoneDone.html), [`PayOnSite`](canvas/PayOnSite.html), [`PayQr`](canvas/PayQr.html), [`PayQrPaid`](canvas/PayQrPaid.html) | — | [spec](../components/EventDetail/spec.md) | — |
| `BookingDetail` | [`Booked`](canvas/Booked.html), [`BookedSheet`](canvas/BookedSheet.html) | [`DeskBooked`](canvas/DeskBooked.html) | [`CancelDone`](canvas/CancelDone.html) | — | [spec](../components/BookingDetail/spec.md) | — |
| `EnrollmentDetail` | [`StudentCard`](canvas/StudentCard.html) | [`DeskStudents`](canvas/DeskStudents.html) | — | D34 | [spec](../components/EnrollmentDetail/spec.md) | — |
| `StudentDetail` | [`StudentCard`](canvas/StudentCard.html), [`StudentCardNoContact`](canvas/StudentCardNoContact.html) | [`DeskStudents`](canvas/DeskStudents.html) | — | D34 | [spec](../components/StudentDetail/spec.md) | — |
| `ClientDetail` | [`StudentCard`](canvas/StudentCard.html) | [`DeskStudents`](canvas/DeskStudents.html) | — | D34 | [spec](../components/ClientDetail/spec.md) | — |
| `CrmClientCard` | [`StudentCard`](canvas/StudentCard.html) | [`DeskStudents`](canvas/DeskStudents.html) | — | D34 | [spec](../components/CrmClientCard/spec.md) | — |
| `CrmClientDetail` | [`StudentCard`](canvas/StudentCard.html) | [`DeskStudents`](canvas/DeskStudents.html) | — | D34 | [spec](../components/CrmClientDetail/spec.md) | — |
| `PractitionerDetail` | [`TeachDiscPublic`](canvas/TeachDiscPublic.html), [`PublicProfile`](canvas/PublicProfile.html) | [`DeskPublic`](canvas/DeskPublic.html) | — | D36 | [spec](../components/PractitionerDetail/spec.md) | — |
| `MembershipDetail` | [`Memberships`](canvas/Memberships.html) | — | — | D19, D21, D15 | [spec](../components/MembershipDetail/spec.md) | — |
| `PaymentDetail` | [`Payments`](canvas/Payments.html) | — | — | D14, D30, D25 | [spec](../components/PaymentDetail/spec.md) | — |
| `OrderDetail` | [`Shop`](canvas/Shop.html), [`ShopIssue`](canvas/ShopIssue.html) | — | — | D30, D15, D36 | [spec](../components/OrderDetail/spec.md) | — |
| `DebtDetail` | [`Payments`](canvas/Payments.html) | — | — | D14, D30, D25 | [spec](../components/DebtDetail/spec.md) | — |
| `CreditDetail` | [`Payments`](canvas/Payments.html) | — | — | D14, D30, D25 | [spec](../components/CreditDetail/spec.md) | — |
| `WaitlistDetail` | [`TakeSeat`](canvas/TakeSeat.html) | — | [`EventQueue`](canvas/EventQueue.html) | — | [spec](../components/WaitlistDetail/spec.md) | — |
| `SessionInterestDetail` | [`Demand`](canvas/Demand.html) | — | — | — | [spec](../components/SessionInterestDetail/spec.md) | — |
| `SpaceDetail` | [`SpacePublic`](canvas/SpacePublic.html) | [`DeskSpacePublic`](canvas/DeskSpacePublic.html) | — | D51 | [spec](../components/SpaceDetail/spec.md) | — |
| `LearningPathDetail` | [`Learning`](canvas/Learning.html) | — | — | — | [spec](../components/LearningPathDetail/spec.md) | — |
| `HostLeaseDetail` | [`RentRequest`](canvas/RentRequest.html), [`RentLedger`](canvas/RentLedger.html) | — | — | — | [spec](../components/HostLeaseDetail/spec.md) | — |
| `RentChargeDetail` | [`RentLedger`](canvas/RentLedger.html), [`RentCancel`](canvas/RentCancel.html) | — | — | — | [spec](../components/RentChargeDetail/spec.md) | — |
| `CollaborationRequestDetail` | [`SpacePropose`](canvas/SpacePropose.html), [`LeaderSheet`](canvas/LeaderSheet.html) | — | — | — | [spec](../components/CollaborationRequestDetail/spec.md) | — |
| `TerminalChargeSheet` | **нет доски** | — | — | — | [spec](../components/TerminalChargeSheet/spec.md) | — |
| `FlowConfirmStep` | [`ConfirmCancel`](canvas/ConfirmCancel.html), [`CancelDone`](canvas/CancelDone.html) | — | — | — | [spec](../components/FlowConfirmStep/spec.md) | — |

### Формы, поля, каркас

| Компонент | Телефон | Десктоп | Состояния / связанное | D | Спека | Заметка |
|---|---|---|---|---|---|---|
| `FlowWizardShell` | [`EventForm`](canvas/EventForm.html), [`NewSpace`](canvas/NewSpace.html) | [`DeskWizard`](canvas/DeskWizard.html) | — | — | [spec](../components/FlowWizardShell/spec.md) | — |
| `FlowForm` | [`ValidationPhone`](canvas/ValidationPhone.html) | [`ValidationDesk`](canvas/ValidationDesk.html) | [`ValidationRules`](canvas/ValidationRules.html) | — | [spec](../components/FlowForm/spec.md) | — |
| `FlowFormSummary` | [`ValidationPhone`](canvas/ValidationPhone.html) | [`ValidationDesk`](canvas/ValidationDesk.html) | [`ValidationRules`](canvas/ValidationRules.html) | — | [spec](../components/FlowFormSummary/spec.md) | компонент уже ссылается на доску |
| `FlowGeneralError` | [`ValidationPhone`](canvas/ValidationPhone.html) | [`ValidationDesk`](canvas/ValidationDesk.html) | [`ValidationRules`](canvas/ValidationRules.html) | — | [spec](../components/FlowGeneralError/spec.md) | — |
| `FlowField` | [`ValidationPhone`](canvas/ValidationPhone.html) | [`ValidationDesk`](canvas/ValidationDesk.html) | [`StatesLight`](canvas/StatesLight.html), [`StatesDark`](canvas/StatesDark.html) | — | [spec](../components/FlowField/spec.md) | — |
| `FlowFieldRow` | [`ValidationPhone`](canvas/ValidationPhone.html) | [`ValidationDesk`](canvas/ValidationDesk.html) | [`StatesLight`](canvas/StatesLight.html) | — | [spec](../components/FlowFieldRow/spec.md) | — |
| `FlowLineField` | [`ValidationPhone`](canvas/ValidationPhone.html) | [`ValidationDesk`](canvas/ValidationDesk.html) | [`StatesLight`](canvas/StatesLight.html), [`StatesDark`](canvas/StatesDark.html) | — | [spec](../components/FlowLineField/spec.md) | — |
| `FlowInput` | [`ValidationPhone`](canvas/ValidationPhone.html) | [`ValidationDesk`](canvas/ValidationDesk.html) | [`StatesLight`](canvas/StatesLight.html), [`StatesDark`](canvas/StatesDark.html) | — | [spec](../components/FlowInput/spec.md) | — |
| `FlowTextarea` | [`ValidationPhone`](canvas/ValidationPhone.html) | [`ValidationDesk`](canvas/ValidationDesk.html) | [`StatesLight`](canvas/StatesLight.html), [`StatesDark`](canvas/StatesDark.html) | — | [spec](../components/FlowTextarea/spec.md) | — |
| `FlowCheckbox` | **нет доски** | — | — | — | [spec](../components/FlowCheckbox/spec.md) | нет доски: собственной доски нет |
| `FlowSegmented` | [`EventWhen`](canvas/EventWhen.html), [`PlanNew`](canvas/PlanNew.html) | — | [`StatesLight`](canvas/StatesLight.html) | — | [spec](../components/FlowSegmented/spec.md) | нет собственной доски; примеры в EventWhen, PlanNew |
| `FlowButton` | **нет доски** | — | [`StatesLight`](canvas/StatesLight.html), [`StatesDark`](canvas/StatesDark.html) | — | [spec](../components/FlowButton/spec.md) | нет доски: только состояния |
| `FlowKeyRow` | [`DockFour`](canvas/DockFour.html), [`EventReview`](canvas/EventReview.html) | — | [`FocusFlow`](canvas/FocusFlow.html) | — | [spec](../components/FlowKeyRow/spec.md) | — |
| `FlowDock` | [`DockFour`](canvas/DockFour.html), [`NavPhoneHost`](canvas/NavPhoneHost.html) | — | [`NavRules`](canvas/NavRules.html) | — | [spec](../components/FlowDock/spec.md) | — |
| `FlowRail` | — | [`NavDesk`](canvas/NavDesk.html), [`NavDeskItems`](canvas/NavDeskItems.html), [`DeskActual`](canvas/DeskActual.html), [`DeskCalMonth`](canvas/DeskCalMonth.html), [`DeskCalWeek`](canvas/DeskCalWeek.html) | [`NavRules`](canvas/NavRules.html) | — | [spec](../components/FlowRail/spec.md) | левая рейка только от 1024 px (D46-N5 / DEC-349), ниже — шапка и док; на телефоне не рисуется |
| `FlowCreatePanel` | [`EventForm`](canvas/EventForm.html) | [`DeskWizard`](canvas/DeskWizard.html) | — | — | [spec](../components/FlowCreatePanel/spec.md) | — |
| `CreateMenu` | [`Menu`](canvas/Menu.html) | — | [`DeskMenu`](canvas/DeskMenu.html) | — | [spec](../components/CreateMenu/spec.md) | — |
| `EventCreateModeSwitch` | [`EventForm`](canvas/EventForm.html) | — | [`EventWhere`](canvas/EventWhere.html) | — | [spec](../components/EventCreateModeSwitch/spec.md) | — |
| `EventWizardQuotaIndicator` | [`EventWhereOnline`](canvas/EventWhereOnline.html), [`EventWhereQuota`](canvas/EventWhereQuota.html) | — | [`NewSpaceQuota`](canvas/NewSpaceQuota.html) | — | [spec](../components/EventWizardQuotaIndicator/spec.md) | — |
| `ContentBlockEditor` | **нет доски** | — | — | — | [spec](../components/ContentBlockEditor/spec.md) | — |
| `FlowCard` | **нет доски** | — | [`StatesLight`](canvas/StatesLight.html), [`StatesDark`](canvas/StatesDark.html) | — | [spec](../components/FlowCard/spec.md) | — |
| `FlowDataGrid` | **нет доски** | — | — | — | [spec](../components/FlowDataGrid/spec.md) | — |
| `FlowUpload` | [`UploadCropAvatar`](canvas/UploadCropAvatar.html), [`UploadCropWide`](canvas/UploadCropWide.html), [`UploadCropFree`](canvas/UploadCropFree.html), [`UploadUploading`](canvas/UploadUploading.html), [`UploadError`](canvas/UploadError.html) | — | — | — | [spec](../components/FlowUpload/spec.md) | кадрование: `Square` (аватар), `Wide` 16:9 (обкладинка, фото залу), `Free` (галерея) — шторка с одним ключом «Готово» и повзунком масштаба; загрузка (прев’ю на месте фото, ключ «Готово» отключён) и ошибка «завелике фото» с повтором |
| `OgImagePicker` | [`SpacePage`](canvas/SpacePage.html) | — | — | — | [spec](../components/OgImagePicker/spec.md) | D23 |
| `SeoPreviewCard` | [`SpacePage`](canvas/SpacePage.html) | — | — | — | [spec](../components/SeoPreviewCard/spec.md) | — |

### Оболочка, навигация, состояния

| Компонент | Телефон | Десктоп | Состояния / связанное | D | Спека | Заметка |
|---|---|---|---|---|---|---|
| `FlowTopBar` | [`NavPhoneHost`](canvas/NavPhoneHost.html), [`NavPhoneStudent`](canvas/NavPhoneStudent.html) | [`NavDesk`](canvas/NavDesk.html), [`NavDeskItems`](canvas/NavDeskItems.html) | [`NavRules`](canvas/NavRules.html) | — | [spec](../components/FlowTopBar/spec.md) | — |
| `FlowAccountMenu` | [`NavProfile`](canvas/NavProfile.html) | [`NavDeskItems`](canvas/NavDeskItems.html) | [`NavRules`](canvas/NavRules.html) | — | [spec](../components/FlowAccountMenu/spec.md) | — |
| `AuthDock` | [`SignInCode`](canvas/SignInCode.html), [`SignInMore`](canvas/SignInMore.html) | [`DeskSignIn`](canvas/DeskSignIn.html) | — | — | [spec](../components/AuthDock/spec.md) | — |
| `AuthLangTheme` | [`SignInMore`](canvas/SignInMore.html) | [`DeskSignIn`](canvas/DeskSignIn.html) | — | — | [spec](../components/AuthLangTheme/spec.md) | — |
| `FlowLanguageSwitcher` | [`Profile`](canvas/Profile.html) | — | — | — | [spec](../components/FlowLanguageSwitcher/spec.md) | — |
| `FlowThemeSwitch` | [`Profile`](canvas/Profile.html) | — | — | — | [spec](../components/FlowThemeSwitch/spec.md) | — |
| `FlowAppView` | **нет доски** | — | — | — | [spec](../components/FlowAppView/spec.md) | — |
| `FlowMasterDetail` | [`TabletSplit`](canvas/TabletSplit.html), [`TabletStudents`](canvas/TabletStudents.html), [`TabletInbox`](canvas/TabletInbox.html) | [`DeskActual`](canvas/DeskActual.html), [`DeskInbox`](canvas/DeskInbox.html), [`DeskStudents`](canvas/DeskStudents.html) | — | D27, D34 | [spec](../components/FlowMasterDetail/spec.md) | — |
| `SettingsShell` | [`Settings`](canvas/Settings.html) | [`DeskSettings`](canvas/DeskSettings.html) | — | D34 | [spec](../components/SettingsShell/spec.md) | — |
| `SettingsCategoryDrum` | [`Settings`](canvas/Settings.html) | [`DeskSettings`](canvas/DeskSettings.html) | — | D34 | [spec](../components/SettingsCategoryDrum/spec.md) | — |
| `FlowEmptyState` | [`SpaceEmpty`](canvas/SpaceEmpty.html), [`InboxEmpty`](canvas/InboxEmpty.html), [`InboxMsgsEmpty`](canvas/InboxMsgsEmpty.html), [`MyStudentsEmpty`](canvas/MyStudentsEmpty.html), [`MyTeachersEmpty`](canvas/MyTeachersEmpty.html), [`OverviewEmpty`](canvas/OverviewEmpty.html) | — | [`StatesLight`](canvas/StatesLight.html) | — | [spec](../components/FlowEmptyState/spec.md) | — |
| `FlowErrorState` | [`Error500`](canvas/Error500.html), [`ConnLost`](canvas/ConnLost.html), [`ConnOffline`](canvas/ConnOffline.html) | — | — | — | [spec](../components/FlowErrorState/spec.md) | — |
| `FlowLoadingScreen` | **нет доски** | — | — | — | [spec](../components/FlowLoadingScreen/spec.md) | — |
| `FlowSkeleton` | **нет доски** | — | [`StatesLight`](canvas/StatesLight.html) | — | [spec](../components/FlowSkeleton/spec.md) | — |
| `FlowSpinner` | **нет доски** | — | [`MotionTokens`](canvas/MotionTokens.html) | — | [spec](../components/FlowSpinner/spec.md) | — |
| `FlowPlate` | [`ConnLost`](canvas/ConnLost.html), [`ConnReloaded`](canvas/ConnReloaded.html), [`MainAlarm`](canvas/MainAlarm.html) | — | — | — | [spec](../components/FlowPlate/spec.md) | — |
| `FlowRing` | **нет доски** | — | [`StatesLight`](canvas/StatesLight.html) | — | [spec](../components/FlowRing/spec.md) | — |
| `FlowAccordion` | **нет доски** | — | — | — | [spec](../components/FlowAccordion/spec.md) | — |
| `FlowAvatar` | [`Profile`](canvas/Profile.html), [`Leaders`](canvas/Leaders.html), [`Students`](canvas/Students.html) | — | [`A11yChecklist`](canvas/A11yChecklist.html) | — | [spec](../components/FlowAvatar/spec.md) | — |
| `FlowIcon` | [`AppIcons`](canvas/AppIcons.html), [`IconAudit`](canvas/IconAudit.html) | — | [`StatesLight`](canvas/StatesLight.html) | — | [spec](../components/FlowIcon/spec.md) | только глифы с досок AppIcons/IconAudit; новый глиф без доски — нет доски |
| `FlowWordmark` | [`Welcome`](canvas/Welcome.html), [`LandingPhoneHero`](canvas/LandingPhoneHero.html) | [`LandingHero`](canvas/LandingHero.html) | — | — | [spec](../components/FlowWordmark/spec.md) | — |
| `NinGyoshoFavicon` | [`AppIcons`](canvas/AppIcons.html) | — | — | — | [spec](../components/NinGyoshoFavicon/spec.md) | — |
| `RedirectToSignIn` | [`SignInCode`](canvas/SignInCode.html) | [`DeskSignIn`](canvas/DeskSignIn.html) | — | — | [spec](../components/RedirectToSignIn/spec.md) | — |
| `CookieConsent` | [`CookieBanner`](canvas/CookieBanner.html) | — | — | — | [spec](../components/CookieConsent/spec.md) | — |
| `InstallPrompt` | [`InstallApp`](canvas/InstallApp.html) | — | — | — | [spec](../components/InstallPrompt/spec.md) | — |
| `PasskeyPrompt` | [`Security`](canvas/Security.html) | — | — | — | [spec](../components/PasskeyPrompt/spec.md) | — |
| `TeacherContactConsent` | [`TeacherShare`](canvas/TeacherShare.html), [`MyTeachers`](canvas/MyTeachers.html) | — | — | DEC-153 | [spec](../components/TeacherContactConsent/spec.md) | — |
| `Gallery` | **нет доски** | — | — | — | [spec](../components/Gallery/spec.md) | — |
| `SocialLinks` | [`PublicProfile`](canvas/PublicProfile.html) | [`DeskPublic`](canvas/DeskPublic.html) | — | D36 | [spec](../components/SocialLinks/spec.md) | — |
| `SocialLinksSettings` | [`Settings`](canvas/Settings.html) | — | — | — | [spec](../components/SocialLinksSettings/spec.md) | — |
| `Profile` | [`Profile`](canvas/Profile.html), [`PublicProfile`](canvas/PublicProfile.html) | [`DeskPublic`](canvas/DeskPublic.html) | — | D36 | [spec](../components/Profile/spec.md) | — |
| `EmailLetter` | [`MailReceipt`](canvas/MailReceipt.html), [`MailRequired`](canvas/MailRequired.html) | [`MailReceiptDark`](canvas/MailReceiptDark.html) | — | — | [spec](../components/EmailLetter/spec.md) | — |
| `ConversionForm` | [`BringFlowOS`](canvas/BringFlowOS.html) | [`BringFlowOS`](canvas/BringFlowOS.html) | [`BringFlowOSError`](canvas/BringFlowOSError.html), [`BringFlowOSDone`](canvas/BringFlowOSDone.html) | — | [spec](../components/ConversionForm/spec.md) | — |

### Настройки (тела)

| Компонент | Телефон | Десктоп | Состояния / связанное | D | Спека | Заметка |
|---|---|---|---|---|---|---|
| `BookingSettingsBody` | [`Policies`](canvas/Policies.html) | — | — | — | [spec](../components/BookingSettingsBody/spec.md) | D23 |
| `BookingWidgetSettings` | [`WidgetSettings`](canvas/WidgetSettings.html) | — | — | — | [spec](../components/BookingWidgetSettings/spec.md) | — |
| `SpaceBookingSettingsBody` | [`Policies`](canvas/Policies.html) | — | — | — | [spec](../components/SpaceBookingSettingsBody/spec.md) | D23 |
| `InstructorsSettingsBody` | [`Leaders`](canvas/Leaders.html), [`LeaderSheet`](canvas/LeaderSheet.html) | — | — | — | [spec](../components/InstructorsSettingsBody/spec.md) | — |
| `NotificationsSettingsBody` | [`NotifSettings`](canvas/NotifSettings.html), [`QuietHours`](canvas/QuietHours.html), [`PushAsk`](canvas/PushAsk.html) | — | — | — | [spec](../components/NotificationsSettingsBody/spec.md) | — |
| `PaymentsSettingsBody` | [`PayProviders`](canvas/PayProviders.html) | — | — | — | [spec](../components/PaymentsSettingsBody/spec.md) | — |
| `PeopleSettingsBody` | [`Access`](canvas/Access.html), [`AccessSheet`](canvas/AccessSheet.html) | [`DeskSettings`](canvas/DeskSettings.html) | — | D34 | [spec](../components/PeopleSettingsBody/spec.md) | — |
| `PersonalInfoSettingsBody` | [`Profile`](canvas/Profile.html) | — | — | — | [spec](../components/PersonalInfoSettingsBody/spec.md) | — |
| `RolesSettingsBody` | [`Access`](canvas/Access.html), [`AccessSheet`](canvas/AccessSheet.html) | [`DeskSettings`](canvas/DeskSettings.html) | — | D34 | [spec](../components/RolesSettingsBody/spec.md) | — |
| `RoomsSettingsBody` | [`Halls`](canvas/Halls.html), [`HallRules`](canvas/HallRules.html) | — | — | — | [spec](../components/RoomsSettingsBody/spec.md) | — |
| `SecuritySettingsBody` | [`Security`](canvas/Security.html) | — | — | — | [spec](../components/SecuritySettingsBody/spec.md) | — |
| `ShopSettingsBody` | [`Shop`](canvas/Shop.html) | — | — | D30, D15, D36 | [spec](../components/ShopSettingsBody/spec.md) | — |
| `StudioSettingsBody` | [`SpacePage`](canvas/SpacePage.html), [`Policies`](canvas/Policies.html) | — | — | — | [spec](../components/StudioSettingsBody/spec.md) | — |
| `SubscriptionSettingsBody` | [`Tariff`](canvas/Tariff.html) | — | — | — | [spec](../components/SubscriptionSettingsBody/spec.md) | — |
| `TelegramSettingsBody` | [`Integrations`](canvas/Integrations.html), [`MsgTelegram`](canvas/MsgTelegram.html) | — | — | D21, D23, D26 | [spec](../components/TelegramSettingsBody/spec.md) | — |

## Доски без строки: отклонённые, отложенные, системные

Эти доски **не источник** для экрана: либо отклонены, либо отложены, либо описывают системные вещи без своего маршрута.

| Доска | Статус |
|---|---|
| `PublicGlass`, `PublicFill` | отклонено (варианты `/p`; принято «тоноване скло» → `PublicProfile`) |
| `RoleHeader`, `RoleHeaderOpen`, `RoleFloat` | отклонено (варианты контекста роли) |
| `TriskelionAdapt`, `TriskelionB` | отложено 2026-10-13, остаётся текущий знак (D33) |
| `MsgPush`, `MsgSms`, [`MsgTelegram`](canvas/MsgTelegram.html), [`MsgCatalog`](canvas/MsgCatalog.html) | тексты сообщений по каналам (D42): нет маршрута, источник текстов |
| [`Cursors`](canvas/Cursors.html) | курсоры по действию (D41) |
| `ScreenMap*` | карты экранов: из них собран этот индекс; строка карты ведёт на доску |
