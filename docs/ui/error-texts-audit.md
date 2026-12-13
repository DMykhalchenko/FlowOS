# Error texts — the audit of the `DomainErrorCodes` keys against D45-V5 and the tone of D42 (#7653)

Trace ID: TRC-UI-ERROR-TEXTS-001

Every key of `DomainErrorLocalizer` (Ukrainian and English), read on 2026-12-13. DEC-348 item 7 counted 262 keys on 2026-10-13; there are **584** now, and the table is of those. Both languages hold the same keys.

**The rule (D45-V5):** a text says what is wrong and how to fix it, in words, without «Помилка!», without «невалідне», without blaming the person. A key whose problem is not the person's to fix (a record that was not found, a state that has moved, a provider or system fact) says what happened and is marked below as **not fixable by the person**.

## Result

| Decision | Keys | What it means |
|---|---|---|
| Text states the fix, the rule or the limit | 336 | read, kept |
| **Rewritten** | 62 | named the problem («недійсний», «некоректний», «задовгий», «забагато», «невідомий») and no way out; now says what to do — the list below, uk and en |
| Not fixable by the person | 186 | a state of the thing (not found, already done, closed, expired, not yours) or a system and provider fact; the text says what happened and nothing blames the person — the list below |

## How a key was decided

1. `F` — the uk text carries an instruction («оберіть», «скоротіть», «зверніться»), a limit («до 30 символів», «щонайбільше») or a rule («має бути…», «лише…»).
2. `R` — the text names a field problem and stops there, and the fix is known from the key and the surrounding form: pick from the list, shorten, check the value, keep it once. Where the exact format is not fixed by the domain (a phone, a date in an import row) the text says to check the value and does not invent a format.
3. `N` — everything else; each is a state or a system fact (below, with the kind).

The split was made by reading the uk text with a keyword pass and then every key that the pass put in `N` or left unclear was read by hand; a key that reads as `N` here but could carry a pointer is a candidate for the next pass, not a defect of this one.

## Rewritten

| Key | Before (uk) | After (uk) | After (en) |
|---|---|---|---|
| `Tenant.InvalidTelephone` | Номер телефону студії недійсний. | Не вдалося розпізнати номер телефону студії. Перевірте його й спробуйте ще раз. | We could not read the studio phone number. Check it and try again. |
| `Tenant.InvalidBillingContactEmail` | Ця email-адреса недійсна. | Не вдалося розпізнати цю email-адресу. Перевірте, чи немає помилки в написанні. | We could not read that email address. Check it for a typo. |
| `Tenant.SocialLinkInvalid` | Це не схоже ні на нік, ні на посилання цієї мережі. | Це не схоже ні на нік, ні на посилання цієї мережі. Вкажіть нік або вставте повне посилання. | That is neither a handle nor a link for this network. Enter a handle or paste the full link. |
| `Tenant.GalleryItemInvalid` | Це фото недійсне. | Це фото не вдалося прийняти. Завантажте інше. | We could not accept that photo. Upload another one. |
| `Tenant.LogoRefRequired` | Не вдалося зберегти логотип студії. | Не вдалося зберегти логотип студії. Завантажте його ще раз. | The studio logo could not be saved. Upload it again. |
| `Place.AmenityKeyInvalid` | Некоректний ключ умови. | Такої умови немає. Оберіть умову зі списку. | There is no such amenity. Pick one from the list. |
| `Place.AmenityDetailMismatch` | Для цієї умови така деталь не передбачена. | Для цієї умови така деталь не передбачена. Приберіть деталь або оберіть іншу умову. | This amenity does not take that detail. Remove the detail or pick another amenity. |
| `Place.AmenityDetailAmbiguous` | Для однієї умови вказано кілька деталей. | Для однієї умови вказано кілька деталей. Залиште одну. | More than one detail is given for one amenity. Keep one. |
| `Place.AmenityShelterOutcomeInvalid` | Невідоме правило на час тривоги. | Невідоме правило на час тривоги. Оберіть правило зі списку. | Unknown rule for an alarm. Pick one from the list. |
| `Place.AmenityChoiceUnknown` | Такого варіанта для цієї умови немає. | Такого варіанта для цієї умови немає. Оберіть один зі списку. | That option does not exist for this amenity. Pick one from the list. |
| `Place.AmenityDuplicate` | Одна умова вказана двічі. | Одна умова вказана двічі. Залиште її один раз. | An amenity is listed twice. Keep it once. |
| `Place.OwnAmenityDuplicate` | Така своя умова вже є. | Така своя умова вже є. Змініть назву або приберіть дубль. | That own amenity is already there. Change the name or remove the duplicate. |
| `Place.NearbyKindInvalid` | Невідомий вид того, що поруч. | Невідомий вид того, що поруч. Оберіть вид зі списку. | Unknown kind of what is nearby. Pick one from the list. |
| `Place.NearbyPlaceInvalid` | Невідоме місце: «у будівлі» чи «у дворі». | Невідоме місце. Оберіть «у будівлі» чи «у дворі». | Unknown place. Choose «in the building» or «in the yard». |
| `Place.UnderNameDuplicate` | Один рядок вказано двічі. | Один рядок вказано двічі. Залиште його один раз. | One line is chosen twice. Keep it once. |
| `Place.OwnAmenityGroupUnknown` | Такої групи немає. | Такої групи немає. Оберіть групу зі списку. | That group does not exist. Pick one from the list. |
| `HallSeek.NeedsInvalid` | Забагато побажань або одне з них задовге. | Забагато побажань або одне з них задовге. Скоротіть їх. | Too many wishes, or one of them is too long. Shorten them. |
| `HallSeek.DisciplineInvalid` | Напрям задовгий. | Напрям задовгий. Скоротіть його. | The discipline is too long. Shorten it. |
| `Conversations.MessageTooLong` | Повідомлення довше за 2000 символів. | Повідомлення довше за 2000 символів. Скоротіть його або надішліть двома. | The message is longer than 2,000 characters. Shorten it or send it in two. |
| `Conversations.TooManyRecipients` | Занадто багато одержувачів для одного надсилання. | Занадто багато одержувачів для одного надсилання. Розділіть надсилання на кілька. | Too many recipients for one send. Split it into several. |
| `Conversations.TemplateTitleTooLong` | Назва шаблону задовга. | Назва шаблону задовга. Скоротіть її. | The template title is too long. Shorten it. |
| `Conversations.TemplateSubstitutionUnknown` | У шаблоні є підстановка, якої не існує. | У шаблоні є підстановка, якої не існує. Приберіть її або оберіть зі списку. | The template uses a substitution that does not exist. Remove it or pick one from the list. |
| `Conversations.TeamTooManyMentions` | У повідомленні забагато згаданих людей. | У повідомленні забагато згаданих людей. Залиште лише потрібних. | Too many people are mentioned in one message. Keep only the ones you need. |
| `Conversations.ContextInvalid` | Не вдалося прикріпити заняття до повідомлення. | Не вдалося прикріпити заняття до повідомлення. Надішліть без нього або оберіть інше заняття. | The class could not be attached to the message. Send it without, or pick another class. |
| `Gift.CodeInvalid` | Це не код подарунка. | Це не код подарунка. Перевірте код і введіть його ще раз. | This is not a gift code. Check the code and enter it again. |
| `Gift.Invalid` | Подарунок не вдалося створити: бракує даних. | Подарунок не вдалося створити: бракує даних. Заповніть усі поля й спробуйте ще раз. | The gift could not be created: data is missing. Fill in all fields and try again. |
| `Gift.PlanNameInvalid` | Назва абонемента порожня або задовга. | Назва абонемента порожня або задовга. Вкажіть коротшу назву. | The plan name is empty or too long. Enter a shorter one. |
| `Schedule.RecurrenceFrequencyInvalid` | Періодичність серії недійсна. | Не вдалося визначити, як часто повторювати серію. Оберіть періодичність зі списку. | We could not tell how often the series repeats. Pick a frequency from the list. |
| `Schedule.SlotCapacityExceedsHall` | Місткість заняття перевищує місткість залу. | Місткість заняття перевищує місткість залу. Зменште її або оберіть більший зал. | Slot capacity exceeds the hall capacity. Lower it or pick a bigger hall. |
| `Schedule.InstructorUnavailable` | Цей викладач уже веде інше заняття в цей час. | Цей викладач уже веде інше заняття в цей час. Оберіть інший час або іншого викладача. | This instructor already leads another class at that time. Pick another time or another instructor. |
| `Schedule.PractitionerCalendarUnavailable` | Цей практик недоступний у цей час. | Цей практик недоступний у цей час. Оберіть інший час. | This practitioner is unavailable at that time. Pick another time. |
| `Schedule.RecurrenceCountExceedsMax` | Серія не може містити понад 52 заняття. | Серія не може містити понад 52 заняття. Зробіть її коротшою. | A series cannot contain more than 52 occurrences. Make it shorter. |
| `Schedule.RecurrenceUntilBeforeStart` | Дата завершення серії не може передувати першому заняттю. | Дата завершення серії не може передувати першому заняттю. Оберіть пізнішу дату. | The series end date cannot be before the first occurrence. Pick a later date. |
| `Schedule.RecurrenceDatesDuplicate` | Один і той самий день обрано двічі. | Один і той самий день обрано двічі. Залиште його один раз. | The same day was picked twice. Keep it once. |
| `Schedule.ImportTitleRequired` | Немає назви заняття. | У цьому рядку немає назви заняття. Додайте її. | This row has no class title. Add one. |
| `Schedule.ImportDateUnparseable` | Не вдалося прочитати дату. | Не вдалося прочитати дату. Перевірте її в цьому рядку. | Could not read the date. Check it in this row. |
| `Schedule.ImportStartTimeUnparseable` | Не вдалося прочитати час початку. | Не вдалося прочитати час початку. Перевірте його в цьому рядку. | Could not read the start time. Check it in this row. |
| `Schedule.ImportEndTimeUnparseable` | Не вдалося прочитати час завершення. | Не вдалося прочитати час завершення. Перевірте його в цьому рядку. | Could not read the end time. Check it in this row. |
| `Schedule.ImportTimeRangeInvalid` | Час завершення не пізніший за час початку. | Час завершення не пізніший за час початку. Вкажіть пізніший час завершення. | The end time is not later than the start time. Enter a later end time. |
| `Schedule.ImportDisciplineRequired` | Не вказано дисципліну. | У цьому рядку не вказано дисципліну. Додайте її. | This row has no discipline. Add one. |
| `Schedule.ImportDisciplineUnknown` | Такої дисципліни немає в довіднику. | Такої дисципліни немає в довіднику. Вкажіть дисципліну з довідника. | That discipline is not in the taxonomy. Use one from the list. |
| `Schedule.ImportPriceUnparseable` | Не вдалося прочитати ціну. | Не вдалося прочитати ціну. Перевірте її в цьому рядку. | Could not read the price. Check it in this row. |
| `Schedule.ImportLeaderUnknown` | Немає серед викладачів та інструкторів простору. | Немає серед викладачів та інструкторів простору. Вкажіть того, хто є в списку. | Not among the teachers and instructors of the space. Use one who is on the list. |
| `Schedule.ImportRowIsHeader` | Схоже на рядок із назвами стовпців, а не на заняття. | Схоже на рядок із назвами стовпців, а не на заняття. Приберіть його з файлу. | Looks like a row of column titles, not a class. Remove it from the file. |
| `Crm.ClientEmailInvalid` | Електронна адреса клієнта недійсна. | Не вдалося розпізнати електронну адресу клієнта. Перевірте її. | We could not read the client's email address. Check it. |
| `Crm.ClientPhoneInvalid` | Номер телефону клієнта недійсний. | Не вдалося розпізнати номер телефону клієнта. Перевірте його. | We could not read the client's phone number. Check it. |
| `LeaderAdd.PhoneInvalid` | Цей номер телефону недійсний. | Не вдалося розпізнати цей номер телефону. Перевірте його. | We could not read this phone number. Check it. |
| `Student.TeacherContactPhoneInvalid` | Цей номер телефону недійсний. | Не вдалося розпізнати цей номер телефону. Перевірте його. | We could not read that phone number. Check it. |
| `Student.TeacherContactEmailInvalid` | Ця email-адреса недійсна. | Не вдалося розпізнати цю email-адресу. Перевірте її. | We could not read that email address. Check it. |
| `Media.UploadEmpty` | Файл порожній. | Файл порожній. Оберіть інший. | The file is empty. Pick another one. |
| `Media.UploadTooLarge` | Файл завеликий. | Файл завеликий. Оберіть менший або стисніть його. | The file is too large. Pick a smaller one or compress it. |
| `Relationships.InviteeNameTooLong` | Ім’я задовге. | Ім’я задовге. Скоротіть його. | That name is too long. Shorten it. |
| `LearningPath.StepDisciplineTooLong` | Назва дисципліни задовга. | Назва дисципліни задовга. Скоротіть її. | That discipline name is too long. Shorten it. |
| `Legal.LocaleInvalid` | Мова тексту вказана невірно. | Мову тексту не розпізнано. Оберіть мову зі списку. | The text language was not recognised. Pick one from the list. |
| `Relationships.TooManyOpenRequests` | У вас уже забагато відкритих запитів до цього практика. | У вас уже забагато відкритих запитів до цього практика. Дочекайтеся відповіді на один із них. | You already have too many open requests to this practitioner. Wait for an answer to one of them. |
| `Relationships.TooManyOpenRecommendations` | У вас уже забагато відкритих рекомендацій для цього адресата. | У вас уже забагато відкритих рекомендацій для цього адресата. Дочекайтеся відповіді на одну з них. | You already have too many open recommendations for this recipient. Wait for an answer to one of them. |
| `LearningPath.AudienceInvalid` | Цей учень не підходить для такого плану. | Цей учень не підходить для такого плану. Оберіть іншого учня або інший план. | That student does not fit this kind of plan. Pick another student or another plan. |
| `Enrollment.LevelOutOfRange` | Такого рівня в плані немає. | Такого рівня в плані немає. Оберіть рівень зі списку. | The plan has no such level. Pick one from the list. |
| `LearningPath.LevelNameDuplicate` | Два рівні не можуть називатися однаково. | Два рівні не можуть називатися однаково. Змініть одну з назв. | Two levels cannot have the same name. Change one of them. |
| `Practitioner.SocialLinkInvalid` | Це не схоже ні на нік, ні на посилання цієї мережі. | Це не схоже ні на нік, ні на посилання цієї мережі. Вкажіть нік або вставте повне посилання. | That is neither a handle nor a link for this network. Enter a handle or paste the full link. |
| `Membership.InvalidValidityPeriod` | Недійсний строк дії абонемента. | Строк дії абонемента вказано некоректно. Перевірте кількість днів і спробуйте ще раз. | The membership validity period is not right. Check the number of days and try again. |
| `Notification.EmailAddressInvalid` | Адреса електронної пошти отримувача недійсна. | Не вдалося розпізнати адресу електронної пошти отримувача. Перевірте її. | We could not read the recipient's email address. Check it. |

## Not fixable by the person

| Key | Kind | Text (uk) |
|---|---|---|
| `Tenant.Suspended` | state | Акаунт студії призупинено. |
| `Tenant.ContextRequired` | system | Студію не визначено. |
| `Tenant.SlugNotFound` | state | Студію не знайдено. |
| `Tenant.BookingNotOpen` | state | Запис на заняття ще не відкрито. |
| `Tenant.GalleryItemExists` | state | Це фото вже в галереї. |
| `Tenant.GalleryItemNotFound` | state | Цього фото немає в галереї. |
| `HallRental.WindowTaken` | state | Цей час у залі вже зайнятий підтвердженою орендою. |
| `HallSeekOffer.AlreadyOffered` | state | Цей зал уже запропоновано на цей запит. |
| `HallSeekOffer.HallDoesNotFit` | state | Цей зал не підходить під запит: замало місць або ціна вища за обрану викладачем. |
| `HallSeekOffer.NotOffered` | state | Ця пропозиція вже не діє: на неї відповіли, або запит закрито. |
| `RentalTerms.ConfirmationInvalid` | system | Невідомий спосіб підтвердження запитів. |
| `HallRental.NotFound` | state | Запит на оренду не знайдено. |
| `HallRental.NotPending` | state | На цей запит уже дано відповідь. |
| `HallRental.AlreadyTerminal` | state | Цю оренду вже скасовано або відхилено. |
| `SlotHosting.NotFound` | state | Запит на заняття не знайдено. |
| `SlotHosting.NotPending` | state | На цей запит уже дано відповідь. |
| `Schedule.ClassCancelled` | state | Заняття скасовано. |
| `Schedule.ClassAlreadyOnline` | state | Це заняття вже проходить онлайн. |
| `Schedule.NoLeaseForHall` | state | У вас немає оренди цього залу на цей час. |
| `Schedule.OnlineClassHasNoVenue` | state | Онлайн-заняття не має залу чи адреси: місце — це посилання. |
| `Schedule.HybridClassRequiresPlace` | state | Для заняття «онлайн + офлайн» потрібен зал або адреса, а також посилання. |
| `Schedule.SlotHasAVenue` | state | Місце цього заняття визначає студія, адресу тут не задають. |
| `Schedule.SlotAlreadyPaused` | state | Заняття вже на паузі. |
| `Schedule.SlotNotPaused` | state | Заняття не на паузі. |
| `Schedule.SlotNotInAlarm` | state | Заняття не під тривогою. |
| `Schedule.SlotAlreadyEnded` | state | Заняття вже завершилось. |
| `Conversations.TemplateTitleTaken` | state | Шаблон з такою назвою вже є. |
| `Conversations.TemplateNotFound` | state | Шаблон не знайдено. |
| `Conversations.ParticipantDeleted` | state | Співрозмовник видалив обліковий запис. Розмова лишається для читання. |
| `Conversations.NotASupportThread` | state | Це не розмова з «Підтримка FlowOS». |
| `Conversations.WelcomeKindUnknown` | system | Невідомий вид вітального повідомлення. |
| `Gift.NotFound` | state | Подарунок не знайдено. |
| `Gift.AlreadyActivated` | state | Цей подарунок уже активовано. |
| `Gift.Expired` | state | Строк дії цього подарунка минув. |
| `Gift.Refunded` | state | Вартість цього подарунка повернено покупцю. |
| `Gift.NotIssued` | state | Подарунок уже не очікує активації. |
| `Gift.NotDue` | state | Строк дії подарунка ще не минув. |
| `Gamification.RuleNotFound` | system | Правило не знайдено. |
| `Conversations.NotAParticipant` | system | Ви не берете участі в цій розмові. |
| `Conversations.TeamNotifyLevelUnknown` | system | Невідомий рівень сповіщень чату команди. |
| `Schedule.SlotNotFound` | state | Слот розкладу не знайдено. |
| `Schedule.SlotNotOpenForClaim` | state | Цей слот наразі не відкритий для запису. |
| `Schedule.IcsEventUnreadable` | state | Не вдалося прочитати це заняття у файлі календаря: немає початку або тривалості. |
| `Schedule.IcsAllDayEvent` | state | Подія на цілий день — у ній немає години початку, тож заняттям її не створити. |
| `Booking.ClassIsFull` | state | На це заняття більше немає вільних місць. |
| `Booking.ConsentVersionInvalid` | system | Невірна версія умов або політики приватності. |
| `Booking.ConsentChannelInvalid` | system | Невідомий спосіб, яким надано згоду. |
| `Booking.ConsentAlreadyRecorded` | state | Згода на цей запис уже збережена. |
| `Booking.DuplicateActiveBooking` | state | Ви вже записані на це заняття. |
| `Booking.ClassNotMovedOnline` | state | Це заняття не переносили в онлайн. |
| `Booking.BookedAfterClassMovedOnline` | state | Ви записалися, коли заняття вже було онлайн. |
| `Booking.ClassLeaderNotReplaced` | state | У цього заняття не змінювали ведучого. |
| `Booking.BookedAfterLeaderReplaced` | state | Ви записалися, коли ведучого вже було змінено. |
| `Booking.NotVenueless` | state | Це бронювання належить студії — його скасовує студія. |
| `Booking.SlotNotFound` | state | Заняття для цього бронювання не знайдено. |
| `LeaderAdd.StudentNotInList` | state | Цієї людини немає у вашому списку учнів. |
| `SignIn.LastWay` | state | Неможливо прибрати — це ваш єдиний спосіб входу. |
| `Booking.NotFound` | state | Запис не знайдено. |
| `Booking.DuplicateWaitlistEntry` | state | Ви вже в черзі на це заняття. |
| `Booking.WaitlistNotOfferedForIndividual` | state | На індивідуальне заняття черги немає — у ньому одне місце. |
| `Booking.WaitlistEntryNotFound` | state | Запис у черзі не знайдено. |
| `Crm.ClientNotFound` | state | Клієнта не знайдено. |
| `Crm.MarketingConsentVersionInvalid` | system | Невірна версія згоди на новини простору. |
| `Crm.MarketingConsentChannelInvalid` | system | Невідомий спосіб, яким надано згоду на новини простору. |
| `Crm.ClientDuplicate` | state | Клієнт із такою електронною адресою вже є. |
| `Notification.ChannelNotConfigured` | system | Спосіб сповіщення не налаштовано. |
| `Notification.DuplicateRequest` | system | Такий запит на сповіщення вже надіслано. |
| `Notification.RecipientNotResolved` | system | Не вдалося визначити отримувача сповіщення. |
| `Notification.DeliveryFailed` | system | Не вдалося доставити сповіщення. |
| `Notification.NotFound` | system | Сповіщення не знайдено. |
| `Notification.InvalidRecipientRef` | system | Некоректний отримувач для цього способу сповіщення. |
| `Notification.PushNotAllowed` | system | Для цього сповіщення пуш не надсилається. |
| `Notification.RecipientHasNoAddress` | system | У отримувача немає адреси для цього способу сповіщення. |
| `Messenger.PageNotConnected` | system | Сторінку Facebook або Instagram не підключено. |
| `Messenger.TemplateNotApproved` | system | Шаблон повідомлення Messenger недоступний. |
| `Messenger.RecipientUnreachable` | system | Одержувач не приймає повідомлення в Messenger: він заблокував сторінку або акаунт недоступний. |
| `Notification.QuietHoursUnknownPassThrough` | system | Невідомий вид сповіщень для пропуску в тихі години. |
| `Notification.QuietHoursEmptyWindow` | system | Початок і кінець тихих годин збігаються — проміжок порожній. |
| `Notification.NotFailed` | system | Це сповіщення вже не в стані збою: його доставлено, відкинуто або ще надсилаємо. |
| `Notification.RetryPending` | system | Ми ще повторюємо це сповіщення самі — дія стане доступна, коли спроби закінчаться. |
| `Notification.QuietHoursInvalidTimeZone` | system | Невідомий часовий пояс для тихих годин. |
| `Notification.TenantIdNotApplicableForStudioLessRequest` | system | Сповіщення без студії не належить жодній студії. |
| `Notification.EmailMailboxRejected` | system | Поштовий сервер відхилив скриньку отримувача. |
| `Notification.HiddenBannerSlotRequired` | system | Не вказано заняття, банер якого сховано. |
| `Notification.HiddenBannerAlarmEpisodeRequired` | system | Не вказано, коли почалась тривога, банер якої сховано. |
| `PushSubscription.FieldTooLong` | system | Дані push-підписки задовгі. |
| `Membership.VisitsExhausted` | state | На абонементі не залишилось відвідувань. |
| `Membership.Expired` | state | Строк дії абонемента закінчився. |
| `Membership.NotYetValid` | state | Абонемент ще не діє. |
| `Membership.Frozen` | state | Абонемент призупинено. |
| `Membership.NotFound` | state | Абонемент не знайдено. |
| `Membership.DoesNotCoverIndividualSession` | state | Цей абонемент не покриває індивідуальні сесії. |
| `Membership.DoesNotCoverClass` | state | Цей абонемент не діє на це заняття. |
| `Membership.PlanNotFound` | state | Вид абонемента не знайдено. |
| `Membership.PlanNotAvailable` | state | Цей абонемент зараз не продається. |
| `Membership.PlanNotGiftable` | state | Цей абонемент не продається в подарунок. |
| `Membership.PurchaseIsGift` | state | Це купівля подарунка — абонемент отримує інша людина. |
| `Membership.PurchaseNotAGift` | state | Ця купівля не є подарунком. |
| `Membership.PurchaseAlreadyCompleted` | state | Цю покупку вже завершено. |
| `Membership.PurchaseCancelled` | state | Цю покупку скасовано. |
| `Practitioner.AudienceNotYetAvailable` | state | Ця аудиторія з’явиться після перевірки приватності. |
| `Practitioner.AudienceUnknown` | system | Невідома аудиторія. |
| `Shop.ProductUnavailable` | state | Товар недоступний. |
| `Shop.ProductOutOfStock` | state | Товару немає на складі. |
| `Shop.ProductNotFound` | state | Товар не знайдено. |
| `Shop.OrderNotFound` | state | Замовлення не знайдено. |
| `Payment.InvalidSignature` | system | Підпис LiqPay недійсний. |
| `Payment.OrderIdExists` | state | Замовлення з таким ідентифікатором вже існує. |
| `Payment.CashNotAccepted` | state | Простір не приймає готівку. |
| `Payment.OrderNotFound` | state | Не знайшли рахунок, про який треба нагадати. |
| `Payment.OrderVoided` | state | Бронювання скасовано — нагадувати нема про що. |
| `Payment.OrderLapsed` | state | Час оплати минув — нагадувати вже запізно. |
| `Payment.OrderRefunded` | state | Платіж повернуто — нагадувати нема про що. |
| `Payment.OrderAttemptExpired` | state | Посилання на оплату втратило чинність — нагадування не допоможе. |
| `Payment.ReminderRequesterRequired` | system | Не вдалося визначити, хто просить нагадати. |
| `Payment.OrderAlreadyRecorded` | state | Оплату цього замовлення вже зафіксовано. |
| `Payment.TerminalIntegratorNotConfigured` | system | Оплата через «Термінал by mono» поки недоступна — платформа ще не підключена до monobank. |
| `Payment.NotFound` | state | Платіж не знайдено. |
| `Payment.OrderNotOverSettled` | state | За цим замовленням немає переплати — повертати нічого. |
| `Payment.OrderNotFoundForRefund` | state | Замовлення не знайдено. |
| `Payment.LiqPayNotConfigured` | system | LiqPay-платежі не налаштовано для цієї студії. |
| `Payment.LiqPayDemoCredential` | system | Це демонстраційний простір — онлайн-оплата тут не працює. |
| `Payment.MonobankNotConfigured` | system | Monobank-платежі не налаштовано для цієї студії. |
| `Payment.MonobankInvalidSignature` | system | Підпис Monobank недійсний. |
| `Payment.MonobankInvoiceCreateFailed` | system | Не вдалося створити рахунок у Monobank. |
| `Payment.StoredMethodNotFound` | state | Збережений спосіб оплати не знайдено. |
| `Practitioner.ProfileNotFound` | state | Профіль практика не знайдено. |
| `Practitioner.ProfileNotActive` | state | Профіль практика не активний. |
| `Practitioner.ProfileAlreadyDeleted` | state | Профіль практика вже видалено. |
| `Practitioner.ProfileDeleted` | state | Профіль практика видалено. |
| `Practitioner.DisciplineAlreadyAdded` | state | Ця дисципліна вже додана до профілю. |
| `Practitioner.DisciplineNotFound` | state | Дисципліну не знайдено в профілі. |
| `Practitioner.CannotRemoveLastDisciplineWhileActive` | state | Неможливо видалити останню дисципліну з активного профілю. |
| `Student.ProfileNotFound` | state | Профіль не знайдено. |
| `Trust.LedgerAlreadyExists` | system | Реєстр довіри вже відкрито. |
| `Trust.LedgerNotFound` | system | Реєстр довіри не знайдено. |
| `Relationships.InterestRequestNotOpen` | state | Цей запит уже закрито. |
| `Relationships.InterestRequestNotYetExpirable` | state | Час цього запиту ще не настав. |
| `Relationships.InterestRequestNotAddressed` | state | Цей запит не адресовано вам. |
| `Relationships.TeacherSeekNotFound` | state | Такого запиту немає або він уже закритий. |
| `Relationships.TeacherSeekForbidden` | state | Запит на викладача публікує власник простору або адміністратор. |
| `Relationships.TeacherSeekAlreadyAnswered` | state | Ви вже відгукнулися на цей запит. |
| `Relationships.NoClientRelationship` | state | З цією людиною у вас немає історії занять. |
| `Relationships.EdgeNotFound` | state | Цього учня вже немає у вашому списку. |
| `People.ActionNotAvailable` | state | Ця дія для цієї людини недоступна. |
| `Relationships.InterestRequestAlreadyLinked` | state | Для цього запиту вже створено заняття. |
| `Relationships.LinkedSessionRequired` | state | Не вказано заняття. |
| `Relationships.DuplicateInterestRequest` | state | Ви вже надіслали запит на цей час. |
| `Relationships.InterestRequestUnavailable` | state | Не вдалося надіслати запит цьому практику. |
| `Relationships.InterestRequestNotFound` | state | Запит не знайдено. |
| `Relationships.RecommendationNotOpen` | state | Ця рекомендація вже закрита. |
| `Relationships.RecommendationNotYetExpirable` | state | Термін цієї рекомендації ще не минув. |
| `Relationships.RecommendationUnavailable` | state | Не вдалося надіслати рекомендацію. |
| `Relationships.DuplicateRecommendation` | state | Ви вже рекомендували цю пару. |
| `Relationships.AlreadyCollaborating` | state | Ця студія і цей викладач уже співпрацюють. |
| `Relationships.RecommendationNotFound` | state | Рекомендацію не знайдено. |
| `Relationships.ContactAskNotOpen` | state | На цей запит уже відповіли. |
| `Relationships.ContactOfferNotPending` | state | На цю пропозицію вже відповіли. |
| `Relationships.ContactAskCooldown` | state | Запит відхилено. |
| `Relationships.ContactAskerInvalid` | system | Не вдалося надіслати запит. |
| `Relationships.ContactAskAlreadyOpen` | state | Запит уже надіслано. |
| `Relationships.ContactAlreadyShared` | state | Контакт уже відкрито. |
| `Relationships.ContactAskNotFound` | state | Запит не знайдено. |
| `Relationships.InvitationNotFound` | state | Запрошення не знайдено. |
| `Relationships.InvitationExpired` | state | Термін дії запрошення минув. |
| `Relationships.InvitationRevoked` | state | Запрошення відкликано. |
| `Relationships.InvitationAlreadyAccepted` | state | Це запрошення вже використано. |
| `StudioCollaboration.NotInvited` | state | Ця співпраця вже не на етапі запрошення. |
| `StudioCollaboration.NotActive` | state | Співпраця не активна. |
| `StudioCollaboration.NotPaused` | state | Співпраця не призупинена. |
| `StudioCollaboration.AlreadyTerminal` | state | Співпрацю вже завершено. |
| `StudioCollaboration.PorukaAlreadyGranted` | state | Студія вже поручилася за цю співпрацю. |
| `Legal.NotFound` | state | Версію документа не знайдено. |
| `Content.PageNotFound` | state | Сторінку не знайдено. |
| `Content.NotFound` | state | Сторінку не знайдено. |
| `Content.BlockUnknownType` | state | Невідомий тип блоку. |
| `Legal.ActivationNotDue` | state | Дата набуття чинності цієї версії ще не настала. |
| `Subscription.CancellationAlreadyScheduled` | state | Скасування вже заплановано — підписка діятиме до кінця поточного періоду. |
| `Subscription.NotSuspendedByOperator` | state | Цю підписку оператор не призупиняв, тож знімати нічого. |
| `Enrollment.NotActive` | state | Запис уже не активний. |
| `Enrollment.StepNotInPath` | state | Цього кроку більше немає в цьому шляху. |
| `Enrollment.NotFound` | state | Запис не знайдено. |
| `Enrollment.PathNotPublished` | state | Цей шлях більше не опубліковано. |
| `Enrollment.AlreadyEnrolled` | state | Цей клієнт уже записаний на цей шлях. |
| `Enrollment.NotYourPlan` | state | Цей план навчання створено для іншої людини. |
| `Enrollment.LevelNotHigher` | state | Учень уже на цьому рівні або вище. |

## Read and kept

The keys whose text already states the fix, the rule or the limit:

- **ActionItem** — `RecipientRequired`, `SubjectRequired`, `DeadlineBeforeVisible`, `SpaceRecipientTenantMismatch`
- **Attendance** — `InvalidStateTransition`
- **Booking** — `InvalidTransition`, `CancellationWindowExpired`, `StudentNoteTooLong`, `StudentNoteNotAllowed`, `CancellationReasonRequired`, `ConfidentialClassHasNoClient`, `CancelNotSlotOwner`, `SlotNotAtCapacity`, `InvalidWaitlistTransition`
- **Content** — `ClosingActionRequired`, `BlocksRequired`, `TitleRequired`, `SlugTaken`, `SlugInvalid`, `InvalidStatusTransition`, `BlockInvalidHeadingLevel`, `BlockTextTooLong`, `BlockImageAltTooLong`, `BlockImageCaptionTooLong`, `BlockCtaLabelTooLong`, `BlockUrlTooLong`, `BlockCtaLiteralTelForbidden`
- **Conversations** — `MessageEmpty`, `ContextNotPermitted`, `TemplateTitleEmpty`, `TemplateLimitReached`, `NoBasis`, `InvalidParties`, `InvalidTaskNumber`, `BasisMismatch`, `AuthorNotAuthorisedForSpace`
- **Crm** — `ClientNameRequired`, `ClientEmailRequired`, `ClientBlocked`, `ClientPhoneDuplicate`, `MergeSameClient`, `MergeActorsDiffer`, `MergeSurvivorNotLinked`, `MergeBlockedIntoActive`, `ClientAlreadyMerged`, `ImportPhoneExists`, `ImportEmailExists`, `ImportTooManyRows`, `ImportRowNotCreated`
- **Enrollment** — `SubjectKindMismatch`, `CannotEnrolInOwnPlan`, `NoOpenTeacherEdge`
- **Gamification** — `RuleLimitReached`, `RuleNotActive`, `RuleThresholdInvalid`, `RuleValueInvalid`, `RuleBadgeRequired`, `BadgeNameInvalid`, `BadgeIconInvalid`, `BadgeDescriptionTooLong`
- **Gift** — `RecipientNameInvalid`, `WishTooLong`, `ValidMonthsInvalid`
- **HallRental** — `HallNotRentable`, `LandlordCannotMoveOnline`, `OwnHall`, `WindowInPast`, `InvalidWindow`, `WindowNotOnStep`, `WindowBelowMinimum`, `WindowOutsideRentableHours`, `WindowStarted`, `NotTheRequester`
- **HallSearch** — `DurationInvalid`, `RadiusInvalid`, `DateOutOfRange`, `PractitionerRequired`
- **HallSeek** — `WhenRequired`, `WhenAmbiguous`, `CityRequired`, `DurationInvalid`, `ArrangementUnknown`, `PriceInvalid`, `PeopleInvalid`, `AlreadyOpen`, `NotOpen`, `NotYetExpirable`, `NotBooked`
- **HallSeekOffer** — `DaysNotAsked`, `UntilBeforeFirst`, `OccurrencesInvalid`, `CityMismatch`, `PriceRaised`, `WindowTaken`
- **HostLease** — `WindowInPast`, `WindowTooFar`
- **LeaderAdd** — `NotLeader`, `ClassStarted`, `ClassCancelled`, `NameRequired`, `PhoneAmbiguous`, `RateLimited`, `NothingChosen`
- **LearningPath** — `StepContentOutOfScope`, `DisciplineLocked`, `SecondDisciplineNeedsFirst`, `DisciplinesMustDiffer`, `FormLocked`, `LevelNameInvalid`, `HoursGoalOutOfRange`, `StepSeriesInvalid`
- **Legal** — `DraftAlreadyExists`, `DocumentIsPublished`, `InvalidStatusTransition`, `TranslationRequired`, `LocaleMissing`, `EffectiveDateInFuture`, `EffectiveDateTooSoon`, `ReasonRequired`, `VersionInvalid`, `AnnouncementPending`, `TitleRequired`, `BodyTooLong`, `ChangeSummaryTooLong`, `ChangeSummaryRequired`, `ConcurrentPublish`, `ConcurrentChange`, `TranslationConflict`
- **Media** — `ContentTypeNotAllowed`
- **Membership** — `VisitsInvalid`, `ExtensionNotLater`, `PlanScopeInvalid`, `PlanNameInvalid`, `PlanVisitsInvalid`, `PlanDurationInvalid`, `PlanPauseInvalid`, `PlanFirstVisitStartInvalid`, `PlanGiftMonthsInvalid`, `PauseNotAllowed`, `PlanPriceInvalid`
- **Messenger** — `OutsideMessagingWindow`
- **Notification** — `StudioLessRequiresActorRecipient`, `PreferenceUpdateDenied`, `OperatorReasonRequired`, `RetryContentGone`, `EmailPlaintextRequired`, `EmailReplyToInvalid`
- **Payment** — `AmountInvalid`, `OrderAlreadySettled`, `OrderHasSettlements`, `ReminderTooSoon`, `AmountExceedsOutstanding`, `PosProviderNotConnected`, `MonobankTerminalCredentialInvalid`, `MonobankTerminalTokenRejected`, `MonobankTerminalVerificationUnavailable`, `MonobankTerminalNoneRegistered`, `MonobankTerminalMultipleRegistered`, `TerminalChargeInProgress`, `TerminalRefundRrnUnavailable`, `CheckoutStillOpen`, `InvalidTransition`, `RefundRequiresCompleted`, `RefundAmountInvalid`, `RefundRequiresRefundOwed`, `RefundAlreadyPending`, `LiqPayPublicKeyMissing`, `CreditRequiresLateSettlement`, `CreditNeedsLiveBooking`, `CreditSeatTaken`, `CreditNotSupportedForSubject`, `ActorNotPayee`, `RefundProviderUnsupported`, `RefundNotAcceptable`, `RefundProviderDuplicate`, `StoredMethodTokenRequired`, `StoredMethodTokenHashRequired`, `ConcurrentModification`
- **Place** — `DisciplineUnknown`, `AmenityUnknown`, `AmenityHoursInvalid`, `AmenityFloorInvalid`, `AmenityShelterMinutesInvalid`, `AmenityShelterIncomplete`, `AmenityShelterTransferInvalid`, `AmenityTextInvalid`, `OwnAmenityTextRequired`, `OwnAmenityTextTooLong`, `OwnAmenitiesLimit`, `NearbyDuplicate`, `NearbyDistanceRequired`, `NearbyDistanceAmbiguous`, `NearbyMetresInvalid`, `PowerOutageQueueInvalid`, `UnderNameLimit`, `UnderNameKeyUnknown`
- **Platform** — `ProRequired`, `QuotaExceededRentableHalls`, `QuotaExceededOnlineClasses`, `QuotaExceededOnlinePayments`, `QuotaExceededPrepayClass`, `QuotaExceededShopProducts`, `QuotaExceededWidgetSites`
- **Practitioner** — `PracticeSinceInFuture`, `TooManyMainDisciplines`, `DisciplineSinceYearInFuture`, `DisciplineSinceYearTooEarly`, `DisciplineCredentialTooLong`, `OwnDisciplineNameInvalid`, `TooManyOwnDisciplines`, `OwnDisciplineIsSystem`, `OwnDisciplineDirectionUnknown`, `DisciplineNotOwn`, `TakedownReasonRequired`, `PracticeSinceTooEarly`, `PracticeSinceInvalid`, `InvalidCancellationWindow`, `DisplayNameRequired`, `DisplayNameTooLong`, `DisplayNameLooksLikeEmail`, `ProfileNotInDraft`, `AtLeastOneDisciplineRequired`, `TooManyDisciplines`, `SlugRequired`, `SlugLengthInvalid`, `SlugFormatInvalid`, `SlugLooksLikePhone`, `SlugReserved`, `SlugAlreadyTaken`
- **PushSubscription** — `EndpointInvalid`, `ActorRequired`
- **Relationships** — `FollowBlocked`, `SelfRequestForbidden`, `WindowAlreadyPast`, `InterestNoteTooLong`, `InterestDisciplineUnknown`, `SeekWhenRequired`, `SeekWhenAmbiguous`, `SeekCityUnknown`, `SeekDistrictNotInCity`, `InterestRequestNotRenewable`, `SeekRequestLimit`, `TeacherSeekNotOpen`, `TeacherSeekNotYetExpirable`, `TeacherSeekAlreadyOpen`, `TeacherSeekArrangementUnknown`, `TeacherSeekDemandCountInvalid`, `InterestRequestNotAcknowledged`, `CannotBlockSelf`, `SelfRecommendationForbidden`, `RecommendationNoteTooLong`, `ContactAskSelfForbidden`, `ContactAskReasonTooLong`, `ContactAskChannelRequired`, `InviteeNameRequired`, `InviteeContactRequired`, `InviteeContactInvalid`, `SelfEdgeForbidden`, `InvitationRateLimited`
- **RentalTerms** — `EveningWindowInvalid`, `MinimumInvalid`, `EveningOutsideRentalHours`
- **Schedule** — `SlotInvalidTimeRange`, `SlotStartInPast`, `CapacityInvalid`, `CapacityBelowBooked`, `ConfidentialRequiresLeaderOwned`, `ConfidentialLocked`, `PriceNegative`, `OnlineLinkRequired`, `MeetingLinkRequiresOnline`, `PlaceRequired`, `AlarmRequiresPlace`, `SlotNotOpenForPause`, `SlotNotOpenable`, `ResumeTimeInPast`, `SlotNotOpenForAlarm`, `FormatLocked`, `SlotAlreadyStarted`, `MeetingLinkInvalid`, `MeetingLinkTooLong`, `SlotAlreadyClaimed`, `DisciplineRequired`, `RecurrenceEndRequired`, `RecurrenceCountInvalid`, `RecurrenceDatesRequired`, `HallUnavailable`, `WindowRented`, `ImportRowTooFewColumns`, `ImportCapacityInvalid`, `ImportRowNotCreated`, `IcsNotACalendar`, `IcsTimeZoneUnknown`, `IcsRecurrenceUnsupported`, `IcsTooManyOccurrences`
- **Shop** — `ProductPriceInvalid`, `ProductStockInvalid`, `OrderEmpty`, `OrderNotCancellable`, `ConcurrentChange`, `OrderQtyInvalid`
- **SignIn** — `PrimaryWay`
- **SlotHosting** — `WindowInPast`, `NotTheRequester`, `StudioNotAskable`
- **Student** — `DisplayNameRequired`, `DisplayNameTooLong`, `DisplayNameLooksLikeEmail`, `TooManyDisciplines`, `TeacherContactKindInvalid`
- **StudioCollaboration** — `EndHasFutureClasses`, `ReasonCodeRequired`, `NotAParty`, `NotTheAddressee`, `NotTheInitiator`, `NotTheStudio`, `NotThePausingParty`, `CannotBeOwnStudio`
- **Subscription** — `PlanNotPurchasable`, `AlreadyExists`, `ProviderNotConfigured`, `TrialUnavailable`, `ChargeAlreadyInFlight`, `SuspendedByOperator`, `ConcurrentUpdate`, `TermsNotPublished`, `TermsChanged`
- **Tenant** — `GalleryFull`, `ReasonRequired`, `InvalidCancellationWindow`
- **Trial** — `NotEligibleForEventType`
- **Trust** — `SignallerMustBeParticipant`, `SharedActRequiresTwoParticipants`, `MultiplierNotNeutral`, `WeightNotConfiguredForAct`, `SubjectMustBeOpaque`

## Not in this audit

Client-side validation texts that live in the `.resx` files and not in `DomainErrorLocalizer` (for example `SignIn.Error.EmailInvalid`, `Feedback.ErrorName`) are a separate set of strings with their own keys; this audit covers the domain keys that D45-V8 says share one dictionary.
