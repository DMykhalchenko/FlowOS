// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using System.Globalization;

namespace FlowOS.BuildingBlocks.Application.Errors;

/// <summary>
/// Maps dot-namespaced domain error codes to localised user-facing messages.
/// Supported cultures: uk (Ukrainian), en (fallback). When no culture is passed, the message follows
/// the request's resolved culture (<see cref="CultureInfo.CurrentUICulture"/>, set by RequestLocalization),
/// so domain errors shown in the Blazor UI honour the user's selected language (#1018).
/// </summary>
public static class DomainErrorLocalizer
{
    private static readonly IReadOnlyDictionary<string, string> UkUA = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [DomainErrorCodes.Tenant.Suspended] = "Акаунт студії призупинено.",
        [DomainErrorCodes.Tenant.ContextRequired] = "Студію не визначено.",
        [DomainErrorCodes.Tenant.SlugNotFound] = "Студію не знайдено.",
        [DomainErrorCodes.Tenant.InvalidTelephone] = "Номер телефону студії недійсний.",
        [DomainErrorCodes.Tenant.BookingNotOpen] = "Запис на заняття ще не відкрито.",
        [DomainErrorCodes.Tenant.LogoRefRequired] = "Не вдалося зберегти логотип студії.",
        [DomainErrorCodes.Tenant.InvalidBillingContactEmail] = "Ця email-адреса недійсна.",
        [DomainErrorCodes.Tenant.SocialLinkInvalid] = "Це не схоже ні на нік, ні на посилання цієї мережі.",
        [DomainErrorCodes.Tenant.GalleryItemInvalid] = "Це фото недійсне.",
        [DomainErrorCodes.Tenant.GalleryFull] = "У галереї вже максимум фото.",
        [DomainErrorCodes.Tenant.ReasonRequired] = "Потрібна причина — щонайменше 10 символів.",
        [DomainErrorCodes.Tenant.GalleryItemExists] = "Це фото вже в галереї.",
        [DomainErrorCodes.Tenant.GalleryItemNotFound] = "Цього фото немає в галереї.",
        [DomainErrorCodes.Tenant.InvalidCancellationWindow] = "Строк для скасування не може бути від’ємним.",
        [DomainErrorCodes.Place.DisciplineUnknown] = "Однієї з дисциплін більше не існує. Зніміть її й збережіть ще раз.",

        [DomainErrorCodes.Schedule.SlotInvalidTimeRange] = "Кінець заняття має бути пізніше за початок.",
        [DomainErrorCodes.Schedule.SlotStartInPast] = "Не можна створити заняття з часом початку в минулому.",
        [DomainErrorCodes.Schedule.CapacityInvalid] = "Місткість заняття має бути більшою за нуль.",
        [DomainErrorCodes.Schedule.SlotCapacityExceedsHall] = "Місткість заняття перевищує місткість залу.",
        [DomainErrorCodes.Schedule.PriceNegative] = "Ціна заняття не може бути від’ємною.",
        [DomainErrorCodes.Schedule.ClassCancelled] = "Заняття скасовано.",
        [DomainErrorCodes.Schedule.SlotNotFound] = "Слот розкладу не знайдено.",
        [DomainErrorCodes.Schedule.SlotNotOpenForClaim] = "Цей слот наразі не відкритий для запису.",
        [DomainErrorCodes.Schedule.SlotAlreadyClaimed] = "Цей слот уже зайнято іншим викладачем.",
        [DomainErrorCodes.Schedule.RecurrenceFrequencyInvalid] = "Періодичність серії недійсна.",
        [DomainErrorCodes.Schedule.RecurrenceEndRequired] = "Вкажіть кінець серії — дату або кількість занять.",
        [DomainErrorCodes.Schedule.RecurrenceCountInvalid] = "Кількість занять у серії має бути більшою за нуль.",
        [DomainErrorCodes.Schedule.RecurrenceCountExceedsMax] = "Серія не може містити понад 52 заняття.",
        [DomainErrorCodes.Schedule.RecurrenceUntilBeforeStart] = "Дата завершення серії не може передувати першому заняттю.",
        [DomainErrorCodes.Schedule.HallUnavailable] = "Цей зал уже зайнято іншим заняттям у цей час.",
        [DomainErrorCodes.Schedule.InstructorUnavailable] = "Цей викладач уже веде інше заняття в цей час.",
        ["scheduling.instructor_duplicate_placeholder_name"] = "Викладач із таким іменем уже є в списку.",
        [DomainErrorCodes.Schedule.PractitionerCalendarUnavailable] = "Цей практик недоступний у цей час.",


        [DomainErrorCodes.Schedule.ImportRowTooFewColumns] = "У рядку замало колонок — потрібні щонайменше назва, дата, початок, кінець, місткість і дисципліна.",
        [DomainErrorCodes.Schedule.ImportTitleRequired] = "Немає назви заняття.",
        [DomainErrorCodes.Schedule.ImportDateUnparseable] = "Не вдалося прочитати дату.",
        [DomainErrorCodes.Schedule.ImportStartTimeUnparseable] = "Не вдалося прочитати час початку.",
        [DomainErrorCodes.Schedule.ImportEndTimeUnparseable] = "Не вдалося прочитати час завершення.",
        [DomainErrorCodes.Schedule.ImportTimeRangeInvalid] = "Час завершення не пізніший за час початку.",
        [DomainErrorCodes.Schedule.ImportCapacityInvalid] = "Місткість має бути цілим числом, більшим за нуль.",
        [DomainErrorCodes.Schedule.ImportDisciplineRequired] = "Не вказано дисципліну.",
        [DomainErrorCodes.Schedule.ImportDisciplineUnknown] = "Такої дисципліни немає в довіднику.",
        [DomainErrorCodes.Schedule.ImportPriceUnparseable] = "Не вдалося прочитати ціну.",
        [DomainErrorCodes.Schedule.ImportRowNotCreated] = "Не вдалося створити це заняття. Спробуйте ще раз — решту рядків це не зачепило.",

        [DomainErrorCodes.Booking.ClassIsFull] = "На це заняття більше немає вільних місць.",
        [DomainErrorCodes.Booking.DuplicateActiveBooking] = "Ви вже записані на це заняття.",
        [DomainErrorCodes.Booking.InvalidTransition] = "Із цим записом зараз не можна виконати цю дію.",
        [DomainErrorCodes.Booking.CancellationWindowExpired] = "Скасувати запис уже не можна — строк минув.",
        [DomainErrorCodes.Booking.NotVenueless] = "Це бронювання належить студії — його скасовує студія.",
        [DomainErrorCodes.Booking.SlotNotFound] = "Заняття для цього бронювання не знайдено.",
        [DomainErrorCodes.Booking.CancelNotSlotOwner] = "Скасувати бронювання може лише той, хто веде це заняття.",
        [DomainErrorCodes.Booking.NotFound] = "Запис не знайдено.",
        [DomainErrorCodes.Booking.DuplicateWaitlistEntry] = "Ви вже в черзі на це заняття.",
        [DomainErrorCodes.Booking.SlotNotAtCapacity] = "Заняття ще не заповнене — просто запишіться на нього.",
        [DomainErrorCodes.Booking.WaitlistEntryNotFound] = "Запис у черзі не знайдено.",
        [DomainErrorCodes.Booking.InvalidWaitlistTransition] = "Із цим місцем у черзі зараз не можна виконати цю дію.",

        [DomainErrorCodes.Crm.ClientNameRequired] = "Вкажіть ім’я та прізвище клієнта.",
        [DomainErrorCodes.Crm.ClientEmailRequired] = "Вкажіть електронну адресу клієнта.",
        [DomainErrorCodes.Crm.ClientEmailInvalid] = "Електронна адреса клієнта недійсна.",
        [DomainErrorCodes.Crm.ClientPhoneInvalid] = "Номер телефону клієнта недійсний.",
        [DomainErrorCodes.Crm.ClientBlocked] = "Клієнта заблоковано, тому його не можна деактивувати.",
        [DomainErrorCodes.Crm.ClientNotFound] = "Клієнта не знайдено.",

        [DomainErrorCodes.Attendance.InvalidStateTransition] = "Цю дію з відвідуваністю зараз не можна виконати.",

        [DomainErrorCodes.Notification.ChannelNotConfigured] = "Канал сповіщень не налаштовано.",
        [DomainErrorCodes.Notification.DuplicateRequest] = "Такий запит на сповіщення вже надіслано.",
        [DomainErrorCodes.Notification.RecipientNotResolved] = "Не вдалося визначити отримувача сповіщення.",
        [DomainErrorCodes.Notification.DeliveryFailed] = "Не вдалося доставити сповіщення.",
        [DomainErrorCodes.Notification.NotFound] = "Сповіщення не знайдено.",
        [DomainErrorCodes.Notification.InvalidRecipientRef] = "Некоректний отримувач для цього каналу сповіщень.",
        [DomainErrorCodes.Notification.RecipientHasNoAddress] = "У отримувача немає адреси для цього каналу сповіщень.",

        [DomainErrorCodes.Messenger.PageNotConnected] = "Сторінку Facebook або Instagram не підключено.",
        [DomainErrorCodes.Messenger.OutsideMessagingWindow] = "Минуло понад 24 години з останнього повідомлення — Messenger не дозволяє надіслати це сповіщення.",
        [DomainErrorCodes.Messenger.TemplateNotApproved] = "Шаблон повідомлення Messenger недоступний.",

        [DomainErrorCodes.Membership.VisitsInvalid] = "Кількість відвідувань має бути більшою за нуль.",
        [DomainErrorCodes.Membership.InvalidValidityPeriod] = "Недійсний строк дії абонемента.",
        [DomainErrorCodes.Membership.VisitsExhausted] = "На абонементі не залишилось відвідувань.",
        [DomainErrorCodes.Membership.Expired] = "Строк дії абонемента закінчився.",
        [DomainErrorCodes.Membership.Inactive] = "Абонемент призупинено.",
        [DomainErrorCodes.Membership.AlreadyExpired] = "Строк дії абонемента вже минув.",
        [DomainErrorCodes.Membership.NotFound] = "Абонемент не знайдено.",
        [DomainErrorCodes.Membership.PlanNotFound] = "Вид абонемента не знайдено.",
        [DomainErrorCodes.Membership.PlanNameInvalid] = "Вкажіть назву виду абонемента.",
        [DomainErrorCodes.Membership.PlanVisitsInvalid] = "Кількість занять має бути більшою за нуль.",
        [DomainErrorCodes.Membership.PlanDurationInvalid] = "Строк дії абонемента — від 1 до 3650 днів.",
        [DomainErrorCodes.Membership.PlanPriceInvalid] = "Ціна абонемента має бути більшою за нуль.",

        [DomainErrorCodes.Practitioner.PracticeSinceInFuture] = "Рік початку практики не може бути в майбутньому.",
        [DomainErrorCodes.Practitioner.PracticeSinceTooEarly] = "Вкажіть коректний рік початку практики.",
        [DomainErrorCodes.Practitioner.PracticeSinceInvalid] = "Вкажіть рік числом, наприклад 2015.",
        [DomainErrorCodes.Practitioner.InvalidCancellationWindow] = "Строк для скасування не може бути від’ємним.",

        [DomainErrorCodes.Shop.ProductPriceInvalid] = "Ціна товару має бути більшою за нуль.",
        [DomainErrorCodes.Shop.ProductStockInvalid] = "Кількість на складі не може бути від’ємною.",
        [DomainErrorCodes.Shop.ProductUnavailable] = "Товар недоступний.",
        [DomainErrorCodes.Shop.ProductOutOfStock] = "Товару немає на складі.",
        [DomainErrorCodes.Shop.ProductNotFound] = "Товар не знайдено.",
        [DomainErrorCodes.Shop.OrderEmpty] = "Замовлення не може бути порожнім.",
        [DomainErrorCodes.Shop.OrderNotFound] = "Замовлення не знайдено.",
        [DomainErrorCodes.Shop.OrderNotCancellable] = "Це замовлення не можна скасувати.",
        [DomainErrorCodes.Shop.OrderQtyInvalid] = "Кількість у замовленні має бути більшою за нуль.",

        [DomainErrorCodes.Payment.AmountInvalid] = "Сума платежу має бути більшою за нуль.",
        [DomainErrorCodes.Payment.InvalidSignature] = "Підпис LiqPay недійсний.",
        [DomainErrorCodes.Payment.OrderIdExists] = "Замовлення з таким ідентифікатором вже існує.",
        [DomainErrorCodes.Payment.OrderAlreadySettled] = "Це заняття вже оплачено — повторна оплата не потрібна.",
        [DomainErrorCodes.Payment.AmountExceedsOutstanding] = "Сума оплати більша, ніж залишилося сплатити за це замовлення. Оновіть сторінку й спробуйте ще раз.",
        [DomainErrorCodes.Payment.OrderAlreadyRecorded] = "Оплату цього замовлення вже зафіксовано.",
        [DomainErrorCodes.Payment.TerminalIntegratorNotConfigured] = "Оплата через «Термінал by mono» поки недоступна — платформа ще не підключена до monobank.",
        [DomainErrorCodes.Payment.PosProviderNotConnected] = "Термінал не підключено. Перевірте підключення в налаштуваннях.",
        [DomainErrorCodes.Payment.MonobankTerminalCredentialInvalid] = "Перевірте токен мерчанта та ID терміналу — ID терміналу починається з MT.",
        [DomainErrorCodes.Payment.MonobankTerminalTokenRejected] = "monobank відхилив цей токен мерчанта. Перевірте його і спробуйте ще раз.",
        [DomainErrorCodes.Payment.MonobankTerminalVerificationUnavailable] = "Не вдалося зв'язатися з monobank, щоб перевірити токен. Спробуйте ще раз за хвилину.",
        [DomainErrorCodes.Payment.MonobankTerminalNoneRegistered] = "Для цього токена ще не зареєстровано жодного «Термінал by mono». Спочатку налаштуйте термінал у застосунку monobank.",
        [DomainErrorCodes.Payment.MonobankTerminalMultipleRegistered] = "Для цього токена зареєстровано кілька «Термінал by mono». Зверніться в підтримку, щоб підключити один із них.",
        [DomainErrorCodes.Payment.TerminalChargeInProgress] = "Попередня оплата через «Термінал by mono» ще триває. Зачекайте хвилину й спробуйте знову.",
        [DomainErrorCodes.Payment.TerminalRefundRrnUnavailable] = "Це повернення ще не готове: банк не встиг сформувати довідку операції. Спробуйте за кілька хвилин.",
        [DomainErrorCodes.Payment.CheckoutStillOpen] = "Оплата за QR ще відкрита — дочекайтеся її або продовжте її.",
        [DomainErrorCodes.Payment.NotFound] = "Платіж не знайдено.",
        [DomainErrorCodes.Payment.InvalidTransition] = "Із цим платежем зараз не можна виконати цю дію.",
        [DomainErrorCodes.Payment.RefundRequiresCompleted] = "Повернення можливе лише для завершеного платежу.",
        [DomainErrorCodes.Payment.RefundAmountInvalid] = "Сума повернення має бути більшою за нуль і не перевищувати переплату.",
        [DomainErrorCodes.Payment.OrderNotOverSettled] = "За цим замовленням немає переплати — повертати нічого.",
        [DomainErrorCodes.Payment.OrderNotFoundForRefund] = "Замовлення не знайдено.",
        [DomainErrorCodes.Payment.RefundProviderUnsupported] = "Автоматичне повернення для цього способу оплати поки недоступне. Поверніть кошти в кабінеті провайдера й зверніться до підтримки, щоб зафіксувати повернення.",
        [DomainErrorCodes.Payment.RefundNotAcceptable] = "Це повернення коштів, а не оплата — його не можна прийняти. Статус повернення оновиться сам, коли провайдер відповість.",
        [DomainErrorCodes.Payment.RefundProviderDuplicate] = "Повернення налаштовано некоректно — зверніться до підтримки.",
        [DomainErrorCodes.Payment.LiqPayNotConfigured] = "LiqPay-платежі не налаштовано для цієї студії.",
        [DomainErrorCodes.Payment.LiqPayDemoCredential] = "Це демонстраційний простір — онлайн-оплата тут не працює.",
        [DomainErrorCodes.Payment.MonobankNotConfigured] = "Monobank-платежі не налаштовано для цієї студії.",
        [DomainErrorCodes.Payment.MonobankInvalidSignature] = "Підпис Monobank недійсний.",
        [DomainErrorCodes.Payment.MonobankInvoiceCreateFailed] = "Не вдалося створити рахунок у Monobank.",
        [DomainErrorCodes.Payment.StoredMethodTokenRequired] = "Не вдалося зберегти картку. Спробуйте ще раз.",
        [DomainErrorCodes.Payment.StoredMethodTokenHashRequired] = "Не вдалося зберегти картку. Спробуйте ще раз.",
        [DomainErrorCodes.Payment.StoredMethodNotFound] = "Збережений спосіб оплати не знайдено.",
        [DomainErrorCodes.Payment.ConcurrentModification] = "Цей платіж щойно змінився. Оновіть сторінку й перевірте його поточний стан.",

        [DomainErrorCodes.Practitioner.DisplayNameRequired] = "Вкажіть ім’я практика.",
        [DomainErrorCodes.Practitioner.DisplayNameTooLong] = $"Ім’я задовге — щонайбільше {ProfileDisplayName.MaxLength} символів.",
        [DomainErrorCodes.Practitioner.DisplayNameLooksLikeEmail] = "Ім’я не може бути схожим на електронну адресу.",
        [DomainErrorCodes.Practitioner.ProfileNotFound] = "Профіль практика не знайдено.",
        [DomainErrorCodes.Practitioner.ProfileNotInDraft] = "Цю дію можна виконати лише з чернеткою профілю.",
        [DomainErrorCodes.Practitioner.ProfileNotActive] = "Профіль практика не активний.",
        [DomainErrorCodes.Practitioner.ProfileCannotBeSuspended] = "Зараз профіль практика не можна призупинити.",
        [DomainErrorCodes.Practitioner.ProfileAlreadyDeleted] = "Профіль практика вже видалено.",
        [DomainErrorCodes.Practitioner.ProfileDeleted] = "Профіль практика видалено.",
        [DomainErrorCodes.Practitioner.ReasonCodeRequired] = "Вкажіть причину.",
        [DomainErrorCodes.Practitioner.AtLeastOneDisciplineRequired] = "Для активації потрібна хоча б одна дисципліна.",
        [DomainErrorCodes.Practitioner.DisciplineAlreadyAdded] = "Ця дисципліна вже додана до профілю.",
        [DomainErrorCodes.Practitioner.DisciplineNotFound] = "Дисципліну не знайдено в профілі.",
        [DomainErrorCodes.Practitioner.CannotRemoveLastDisciplineWhileActive] = "Неможливо видалити останню дисципліну з активного профілю.",
        [DomainErrorCodes.Practitioner.TooManyDisciplines] = $"Забагато дисциплін — щонайбільше {DisciplineSelectionLimit.Max}.",

        [DomainErrorCodes.Practitioner.SlugRequired] = "Вкажіть посилання на профіль.",
        [DomainErrorCodes.Practitioner.SlugLengthInvalid] = "Посилання має містити від 3 до 60 символів.",
        [DomainErrorCodes.Practitioner.SlugFormatInvalid] = "Посилання може містити лише малі латинські літери, цифри та дефіс, і не може починатися чи закінчуватися дефісом.",
        [DomainErrorCodes.Practitioner.SlugAlreadyTaken] = "Це посилання вже зайняте. Оберіть інше.",
        [DomainErrorCodes.Practitioner.SocialLinkInvalid] = "Це не схоже ні на нік, ні на посилання цієї мережі.",
        [DomainErrorCodes.Student.DisplayNameRequired] = "Вкажіть ім’я.",
        [DomainErrorCodes.Student.DisplayNameTooLong] = $"Ім’я задовге — щонайбільше {ProfileDisplayName.MaxLength} символів.",
        [DomainErrorCodes.Student.DisplayNameLooksLikeEmail] = "Ім’я не може бути схожим на електронну адресу.",
        [DomainErrorCodes.Student.ProfileNotFound] = "Профіль не знайдено.",
        [DomainErrorCodes.Student.TooManyDisciplines] = $"Забагато дисциплін — щонайбільше {DisciplineSelectionLimit.Max}.",
        [DomainErrorCodes.Student.TeacherContactPhoneInvalid] = "Цей номер телефону недійсний.",
        [DomainErrorCodes.Student.TeacherContactEmailInvalid] = "Ця email-адреса недійсна.",
        [DomainErrorCodes.Student.TeacherContactKindInvalid] = "Щось пішло не так. Спробуйте ще раз.",

        [DomainErrorCodes.Trust.LedgerAlreadyExists] = "Реєстр довіри вже відкрито.",
        [DomainErrorCodes.Trust.LedgerNotFound] = "Реєстр довіри не знайдено.",
        [DomainErrorCodes.Trust.SignallerMustBeParticipant] = "Щось пішло не так. Спробуйте ще раз.",
        [DomainErrorCodes.Trust.SharedActRequiresTwoParticipants] = "Щось пішло не так. Спробуйте ще раз.",
        [DomainErrorCodes.Trust.MultiplierNotNeutral] = "Щось пішло не так. Спробуйте ще раз.",
        [DomainErrorCodes.Trust.WeightNotConfiguredForAct] = "Щось пішло не так. Спробуйте ще раз.",
        [DomainErrorCodes.Trust.SubjectMustBeOpaque] = "Щось пішло не так. Спробуйте ще раз.",

        [DomainErrorCodes.Media.UploadEmpty] = "Файл порожній.",
        [DomainErrorCodes.Media.UploadTooLarge] = "Файл завеликий.",
        [DomainErrorCodes.Media.ContentTypeNotAllowed] = "Непідтримуваний формат файлу. Дозволені формати: JPEG, PNG, WebP.",

        [DomainErrorCodes.Relationships.FollowBlocked] = "Ви не можете підписатися на цього практика.",
        [DomainErrorCodes.Relationships.SelfRequestForbidden] = "Не можна надіслати запит самому собі.",
        [DomainErrorCodes.Relationships.WindowAlreadyPast] = "Цей час уже минув — оберіть майбутній.",
        [DomainErrorCodes.Relationships.InterestRequestNotOpen] = "Цей запит уже закрито.",
        [DomainErrorCodes.Relationships.InterestRequestNotYetExpirable] = "Час цього запиту ще не настав.",
        [DomainErrorCodes.Relationships.InterestNoteTooLong] = "Примітка задовга — до 500 символів.",
        [DomainErrorCodes.Relationships.DuplicateInterestRequest] = "Ви вже надіслали запит на цей час.",
        [DomainErrorCodes.Relationships.TooManyOpenRequests] = "У вас уже забагато відкритих запитів до цього практика.",
        [DomainErrorCodes.Relationships.InterestRequestUnavailable] = "Не вдалося надіслати запит цьому практику.",
        [DomainErrorCodes.Relationships.InterestRequestNotFound] = "Запит не знайдено.",

        [DomainErrorCodes.StudioCollaboration.NotInvited] = "Ця співпраця вже не на етапі запрошення.",
        [DomainErrorCodes.StudioCollaboration.NotActive] = "Співпраця не активна.",
        [DomainErrorCodes.StudioCollaboration.NotPaused] = "Співпраця не призупинена.",
        [DomainErrorCodes.StudioCollaboration.AlreadyTerminal] = "Співпрацю вже завершено.",
        [DomainErrorCodes.StudioCollaboration.ReasonCodeRequired] = "Вкажіть причину завершення.",
        [DomainErrorCodes.StudioCollaboration.PorukaAlreadyGranted] = "Студія вже поручилася за цю співпрацю.",
        [DomainErrorCodes.StudioCollaboration.NotAParty] = "Цю співпрацю може змінювати лише сама студія або цей практик.",
        [DomainErrorCodes.StudioCollaboration.NotTheAddressee] = "Відповісти на запрошення може лише та сторона, якій воно адресоване.",
        [DomainErrorCodes.StudioCollaboration.NotTheInitiator] = "Відкликати запрошення може лише та сторона, яка його надіслала.",
        [DomainErrorCodes.StudioCollaboration.NotTheStudio] = "Поручитися може лише студія — вона ставить на кін власну Довіру.",
        [DomainErrorCodes.StudioCollaboration.NotThePausingParty] = "Відновити співпрацю може лише та сторона, яка її призупинила.",
        [DomainErrorCodes.StudioCollaboration.CannotBeOwnStudio] = "Не можна запросити до співпраці власну студію.",

        [DomainErrorCodes.Legal.NotFound] = "Версію документа не знайдено.",
        [DomainErrorCodes.Legal.DraftAlreadyExists] = "Для цього документа вже є незавершена чернетка — відкрийте її замість того, щоб створювати нову.",
        [DomainErrorCodes.Legal.DocumentIsPublished] = "Опубліковану версію не можна редагувати: цей текст уже прийняли користувачі. Створіть нову версію.",
        [DomainErrorCodes.Legal.InvalidStatusTransition] = "Цю дію не можна виконати над версією в такому стані.",
        [DomainErrorCodes.Legal.TranslationRequired] = "Додайте текст хоча б однією мовою, перш ніж публікувати.",
        [DomainErrorCodes.Legal.EffectiveDateInFuture] = "Дата набуття чинності не може бути в майбутньому.",
        [DomainErrorCodes.Legal.TitleRequired] = "Додайте заголовок цією мовою — без нього текст не зберігається.",
        [DomainErrorCodes.Legal.BodyTooLong] = "Текст задовгий: максимум 200 000 символів для однієї мови.",
        [DomainErrorCodes.Legal.ConcurrentPublish] = "Тим часом цей документ опублікував хтось інший. Оновіть сторінку й перевірте, яка версія тепер чинна.",
        [DomainErrorCodes.Legal.ConcurrentChange] = "Цей документ щойно змінив хтось інший. Оновіть сторінку й спробуйте ще раз.",
        [DomainErrorCodes.Legal.TranslationConflict] = "Текст цією мовою щойно змінив хтось інший. Оновіть сторінку й спробуйте ще раз.",

        [DomainErrorCodes.Platform.ProRequired] = "Ця функція доступна лише на тарифі Pro.",
        [DomainErrorCodes.Subscription.PlanNotPurchasable] = "Цей план не можна придбати цим способом.",
        [DomainErrorCodes.Subscription.AlreadyExists] = "У вас уже є підписка — перевірте її стан у розділі «Підписка».",
        [DomainErrorCodes.Subscription.ProviderNotConfigured] = "Онлайн-оплата тимчасово недоступна. Спробуйте пізніше.",
        [DomainErrorCodes.Subscription.CancellationAlreadyScheduled] = "Скасування вже заплановано — підписка діятиме до кінця поточного періоду.",
        [DomainErrorCodes.Subscription.TermsNotPublished] = "Оформлення підписки тимчасово недоступне: чинну редакцію оферти не опубліковано. Спробуйте пізніше.",
        [DomainErrorCodes.Subscription.TermsChanged] = "Умови оферти оновилися, поки сторінка була відкрита. Перегляньте нову редакцію і спробуйте ще раз.",

        [DomainErrorCodes.Enrollment.NotActive] = "Запис уже не активний.",
        [DomainErrorCodes.Enrollment.StepNotInPath] = "Цього кроку більше немає в цьому шляху.",
        [DomainErrorCodes.Enrollment.NotFound] = "Запис не знайдено.",
        [DomainErrorCodes.Enrollment.PathNotPublished] = "Цей шлях більше не опубліковано.",
        [DomainErrorCodes.Enrollment.AlreadyEnrolled] = "Цей клієнт уже записаний на цей шлях.",
        [DomainErrorCodes.Enrollment.SubjectKindMismatch] = "На цей план навчання не можна записати цю людину.",
        [DomainErrorCodes.Enrollment.CannotEnrolInOwnPlan] = "Не можна записатися на власний план навчання.",
        [DomainErrorCodes.Enrollment.NoOpenTeacherEdge] = "Ви можете записувати лише своїх учнів.",
        [DomainErrorCodes.LearningPath.StepContentOutOfScope] = "Цей урок не належить до ваших сторінок — оберіть інший.",
    };

    private static readonly IReadOnlyDictionary<string, string> En = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [DomainErrorCodes.Tenant.Suspended] = "Tenant account is suspended.",
        [DomainErrorCodes.Tenant.ContextRequired] = "Tenant context is required.",
        [DomainErrorCodes.Tenant.SlugNotFound] = "Studio not found.",
        [DomainErrorCodes.Tenant.InvalidTelephone] = "Studio phone number is not valid.",
        [DomainErrorCodes.Tenant.BookingNotOpen] = "Booking is not open yet.",
        [DomainErrorCodes.Tenant.LogoRefRequired] = "The studio logo could not be saved.",
        [DomainErrorCodes.Tenant.InvalidBillingContactEmail] = "That email address is not valid.",
        [DomainErrorCodes.Tenant.SocialLinkInvalid] = "That is neither a handle nor a link for this network.",
        [DomainErrorCodes.Tenant.GalleryItemInvalid] = "That photo is not valid.",
        [DomainErrorCodes.Tenant.GalleryFull] = "The gallery already has the maximum number of photos.",
        [DomainErrorCodes.Tenant.ReasonRequired] = "A reason of at least 10 characters is required.",
        [DomainErrorCodes.Tenant.GalleryItemExists] = "That photo is already in the gallery.",
        [DomainErrorCodes.Tenant.GalleryItemNotFound] = "That photo was not found in the gallery.",
        [DomainErrorCodes.Tenant.InvalidCancellationWindow] = "The cancellation window cannot be negative.",
        [DomainErrorCodes.Place.DisciplineUnknown] = "One of these disciplines no longer exists. Remove it and save again.",

        [DomainErrorCodes.Schedule.SlotInvalidTimeRange] = "The slot time range is invalid.",
        [DomainErrorCodes.Schedule.SlotStartInPast] = "Can't create a class whose start is already in the past.",
        [DomainErrorCodes.Schedule.CapacityInvalid] = "Slot capacity must be greater than zero.",
        [DomainErrorCodes.Schedule.SlotCapacityExceedsHall] = "Slot capacity exceeds the hall capacity.",
        [DomainErrorCodes.Schedule.PriceNegative] = "Class price cannot be negative.",
        [DomainErrorCodes.Schedule.ClassCancelled] = "The class has been cancelled.",
        [DomainErrorCodes.Schedule.SlotNotFound] = "Schedule slot not found.",
        [DomainErrorCodes.Schedule.SlotNotOpenForClaim] = "This slot is not currently open for claiming.",
        [DomainErrorCodes.Schedule.SlotAlreadyClaimed] = "This slot has already been claimed by another instructor.",
        [DomainErrorCodes.Schedule.RecurrenceFrequencyInvalid] = "The series recurrence frequency is invalid.",
        [DomainErrorCodes.Schedule.RecurrenceEndRequired] = "Specify how the series ends — an end date or an occurrence count.",
        [DomainErrorCodes.Schedule.RecurrenceCountInvalid] = "The series occurrence count must be greater than zero.",
        [DomainErrorCodes.Schedule.RecurrenceCountExceedsMax] = "A series cannot contain more than 52 occurrences.",
        [DomainErrorCodes.Schedule.RecurrenceUntilBeforeStart] = "The series end date cannot be before the first occurrence.",
        [DomainErrorCodes.Schedule.HallUnavailable] = "This hall is already booked by another class at that time.",
        [DomainErrorCodes.Schedule.InstructorUnavailable] = "This instructor already leads another class at that time.",
        ["scheduling.instructor_duplicate_placeholder_name"] = "An instructor with that name is already on the list.",
        [DomainErrorCodes.Schedule.PractitionerCalendarUnavailable] = "This practitioner is unavailable at that time.",

        [DomainErrorCodes.Schedule.ImportRowTooFewColumns] = "This row has too few columns — title, date, start, end, capacity and discipline are the minimum.",
        [DomainErrorCodes.Schedule.ImportTitleRequired] = "This row has no class title.",
        [DomainErrorCodes.Schedule.ImportDateUnparseable] = "Could not read the date.",
        [DomainErrorCodes.Schedule.ImportStartTimeUnparseable] = "Could not read the start time.",
        [DomainErrorCodes.Schedule.ImportEndTimeUnparseable] = "Could not read the end time.",
        [DomainErrorCodes.Schedule.ImportTimeRangeInvalid] = "The end time is not later than the start time.",
        [DomainErrorCodes.Schedule.ImportCapacityInvalid] = "Capacity must be a whole number greater than zero.",
        [DomainErrorCodes.Schedule.ImportDisciplineRequired] = "This row has no discipline.",
        [DomainErrorCodes.Schedule.ImportDisciplineUnknown] = "That discipline is not in the taxonomy.",
        [DomainErrorCodes.Schedule.ImportPriceUnparseable] = "Could not read the price.",
        [DomainErrorCodes.Schedule.ImportRowNotCreated] = "This class could not be created. Try again — the other rows are unaffected.",

        [DomainErrorCodes.Booking.ClassIsFull] = "The class is full.",
        [DomainErrorCodes.Booking.DuplicateActiveBooking] = "You already have an active booking for this class.",
        [DomainErrorCodes.Booking.InvalidTransition] = "Invalid booking state for this operation.",
        [DomainErrorCodes.Booking.CancellationWindowExpired] = "The cancellation window for this booking has expired.",
        [DomainErrorCodes.Booking.NotVenueless] = "This booking belongs to a studio — the studio cancels it.",
        [DomainErrorCodes.Booking.SlotNotFound] = "The class for this booking could not be found.",
        [DomainErrorCodes.Booking.CancelNotSlotOwner] = "Only the person who runs this class can cancel its booking.",
        [DomainErrorCodes.Booking.NotFound] = "Booking not found.",
        [DomainErrorCodes.Booking.DuplicateWaitlistEntry] = "You are already on the waitlist for this class.",
        [DomainErrorCodes.Booking.SlotNotAtCapacity] = "The class is not full — book a spot directly.",
        [DomainErrorCodes.Booking.WaitlistEntryNotFound] = "Waitlist entry not found.",
        [DomainErrorCodes.Booking.InvalidWaitlistTransition] = "Invalid operation on waitlist entry.",

        [DomainErrorCodes.Crm.ClientNameRequired] = "Client first and last name are required.",
        [DomainErrorCodes.Crm.ClientEmailRequired] = "Client email address is required.",
        [DomainErrorCodes.Crm.ClientEmailInvalid] = "Client email address is not valid.",
        [DomainErrorCodes.Crm.ClientPhoneInvalid] = "Client phone number is not valid.",
        [DomainErrorCodes.Crm.ClientBlocked] = "Client is blocked and cannot be inactivated.",
        [DomainErrorCodes.Crm.ClientNotFound] = "Client not found.",

        [DomainErrorCodes.Attendance.InvalidStateTransition] = "Invalid attendance state transition.",

        [DomainErrorCodes.Notification.ChannelNotConfigured] = "Notification channel is not configured.",
        [DomainErrorCodes.Notification.DuplicateRequest] = "Duplicate notification request.",
        [DomainErrorCodes.Notification.RecipientNotResolved] = "Could not resolve the notification recipient.",
        [DomainErrorCodes.Notification.DeliveryFailed] = "Failed to deliver the notification.",
        [DomainErrorCodes.Notification.NotFound] = "Notification not found.",
        [DomainErrorCodes.Notification.InvalidRecipientRef] = "Invalid recipient for this notification channel.",
        [DomainErrorCodes.Notification.RecipientHasNoAddress] = "The recipient has no address on this notification channel.",

        [DomainErrorCodes.Messenger.PageNotConnected] = "No Facebook or Instagram Page is connected.",
        [DomainErrorCodes.Messenger.OutsideMessagingWindow] = "More than 24 hours have passed since the last message — Messenger will not deliver this notification.",
        [DomainErrorCodes.Messenger.TemplateNotApproved] = "The Messenger message template is unavailable.",

        [DomainErrorCodes.Membership.VisitsInvalid] = "Visit count must be greater than zero.",
        [DomainErrorCodes.Membership.InvalidValidityPeriod] = "Membership validity period is invalid.",
        [DomainErrorCodes.Membership.VisitsExhausted] = "No visits remaining on this membership.",
        [DomainErrorCodes.Membership.Expired] = "Membership has expired.",
        [DomainErrorCodes.Membership.Inactive] = "Membership is suspended.",
        [DomainErrorCodes.Membership.AlreadyExpired] = "Membership is already expired.",
        [DomainErrorCodes.Membership.NotFound] = "Membership not found.",
        [DomainErrorCodes.Membership.PlanNotFound] = "Membership plan not found.",
        [DomainErrorCodes.Membership.PlanNameInvalid] = "Plan name is required.",
        [DomainErrorCodes.Membership.PlanVisitsInvalid] = "Visit count must be greater than zero.",
        [DomainErrorCodes.Membership.PlanDurationInvalid] = "Plan validity must be between 1 and 3650 days.",
        [DomainErrorCodes.Membership.PlanPriceInvalid] = "Plan price must be greater than zero.",

        [DomainErrorCodes.Practitioner.PracticeSinceInFuture] = "The year you started practising can't be in the future.",
        [DomainErrorCodes.Practitioner.PracticeSinceTooEarly] = "Enter a valid year you started practising.",
        [DomainErrorCodes.Practitioner.PracticeSinceInvalid] = "Enter the year as a number, e.g. 2015.",
        [DomainErrorCodes.Practitioner.InvalidCancellationWindow] = "The cancellation window cannot be negative.",

        [DomainErrorCodes.Shop.ProductPriceInvalid] = "Product price must be greater than zero.",
        [DomainErrorCodes.Shop.ProductStockInvalid] = "Stock count cannot be negative.",
        [DomainErrorCodes.Shop.ProductUnavailable] = "Product is not available.",
        [DomainErrorCodes.Shop.ProductOutOfStock] = "Product is out of stock.",
        [DomainErrorCodes.Shop.ProductNotFound] = "Product not found.",
        [DomainErrorCodes.Shop.OrderEmpty] = "Order cannot be empty.",
        [DomainErrorCodes.Shop.OrderNotFound] = "Order not found.",
        [DomainErrorCodes.Shop.OrderNotCancellable] = "This order cannot be cancelled.",
        [DomainErrorCodes.Shop.OrderQtyInvalid] = "Order quantity must be greater than zero.",

        [DomainErrorCodes.Payment.AmountInvalid] = "Payment amount must be greater than zero.",
        [DomainErrorCodes.Payment.InvalidSignature] = "LiqPay signature is invalid.",
        [DomainErrorCodes.Payment.OrderIdExists] = "An order with this ID already exists.",
        [DomainErrorCodes.Payment.OrderAlreadySettled] = "This class is already paid for — no second payment is needed.",
        [DomainErrorCodes.Payment.AmountExceedsOutstanding] = "The payment amount is more than what is left to pay on this order. Refresh the page and try again.",
        [DomainErrorCodes.Payment.OrderAlreadyRecorded] = "A payment for this order has already been recorded.",
        [DomainErrorCodes.Payment.TerminalIntegratorNotConfigured] = "Payments through «Термінал by mono» are not available yet — the platform is not connected to monobank.",
        [DomainErrorCodes.Payment.PosProviderNotConnected] = "No terminal is connected. Check the connection in settings.",
        [DomainErrorCodes.Payment.MonobankTerminalCredentialInvalid] = "Check the merchant token and the terminal ID — the terminal ID starts with MT.",
        [DomainErrorCodes.Payment.MonobankTerminalTokenRejected] = "monobank rejected this merchant token. Check it and try again.",
        [DomainErrorCodes.Payment.MonobankTerminalVerificationUnavailable] = "Couldn't reach monobank to verify the token right now. Try again in a moment.",
        [DomainErrorCodes.Payment.MonobankTerminalNoneRegistered] = "No «Термінал by mono» terminal is registered for this token yet. Set one up in the monobank app first.",
        [DomainErrorCodes.Payment.MonobankTerminalMultipleRegistered] = "This merchant token has more than one «Термінал by mono» registered. Contact support to connect one of them.",
        [DomainErrorCodes.Payment.TerminalChargeInProgress] = "The previous «Термінал by mono» payment is still in progress. Wait a minute and try again.",
        [DomainErrorCodes.Payment.TerminalRefundRrnUnavailable] = "This refund is not ready yet: the bank has not built the transaction reference. Try again in a few minutes.",
        [DomainErrorCodes.Payment.CheckoutStillOpen] = "An online payment is still open — wait for it or resume it.",
        [DomainErrorCodes.Payment.NotFound] = "Payment not found.",
        [DomainErrorCodes.Payment.InvalidTransition] = "Invalid payment state for this operation.",
        [DomainErrorCodes.Payment.RefundRequiresCompleted] = "Refund is only possible for completed payments.",
        [DomainErrorCodes.Payment.RefundAmountInvalid] = "The refund must be more than zero and no more than the overpayment.",
        [DomainErrorCodes.Payment.OrderNotOverSettled] = "This order has no overpayment — there is nothing to refund.",
        [DomainErrorCodes.Payment.OrderNotFoundForRefund] = "Order not found.",
        [DomainErrorCodes.Payment.RefundProviderUnsupported] = "Automatic refunds are not available for this payment method yet. Refund in the provider\u0027s own dashboard and contact support to record it.",
        [DomainErrorCodes.Payment.RefundNotAcceptable] = "This is a refund, not a payment — it cannot be accepted. Its status updates on its own once the provider responds.",
        [DomainErrorCodes.Payment.RefundProviderDuplicate] = "Refunds are misconfigured — please contact support.",
        [DomainErrorCodes.Payment.LiqPayNotConfigured] = "LiqPay payments are not configured for this studio.",
        [DomainErrorCodes.Payment.LiqPayDemoCredential] = "This is a demo space — online payment does not work here.",
        [DomainErrorCodes.Payment.MonobankNotConfigured] = "Monobank payments are not configured for this studio.",
        [DomainErrorCodes.Payment.MonobankInvalidSignature] = "Monobank signature is invalid.",
        [DomainErrorCodes.Payment.MonobankInvoiceCreateFailed] = "Failed to create a Monobank invoice.",
        [DomainErrorCodes.Payment.StoredMethodTokenRequired] = "A stored card token is required.",
        [DomainErrorCodes.Payment.StoredMethodTokenHashRequired] = "A stored card token hash is required.",
        [DomainErrorCodes.Payment.StoredMethodNotFound] = "Stored payment method not found.",
        [DomainErrorCodes.Payment.ConcurrentModification] = "This payment just changed. Refresh the page and check its current status.",

        [DomainErrorCodes.Practitioner.DisplayNameRequired] = "Practitioner display name is required.",
        [DomainErrorCodes.Practitioner.DisplayNameTooLong] = $"That name is too long — {ProfileDisplayName.MaxLength} characters at most.",
        [DomainErrorCodes.Practitioner.DisplayNameLooksLikeEmail] = "That name looks like an email address and can't be used as a display name.",
        [DomainErrorCodes.Practitioner.ProfileNotFound] = "Practitioner profile not found.",
        [DomainErrorCodes.Practitioner.ProfileNotInDraft] = "Practitioner profile is not in draft state.",
        [DomainErrorCodes.Practitioner.ProfileNotActive] = "Practitioner profile is not active.",
        [DomainErrorCodes.Practitioner.ProfileCannotBeSuspended] = "Practitioner profile cannot be suspended in its current state.",
        [DomainErrorCodes.Practitioner.ProfileAlreadyDeleted] = "Practitioner profile has already been deleted.",
        [DomainErrorCodes.Practitioner.ProfileDeleted] = "Practitioner profile has been deleted.",
        [DomainErrorCodes.Practitioner.ReasonCodeRequired] = "A reason code is required.",
        [DomainErrorCodes.Practitioner.AtLeastOneDisciplineRequired] = "At least one discipline is required to activate the profile.",
        [DomainErrorCodes.Practitioner.DisciplineAlreadyAdded] = "This discipline has already been added to the profile.",
        [DomainErrorCodes.Practitioner.DisciplineNotFound] = "Discipline not found in profile.",
        [DomainErrorCodes.Practitioner.CannotRemoveLastDisciplineWhileActive] = "Cannot remove the last discipline from an active profile.",
        [DomainErrorCodes.Practitioner.TooManyDisciplines] = $"Too many disciplines — {DisciplineSelectionLimit.Max} at most.",

        [DomainErrorCodes.Practitioner.SlugRequired] = "Enter a profile link.",
        [DomainErrorCodes.Practitioner.SlugLengthInvalid] = "The link must be between 3 and 60 characters.",
        [DomainErrorCodes.Practitioner.SlugFormatInvalid] = "The link can only contain lowercase Latin letters, digits and hyphens, and cannot start or end with a hyphen.",
        [DomainErrorCodes.Practitioner.SlugAlreadyTaken] = "That link is already taken. Choose another one.",
        [DomainErrorCodes.Practitioner.SocialLinkInvalid] = "That is neither a handle nor a link for this network.",
        [DomainErrorCodes.Student.DisplayNameRequired] = "A name is required.",
        [DomainErrorCodes.Student.DisplayNameTooLong] = $"That name is too long — {ProfileDisplayName.MaxLength} characters at most.",
        [DomainErrorCodes.Student.DisplayNameLooksLikeEmail] = "That name looks like an email address and can't be used as a display name.",
        [DomainErrorCodes.Student.ProfileNotFound] = "Profile not found.",
        [DomainErrorCodes.Student.TooManyDisciplines] = $"Too many disciplines — {DisciplineSelectionLimit.Max} at most.",
        [DomainErrorCodes.Student.TeacherContactPhoneInvalid] = "That phone number is not valid.",
        [DomainErrorCodes.Student.TeacherContactEmailInvalid] = "That email address is not valid.",
        [DomainErrorCodes.Student.TeacherContactKindInvalid] = "Something went wrong. Try again.",

        [DomainErrorCodes.Trust.LedgerAlreadyExists] = "Trust ledger is already open.",
        [DomainErrorCodes.Trust.LedgerNotFound] = "Trust ledger not found.",
        [DomainErrorCodes.Trust.SignallerMustBeParticipant] = "Signaller must be a participant in the act.",
        [DomainErrorCodes.Trust.SharedActRequiresTwoParticipants] = "A shared act requires at least two participants.",
        [DomainErrorCodes.Trust.MultiplierNotNeutral] = "Act multiplier must be neutral (1.0).",
        [DomainErrorCodes.Trust.WeightNotConfiguredForAct] = "No trust weight is configured for this act type.",
        [DomainErrorCodes.Trust.SubjectMustBeOpaque] = "A trust act subject must be an opaque identifier.",

        [DomainErrorCodes.Media.UploadEmpty] = "The file is empty.",
        [DomainErrorCodes.Media.UploadTooLarge] = "The file is too large.",
        [DomainErrorCodes.Media.ContentTypeNotAllowed] = "Unsupported file format. Allowed formats: JPEG, PNG, WebP.",

        [DomainErrorCodes.Relationships.FollowBlocked] = "You cannot follow this practitioner.",
        [DomainErrorCodes.Relationships.SelfRequestForbidden] = "You cannot send a request to yourself.",
        [DomainErrorCodes.Relationships.WindowAlreadyPast] = "That time has already passed — choose a future one.",
        [DomainErrorCodes.Relationships.InterestRequestNotOpen] = "This request is already closed.",
        [DomainErrorCodes.Relationships.InterestRequestNotYetExpirable] = "This request's time has not arrived yet.",
        [DomainErrorCodes.Relationships.InterestNoteTooLong] = "The note is too long — up to 500 characters.",
        [DomainErrorCodes.Relationships.DuplicateInterestRequest] = "You have already sent a request for this time.",
        [DomainErrorCodes.Relationships.TooManyOpenRequests] = "You already have too many open requests to this practitioner.",
        [DomainErrorCodes.Relationships.InterestRequestUnavailable] = "The request could not be sent to this practitioner.",
        [DomainErrorCodes.Relationships.InterestRequestNotFound] = "Request not found.",

        [DomainErrorCodes.StudioCollaboration.NotInvited] = "Collaboration is not in invited state.",
        [DomainErrorCodes.StudioCollaboration.NotActive] = "Collaboration is not active.",
        [DomainErrorCodes.StudioCollaboration.NotPaused] = "Collaboration is not paused.",
        [DomainErrorCodes.StudioCollaboration.AlreadyTerminal] = "Collaboration is already in a terminal state.",
        [DomainErrorCodes.StudioCollaboration.ReasonCodeRequired] = "A reason code is required to end the collaboration.",
        [DomainErrorCodes.StudioCollaboration.PorukaAlreadyGranted] = "The studio has already vouched for this collaboration.",
        [DomainErrorCodes.StudioCollaboration.NotAParty] = "Only the studio itself or this practitioner can act on this collaboration.",
        [DomainErrorCodes.StudioCollaboration.NotTheAddressee] = "Only the side an invitation was addressed to can answer it.",
        [DomainErrorCodes.StudioCollaboration.NotTheInitiator] = "Only the side that sent an invitation can withdraw it.",
        [DomainErrorCodes.StudioCollaboration.NotTheStudio] = "Only the studio can vouch for someone — it stakes its own Dovira on it.",
        [DomainErrorCodes.StudioCollaboration.NotThePausingParty] = "Only the side that paused the collaboration can resume it.",
        [DomainErrorCodes.StudioCollaboration.CannotBeOwnStudio] = "You can't request collaboration with your own studio.",

        [DomainErrorCodes.Legal.NotFound] = "That version of the document was not found.",
        [DomainErrorCodes.Legal.DraftAlreadyExists] = "This document already has an unfinished draft — open it instead of starting another.",
        [DomainErrorCodes.Legal.DocumentIsPublished] = "A published version cannot be edited: people have already accepted this text. Create a new version.",
        [DomainErrorCodes.Legal.InvalidStatusTransition] = "That action is not available for a version in this state.",
        [DomainErrorCodes.Legal.TranslationRequired] = "Add the text in at least one language before publishing.",
        [DomainErrorCodes.Legal.EffectiveDateInFuture] = "The effective date cannot be in the future.",
        [DomainErrorCodes.Legal.TitleRequired] = "Add a title for this language — the text is not saved without one.",
        [DomainErrorCodes.Legal.BodyTooLong] = "The text is too long: 200,000 characters maximum per language.",
        [DomainErrorCodes.Legal.ConcurrentPublish] = "Someone else published this document in the meantime. Reload the page to see which version is now in force.",
        [DomainErrorCodes.Legal.ConcurrentChange] = "Someone else just changed this document. Reload the page and try again.",
        [DomainErrorCodes.Legal.TranslationConflict] = "Someone else just changed the text in this language. Reload the page and try again.",

        [DomainErrorCodes.Platform.ProRequired] = "This feature is available on the Pro plan only.",
        [DomainErrorCodes.Subscription.PlanNotPurchasable] = "This plan can't be purchased this way.",
        [DomainErrorCodes.Subscription.AlreadyExists] = "You already have a subscription — check its state under «Subscription».",
        [DomainErrorCodes.Subscription.ProviderNotConfigured] = "Online payment is temporarily unavailable. Try again later.",
        [DomainErrorCodes.Subscription.CancellationAlreadyScheduled] = "Cancellation is already scheduled — the subscription stays active until the current period ends.",
        [DomainErrorCodes.Subscription.TermsNotPublished] = "Subscribing is temporarily unavailable: no current edition of the offer is published. Try again later.",
        [DomainErrorCodes.Subscription.TermsChanged] = "The offer changed while this page was open. Review the new edition and try again.",

        [DomainErrorCodes.Enrollment.NotActive] = "This enrollment is no longer active.",
        [DomainErrorCodes.Enrollment.StepNotInPath] = "That step is no longer part of this path.",
        [DomainErrorCodes.Enrollment.NotFound] = "Enrollment not found.",
        [DomainErrorCodes.Enrollment.PathNotPublished] = "This path is no longer published.",
        [DomainErrorCodes.Enrollment.AlreadyEnrolled] = "This client is already enrolled in this path.",
        [DomainErrorCodes.Enrollment.SubjectKindMismatch] = "This person cannot be enrolled in this learning plan.",
        [DomainErrorCodes.Enrollment.CannotEnrolInOwnPlan] = "You cannot enrol in your own learning plan.",
        [DomainErrorCodes.Enrollment.NoOpenTeacherEdge] = "You can only enrol your own students.",
        [DomainErrorCodes.LearningPath.StepContentOutOfScope] = "That lesson is not one of your pages — pick another.",
    };

    public static string Localize(string errorCode, string? culture = null)
    {
        var dict = ResolveDict(culture ?? CultureInfo.CurrentUICulture.Name);
        if (dict.TryGetValue(errorCode, out var msg)) return msg;
        if (En.TryGetValue(errorCode, out var fallback)) return fallback;
        return $"Error: {errorCode}";
    }

    /// <summary>
    /// True when this code has a real, translated sentence — false when all `Localize` could offer is
    /// «Error: some.code». The difference matters (#2708): a caller showing a rejection to a PERSON must
    /// never put a raw error code in front of them (AGENTS.md — no technical values in the UI), so it
    /// needs to know whether the message it is about to render is a sentence or a symbol.
    /// </summary>
    public static bool TryLocalize(string errorCode, out string message, string? culture = null)
    {
        var dict = ResolveDict(culture ?? CultureInfo.CurrentUICulture.Name);
        if (dict.TryGetValue(errorCode, out var msg)) { message = msg; return true; }
        if (En.TryGetValue(errorCode, out var fallback)) { message = fallback; return true; }

        message = string.Empty;
        return false;
    }

    /// <summary>
    /// The same test `DomainProblemDetailsMiddleware` uses to recognise a domain rejection: a
    /// dot-namespaced code, not a prose message. Shared so the HTTP net and the circuit's net (#2708)
    /// cannot drift apart on what counts as one.
    ///
    /// #5417 — a third caller: PlatformTelegramWebhookEndpoints, which must answer 200 to anything a
    /// retry cannot fix. Note the strictness is load-bearing rather than incidental: a message like
    /// `telegram.binding_code_too_long: 19 > 16` carries spaces and therefore does NOT qualify, so an
    /// exception that appends detail after its code is treated as an unexpected failure rather than a
    /// domain one. That is a real fork in behaviour, and it is why the middleware's own private copy
    /// of this predicate was deleted in favour of this one — it had already drifted, which is exactly
    /// what the paragraph above says must not happen.
    /// </summary>
    public static bool IsDomainErrorCode(string message) =>
        !string.IsNullOrWhiteSpace(message)
        && message.Contains('.')
        && !message.Contains(' ')
        && !message.Contains('\n');

    public static int HttpStatusFor(string errorCode) => errorCode switch
    {
        DomainErrorCodes.Tenant.Suspended => 403,
        DomainErrorCodes.Tenant.ContextRequired => 401,
        DomainErrorCodes.Tenant.SlugNotFound => 404,
        DomainErrorCodes.Tenant.BookingNotOpen => 403,
        DomainErrorCodes.Booking.NotFound => 404,
        DomainErrorCodes.Crm.ClientNotFound => 404,
        DomainErrorCodes.Schedule.SlotNotFound => 404,
        DomainErrorCodes.Membership.NotFound => 404,
        DomainErrorCodes.Membership.PlanNotFound => 404,
        DomainErrorCodes.Shop.ProductNotFound => 404,
        DomainErrorCodes.Shop.OrderNotFound => 404,
        DomainErrorCodes.Payment.NotFound => 404,
        DomainErrorCodes.Payment.InvalidSignature => 400,
        DomainErrorCodes.Payment.LiqPayNotConfigured => 503,
        DomainErrorCodes.Payment.StoredMethodNotFound => 404,
        DomainErrorCodes.Payment.ConcurrentModification => 409,
        DomainErrorCodes.Booking.WaitlistEntryNotFound => 404,
        DomainErrorCodes.Practitioner.ProfileNotFound => 404,
        DomainErrorCodes.Practitioner.ProfileAlreadyDeleted => 404,
        DomainErrorCodes.Practitioner.ProfileDeleted => 404,
        DomainErrorCodes.Student.ProfileNotFound => 404,
        DomainErrorCodes.Trust.LedgerNotFound => 404,
        DomainErrorCodes.Relationships.InterestRequestNotFound => 404,
        // #5505 — a refusal about WHO is asking, not about the request being unprocessable: the caller is
        // neither party to this collaboration. 403, not the 422 default.
        DomainErrorCodes.StudioCollaboration.NotAParty => 403,
        DomainErrorCodes.StudioCollaboration.NotTheAddressee => 403,
        DomainErrorCodes.StudioCollaboration.NotTheInitiator => 403,
        DomainErrorCodes.StudioCollaboration.NotTheStudio => 403,
        DomainErrorCodes.StudioCollaboration.NotThePausingParty => 403,
        DomainErrorCodes.StudioCollaboration.CannotBeOwnStudio => 403,
        _ => 422
    };

    private static IReadOnlyDictionary<string, string> ResolveDict(string? culture) =>
        culture is not null && culture.StartsWith("uk", StringComparison.OrdinalIgnoreCase) ? UkUA : En;
}
