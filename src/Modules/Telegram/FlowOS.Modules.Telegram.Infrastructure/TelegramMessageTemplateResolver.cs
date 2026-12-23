// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal sealed class TelegramMessageTemplateResolver : ITelegramMessageTemplateResolver
{
    // #3890 — the four "host" legs, the only templates this contract carries named placeholders for.
    // Every other key resolves exactly as before: no entry here, no substitution attempted.
    private static readonly Dictionary<string, string[]> RequiredParameters = new(StringComparer.Ordinal)
    {
        [TelegramTemplateKeys.BookingHostNotified] = ["Name", "ClassName"],
        [TelegramTemplateKeys.SeekMatch] = ["ClassName", "When"],
        [TelegramTemplateKeys.BookingHostCancelled] = ["Name", "ClassName"],
        [TelegramTemplateKeys.BookingHostSeatReleased] = ["Name", "ClassName"],
        [TelegramTemplateKeys.BookingParticipantCancelled] = ["ClassName"],
        // D52-P8 — «Де» (hall · address · clarification) is part of the message when the notification carries it; without it the static text below is what is sent.
        [TelegramTemplateKeys.BookingConfirmed] = ["ClassName", "When", "Where"],
        [TelegramTemplateKeys.BookingReminderUpcoming] = ["ClassName", "When", "Where"],
        [TelegramTemplateKeys.ClassMovedOnline] = ["ClassName", "When"],
        [TelegramTemplateKeys.BookingTransferProposed] = ["ClassName", "From", "To", "Proposer"],
        [TelegramTemplateKeys.LeaderReplaced] = ["ClassName", "When", "Leader", "PreviousLeader"],
        [TelegramTemplateKeys.AttendanceHostRegisteredParticipant] = ["Name", "ClassName"],
        [TelegramTemplateKeys.PaymentHostReceived] = ["Name", "Price"],
        // #5886 — the refund-owed twin of the entry directly above.
        [TelegramTemplateKeys.PaymentHostRefundOwed] = ["Name", "Price"],
        // #4514 — the adoption code a still-Pending binding's /start reply carries.
        [TelegramTemplateKeys.StartOnboardingPrompt] = ["Code"],
        // #6336 — the booking reply that carries the online checkout.
        [TelegramTemplateKeys.BookingPaymentRequired] = ["PayUrl"],
        [TelegramTemplateKeys.BookingPaymentOffered] = ["PayUrl"],
    };

    private readonly ILogger<TelegramMessageTemplateResolver> _logger;

    public TelegramMessageTemplateResolver(ILogger<TelegramMessageTemplateResolver> logger) => _logger = logger;

    static TelegramMessageTemplateResolver()
    {
        foreach (var (key, texts) in TelegramSubscriptionNotices.All)
            Templates.Add(key, texts);
    }

    private static readonly Dictionary<string, Dictionary<string, string>> Templates = new()
    {
        [TelegramTemplateKeys.StartOnboardingPrompt] = new()
        {
            ["en"] = "Welcome! Your account has been created. Use /help to see available commands.",
            ["uk"] = "Ласкаво просимо! Ваш акаунт створено. Використовуйте /help, щоб переглянути доступні команди.",
            ["uk-UA"] = "Ласкаво просимо! Ваш акаунт створено. Використовуйте /help, щоб переглянути доступні команди.",
        },
        [TelegramTemplateKeys.StartWelcomeBack] = new()
        {
            ["en"] = "Welcome back! How can we help you today?",
            ["uk"] = "З поверненням! Чим ми можемо допомогти?",
            ["uk-UA"] = "З поверненням! Чим ми можемо допомогти?",
        },
        [TelegramTemplateKeys.StartRevoked] = new()
        {
            ["en"] = "Your account access has been revoked. Please contact your studio for assistance.",
            ["uk"] = "Доступ до вашого акаунта скасовано. Зверніться до студії для допомоги.",
            ["uk-UA"] = "Доступ до вашого акаунта скасовано. Зверніться до студії для допомоги.",
        },
        // #2570 — the link worked. Say so plainly: from now on this account actually receives things,
        // which until now no account ever did.
        [TelegramTemplateKeys.PhoneVerified] = new()
        {
            ["en"] = "Phone number verified. You can book classes now.",
            ["uk"] = "Номер телефону підтверджено. Тепер ви можете записуватися на заняття.",
            ["uk-UA"] = "Номер телефону підтверджено. Тепер ви можете записуватися на заняття.",
        },
        [TelegramTemplateKeys.PhoneVerificationFailed] = new()
        {
            ["en"] = "We could not verify your phone number just now. Please try sharing your contact again.",
            ["uk"] = "Не вдалося підтвердити ваш номер телефону. Спробуйте поділитися контактом ще раз.",
            ["uk-UA"] = "Не вдалося підтвердити ваш номер телефону. Спробуйте поділитися контактом ще раз.",
        },
        [TelegramTemplateKeys.StartLinked] = new()
        {
            ["en"] = "Connected. You'll now get your booking and waitlist updates here.",
            ["uk"] = "Підключено. Тепер ви отримуватимете тут сповіщення про записи та чергу очікування.",
            ["uk-UA"] = "Підключено. Тепер ви отримуватимете тут сповіщення про записи та чергу очікування.",
        },
        // #4503 — connecting is personal, on purpose: this chat is about to receive booking and payment
        // details for whoever types the command, so it must be a chat only they can read.
        [TelegramTemplateKeys.StartWrongChatType] = new()
        {
            ["en"] = "Please message me privately to connect your account — a group chat can't be used for personal notifications.",
            ["uk"] = "Напишіть мені особисто, щоб підключити акаунт — групу не можна використовувати для особистих сповіщень.",
            ["uk-UA"] = "Напишіть мені особисто, щоб підключити акаунт — групу не можна використовувати для особистих сповіщень.",
        },
        // #4527 — the inverse of #4503's StartWrongChatType: an announcement channel IS a group by
        // definition, so /confirm refuses everywhere else instead of the other way around.
        [TelegramTemplateKeys.ConfirmWrongChatType] = new()
        {
            ["en"] = "This command only works inside the group you want to register as an announcement channel.",
            ["uk"] = "Ця команда працює лише в групі, яку ви хочете зареєструвати як групу для оголошень.",
            ["uk-UA"] = "Ця команда працює лише в групі, яку ви хочете зареєструвати як групу для оголошень.",
        },
        [TelegramTemplateKeys.ConfirmSucceeded] = new()
        {
            ["en"] = "Done — this group is now registered to receive this studio's announcements.",
            ["uk"] = "Готово — цю групу зареєстровано для отримання оголошень студії.",
            ["uk-UA"] = "Готово — цю групу зареєстровано для отримання оголошень студії.",
        },
        [TelegramTemplateKeys.ConfirmFailed] = new()
        {
            ["en"] = "Couldn't confirm this group — the code may be wrong, expired, already used, or you may not be an admin here. Get a new code from Studio settings.",
            ["uk"] = "Не вдалося підтвердити цю групу — можливо, код неправильний, прострочений чи вже використаний, або ви не адміністратор цієї групи. Отримайте новий код у налаштуваннях студії.",
            ["uk-UA"] = "Не вдалося підтвердити цю групу — можливо, код неправильний, прострочений чи вже використаний, або ви не адміністратор цієї групи. Отримайте новий код у налаштуваннях студії.",
        },
        [TelegramTemplateKeys.ScheduleUpcomingSlots] = new()
        {
            ["en"] = "Here are the upcoming available sessions:",
            ["uk"] = "Ось найближчі доступні заняття:",
            ["uk-UA"] = "Ось найближчі доступні заняття:",
        },
        [TelegramTemplateKeys.ScheduleNoSlots] = new()
        {
            ["en"] = "No upcoming sessions available at this time.",
            ["uk"] = "Наразі немає доступних занять.",
            ["uk-UA"] = "Наразі немає доступних занять.",
        },
        [TelegramTemplateKeys.BookingConfirmed] = new()
        {
            ["en"] = "Your booking is confirmed!",
            ["uk"] = "Ваш запис підтверджено!",
            ["uk-UA"] = "Ваш запис підтверджено!",
        },
        // #5623 — the static fallback of the reminder: true without any parameter. Until D52-P8 this key had NO Telegram text at all, so a reminder requested on
        // Telegram was refused here («No Telegram template registered») and never sent.
        [TelegramTemplateKeys.BookingReminderUpcoming] = new()
        {
            ["en"] = "You have a class coming up soon. See the details in FlowOS.",
            ["uk"] = "Скоро ваше заняття. Деталі — у FlowOS.",
            ["uk-UA"] = "Скоро ваше заняття. Деталі — у FlowOS.",
        },
        // #6336 — static fallbacks for the two checkout replies: never a raw {PayUrl}, and still true
        // without the link, since the same checkout is reachable from the class page in FlowOS.
        [TelegramTemplateKeys.BookingPaymentRequired] = new()
        {
            ["en"] = "Your booking is confirmed. This studio asks for payment in advance — you can pay online for this class in FlowOS.",
            ["uk"] = "Ваш запис підтверджено. Студія просить оплатити заняття заздалегідь — оплатити онлайн можна у FlowOS.",
            ["uk-UA"] = "Ваш запис підтверджено. Студія просить оплатити заняття заздалегідь — оплатити онлайн можна у FlowOS.",
        },
        [TelegramTemplateKeys.BookingPaymentOffered] = new()
        {
            ["en"] = "Your booking is confirmed! You can pay online in FlowOS or at the studio.",
            ["uk"] = "Ваш запис підтверджено! Оплатити можна онлайн у FlowOS або на місці, у студії.",
            ["uk-UA"] = "Ваш запис підтверджено! Оплатити можна онлайн у FlowOS або на місці, у студії.",
        },
        // The seat is NOT held for them (owner ruling 2026-07-12): whoever books first takes it. The
        // wording says so plainly rather than promising a reservation the domain does not make.
        // #3645 — addressed to the instructor/host, resolved via the same actor-keyed binding as any other
        // staff notification (ResolveActorAsync below, ITelegramIdentityBindingRepository.FindActiveByActorIdAsync).
        [TelegramTemplateKeys.BookingHostNotified] = new()
        {
            ["en"] = "New booking for your class.",
            ["uk"] = "Новий запис на ваше заняття.",
            ["uk-UA"] = "Новий запис на ваше заняття.",
        },
        // #3871 — a seat given back, told to the studio side. Two messages, because the host acts on them
        // differently: someone left a class that may be worth refilling, versus a hold that was never paid.
        [TelegramTemplateKeys.BookingHostCancelled] = new()
        {
            ["en"] = "A booking on your class was cancelled.",
            ["uk"] = "Скасовано запис на ваше заняття.",
            ["uk-UA"] = "Скасовано запис на ваше заняття.",
        },
        [TelegramTemplateKeys.BookingHostSeatReleased] = new()
        {
            ["en"] = "A held place in your class was not paid for in time and is available again.",
            ["uk"] = "Запис на вашому занятті не оплачено вчасно — місце знову вільне.",
            ["uk-UA"] = "Запис на вашому занятті не оплачено вчасно — місце знову вільне.",
        },
        // #6553 — the participant's own half of BookingCancelled: someone ELSE cancelled a booking that was
        // theirs. Distinct from BookingCancelled below, which is the client's own self-cancel confirmation.
        [TelegramTemplateKeys.BookingParticipantCancelled] = new()
        {
            ["en"] = "Your booking was cancelled.",
            ["uk"] = "Ваш запис скасовано.",
            ["uk-UA"] = "Ваш запис скасовано.",
        },
        // #7902 — the class a person booked in a hall is now online (the plain form, when the request lacks the class).
        [TelegramTemplateKeys.BookingTransferProposed] = new()
        {
            ["en"] = "You are asked to move your booking to another time. Answer in FlowOS.",
            ["uk"] = "Вам пропонують перенести запис на інший час. Відповідь — у FlowOS.",
            ["uk-UA"] = "Вам пропонують перенести запис на інший час. Відповідь — у FlowOS.",
        },
        [TelegramTemplateKeys.ClassMovedOnline] = new()
        {
            ["en"] = "A class you booked is now online. You can leave it before it starts.",
            ["uk"] = "Заняття, на яке ви записані, тепер онлайн. До початку ви можете від нього відмовитися.",
            ["uk-UA"] = "Заняття, на яке ви записані, тепер онлайн. До початку ви можете від нього відмовитися.",
        },
        // #7427 — the leader of a class a person booked was replaced (the plain form, when the request lacks the class).
        [TelegramTemplateKeys.LeaderReplaced] = new()
        {
            ["en"] = "The leader of a class you booked has changed. You can leave it before it starts.",
            ["uk"] = "У заняття, на яке ви записані, змінився ведучий. До початку ви можете від нього відмовитися.",
            ["uk-UA"] = "У заняття, на яке ви записані, змінився ведучий. До початку ви можете від нього відмовитися.",
        },
        // #6126 — the roster analogue of the two entries above: a host added a walk-in with a phone number.
        [TelegramTemplateKeys.AttendanceHostRegisteredParticipant] = new()
        {
            ["en"] = "You registered a participant for your class.",
            ["uk"] = "Ви зареєстрували учасника на своє заняття.",
            ["uk-UA"] = "Ви зареєстрували учасника на своє заняття.",
        },
        // #3872 — money arrived. This is the DEGRADE fallback (kept static — see ParameterizedTemplates
        // below for the copy used when the request carries Name + Price).
        [TelegramTemplateKeys.PaymentHostReceived] = new()
        {
            ["en"] = "A payment for one of your classes has arrived. See the details in FlowOS.",
            ["uk"] = "Надійшла оплата за ваше заняття. Деталі — у FlowOS.",
            ["uk-UA"] = "Надійшла оплата за ваше заняття. Деталі — у FlowOS.",
        },
        // #5886 — this is the DEGRADE fallback; see ParameterizedTemplates below for the copy used when
        // the request carries Name + Price.
        [TelegramTemplateKeys.PaymentHostRefundOwed] = new()
        {
            ["en"] = "A payment in your studio is owed back to the person who paid it. See the details in FlowOS.",
            ["uk"] = "Потрібно повернути оплату платникові. Деталі — у FlowOS.",
            ["uk-UA"] = "Потрібно повернути оплату платникові. Деталі — у FlowOS.",
        },
        // DEC-339 item 3 (#7628) — no cause and no parameter: the operator's free text never reaches the owner.
        [TelegramTemplateKeys.TenantSuspended] = new()
        {
            ["en"] = "The FlowOS platform operator suspended your space: bookings and sign-ups are paused, your data is kept. Open FlowOS to see where it stands, or write to support.",
            ["uk"] = "Оператор платформи FlowOS призупинив ваш простір: записи й реєстрації на паузі, дані збережено. Відкрийте FlowOS, щоб побачити стан, або напишіть у підтримку.",
            ["uk-UA"] = "Оператор платформи FlowOS призупинив ваш простір: записи й реєстрації на паузі, дані збережено. Відкрийте FlowOS, щоб побачити стан, або напишіть у підтримку.",
        },
        [TelegramTemplateKeys.HallSeek] = new()
        {
            ["en"] = "A hall that fits your «Looking for a hall» request is available. Open FlowOS to see it.",
            ["uk"] = "Зʼявився зал, який підходить під ваш запит «Шукаю зал». Відкрийте FlowOS.",
            ["uk-UA"] = "Зʼявився зал, який підходить під ваш запит «Шукаю зал». Відкрийте FlowOS.",
        },
        [TelegramTemplateKeys.HallSeekOffer] = new()
        {
            ["en"] = "A space offered you a hall for your «Looking for a hall» request. Open FlowOS to book it or decline.",
            ["uk"] = "Простір запропонував вам зал за запитом «Шукаю зал». Відкрийте FlowOS, щоб забронювати або відхилити.",
            ["uk-UA"] = "Простір запропонував вам зал за запитом «Шукаю зал». Відкрийте FlowOS, щоб забронювати або відхилити.",
        },
        [TelegramTemplateKeys.SeekMatch] = new()
        {
            ["en"] = "A class you were looking for has appeared.",
            ["uk"] = "Зʼявилось заняття, яке ви шукали.",
            ["uk-UA"] = "Зʼявилось заняття, яке ви шукали.",
        },
        [TelegramTemplateKeys.WaitlistPromoted] = new()
        {
            ["en"] = "A place has opened up and you are next in the queue — book it before someone else does.",
            ["uk"] = "Місце звільнилось, і ви наступні в черзі — запишіться, поки його не зайняв хтось інший.",
            ["uk-UA"] = "Місце звільнилось, і ви наступні в черзі — запишіться, поки його не зайняв хтось інший.",
        },
        [TelegramTemplateKeys.BookingClassFull] = new()
        {
            ["en"] = "This session is full. You can join the waitlist.",
            ["uk"] = "Заняття заповнене. Ви можете стати до черги очікування.",
            ["uk-UA"] = "Заняття заповнене. Ви можете стати до черги очікування.",
        },
        [TelegramTemplateKeys.BookingFailed] = new()
        {
            ["en"] = "That didn't go through. Nothing was changed — please try again.",
            ["uk"] = "Не вдалося виконати. Нічого не змінено — спробуйте ще раз.",
            ["uk-UA"] = "Не вдалося виконати. Нічого не змінено — спробуйте ще раз.",
        },
        [TelegramTemplateKeys.BookingAlreadyBooked] = new()
        {
            ["en"] = "You already have a booking for this session.",
            ["uk"] = "Ви вже зареєстровані на це заняття.",
            ["uk-UA"] = "Ви вже зареєстровані на це заняття.",
        },
        [TelegramTemplateKeys.BookingCancelled] = new()
        {
            ["en"] = "Your booking has been cancelled.",
            ["uk"] = "Ваш запис скасовано.",
            ["uk-UA"] = "Ваш запис скасовано.",
        },
        [TelegramTemplateKeys.BookingCancelConfirm] = new()
        {
            ["en"] = "Cancel this booking? Refunds follow the space's rules.",
            ["uk"] = "Скасувати цей запис? Повернення коштів — за правилами простору.",
            ["uk-UA"] = "Скасувати цей запис? Повернення коштів — за правилами простору.",
        },
        [TelegramTemplateKeys.BookingCancelKept] = new()
        {
            ["en"] = "Your booking stays as it is.",
            ["uk"] = "Запис залишається без змін.",
            ["uk-UA"] = "Запис залишається без змін.",
        },
        [TelegramTemplateKeys.ButtonCancelBooking] = new()
        {
            ["en"] = "Cancel",
            ["uk"] = "Скасувати",
            ["uk-UA"] = "Скасувати",
        },
        [TelegramTemplateKeys.ButtonYesCancel] = new()
        {
            ["en"] = "Yes, cancel",
            ["uk"] = "Так, скасувати",
            ["uk-UA"] = "Так, скасувати",
        },
        [TelegramTemplateKeys.ButtonNo] = new()
        {
            ["en"] = "No",
            ["uk"] = "Ні",
            ["uk-UA"] = "Ні",
        },
        [TelegramTemplateKeys.ButtonTakeSeat] = new()
        {
            ["en"] = "Take the seat",
            ["uk"] = "Взяти місце",
            ["uk-UA"] = "Взяти місце",
        },
        [TelegramTemplateKeys.ButtonMyBooking] = new()
        {
            ["en"] = "My booking",
            ["uk"] = "Мій запис",
            ["uk-UA"] = "Мій запис",
        },
        [TelegramTemplateKeys.ButtonRoute] = new()
        {
            ["en"] = "Route",
            ["uk"] = "Маршрут",
            ["uk-UA"] = "Маршрут",
        },
        [TelegramTemplateKeys.WaitlistSeatTaken] = new()
        {
            ["en"] = "The seat is yours — you have taken it. Book the class to confirm your place.",
            ["uk"] = "Місце за вами — ви його взяли. Запишіться на заняття, щоб підтвердити участь.",
            ["uk-UA"] = "Місце за вами — ви його взяли. Запишіться на заняття, щоб підтвердити участь.",
        },
        [TelegramTemplateKeys.WaitlistOfferGone] = new()
        {
            ["en"] = "This offer is no longer available.",
            ["uk"] = "Ця пропозиція вже недоступна.",
            ["uk-UA"] = "Ця пропозиція вже недоступна.",
        },
        [TelegramTemplateKeys.BookingCancellationClosed] = new()
        {
            ["en"] = "This session has already started, so it can no longer be cancelled.",
            ["uk"] = "Заняття вже почалося, тому скасувати запис більше не можна.",
            ["uk-UA"] = "Заняття вже почалося, тому скасувати запис більше не можна.",
        },
        [TelegramTemplateKeys.BookingCancelledWithoutRefund] = new()
        {
            ["en"] = "Your booking has been cancelled. The cancellation window had passed, so the payment is not returned.",
            ["uk"] = "Ваш запис скасовано. Вікно скасування минуло, тому оплата не повертається.",
            ["uk-UA"] = "Ваш запис скасовано. Вікно скасування минуло, тому оплата не повертається.",
        },
        [TelegramTemplateKeys.BookingCancelledMovedLate] = new()
        {
            ["en"] = "Your booking has been cancelled. No refund: the booking was moved after the deadline.",
            ["uk"] = "Ваш запис скасовано. Без повернення: запис перенесено після терміну.",
            ["uk-UA"] = "Ваш запис скасовано. Без повернення: запис перенесено після терміну.",
        },
        [TelegramTemplateKeys.BookingUpcomingList] = new()
        {
            ["en"] = "Your upcoming bookings:",
            ["uk"] = "Ваші майбутні записи:",
            ["uk-UA"] = "Ваші майбутні записи:",
        },
        [TelegramTemplateKeys.BookingNoUpcoming] = new()
        {
            ["en"] = "You have no upcoming bookings.",
            ["uk"] = "У вас немає майбутніх записів.",
            ["uk-UA"] = "У вас немає майбутніх записів.",
        },
        [TelegramTemplateKeys.ErrorBindingRequired] = new()
        {
            ["en"] = "Please register first by sending /start.",
            ["uk"] = "Спершу зареєструйтеся: надішліть /start.",
            ["uk-UA"] = "Спершу зареєструйтеся: надішліть /start.",
        },
        [TelegramTemplateKeys.ErrorAccountNotLinked] = new()
        {
            ["en"] = "Your Telegram account is not linked to a studio account. Please contact your studio.",
            ["uk"] = "Ваш Telegram не прив’язаний до акаунта студії. Зверніться до студії.",
            ["uk-UA"] = "Ваш Telegram не прив’язаний до акаунта студії. Зверніться до студії.",
        },
    };

    // #3890 — the parameterized companions of the four "host" legs above. Kept SEPARATE from Templates,
    // never overwriting it: Templates is the degrade fallback (today's static text), and it must stay
    // parameter-free forever, or the branch that falls back to it would leak a raw {Token} itself.
    private static readonly Dictionary<string, Dictionary<string, string>> ParameterizedTemplates = new()
    {
        [TelegramTemplateKeys.BookingHostNotified] = new()
        {
            ["en"] = "New booking for {ClassName} from {Name}.",
            ["uk"] = "Новий запис на заняття «{ClassName}»: {Name}.",
            ["uk-UA"] = "Новий запис на заняття «{ClassName}»: {Name}.",
        },
        [TelegramTemplateKeys.BookingHostCancelled] = new()
        {
            ["en"] = "{Name} cancelled their booking for {ClassName}.",
            ["uk"] = "Скасовано запис на заняття «{ClassName}»: {Name}.",
            ["uk-UA"] = "Скасовано запис на заняття «{ClassName}»: {Name}.",
        },
        [TelegramTemplateKeys.BookingHostSeatReleased] = new()
        {
            ["en"] = "A held place in {ClassName} for {Name} was not paid for in time and is available again.",
            ["uk"] = "Запис на заняття «{ClassName}» не оплачено вчасно — місце знову вільне. Учасник: {Name}.",
            ["uk-UA"] = "Запис на заняття «{ClassName}» не оплачено вчасно — місце знову вільне. Учасник: {Name}.",
        },
        [TelegramTemplateKeys.BookingConfirmed] = new()
        {
            ["en"] = "Your booking is confirmed: {ClassName}, {When}. Where: {Where}.",
            ["uk"] = "Ваш запис підтверджено: «{ClassName}», {When}. Де: {Where}.",
            ["uk-UA"] = "Ваш запис підтверджено: «{ClassName}», {When}. Де: {Where}.",
        },
        [TelegramTemplateKeys.BookingReminderUpcoming] = new()
        {
            ["en"] = "{ClassName} starts {When}. Where: {Where}. See you there.",
            ["uk"] = "«{ClassName}» починається {When}. Де: {Where}. До зустрічі.",
            ["uk-UA"] = "«{ClassName}» починається {When}. Де: {Where}. До зустрічі.",
        },
        [TelegramTemplateKeys.BookingParticipantCancelled] = new()
        {
            ["en"] = "Your booking for {ClassName} was cancelled.",
            ["uk"] = "Скасовано ваш запис на «{ClassName}».",
            ["uk-UA"] = "Скасовано ваш запис на «{ClassName}».",
        },
        [TelegramTemplateKeys.BookingTransferProposed] = new()
        {
            ["en"] = "{Proposer} suggests moving {ClassName}: {From} → {To}. Answer in FlowOS.",
            ["uk"] = "{Proposer} пропонує перенести «{ClassName}»: {From} → {To}. Відповідь — у FlowOS.",
            ["uk-UA"] = "{Proposer} пропонує перенести «{ClassName}»: {From} → {To}. Відповідь — у FlowOS.",
        },
        [TelegramTemplateKeys.ClassMovedOnline] = new()
        {
            ["en"] = "{ClassName} on {When} is now online. The way in shows on the class page shortly before it starts; you can leave it before then.",
            ["uk"] = "Заняття «{ClassName}» {When} тепер онлайн. Посилання з’явиться на сторінці заняття незадовго до початку; до цього ви можете відмовитися.",
            ["uk-UA"] = "Заняття «{ClassName}» {When} тепер онлайн. Посилання з’явиться на сторінці заняття незадовго до початку; до цього ви можете відмовитися.",
        },
        [TelegramTemplateKeys.LeaderReplaced] = new()
        {
            ["en"] = "{ClassName} on {When} is led by {Leader} instead of {PreviousLeader}. You can leave it before it starts.",
            ["uk"] = "Заняття «{ClassName}» {When}: веде {Leader} · замість {PreviousLeader}. До початку ви можете відмовитися.",
            ["uk-UA"] = "Заняття «{ClassName}» {When}: веде {Leader} · замість {PreviousLeader}. До початку ви можете відмовитися.",
        },
        [TelegramTemplateKeys.AttendanceHostRegisteredParticipant] = new()
        {
            ["en"] = "{Name} was added to {ClassName}.",
            ["uk"] = "{Name} додано до заняття «{ClassName}».",
            ["uk-UA"] = "{Name} додано до заняття «{ClassName}».",
        },
        [TelegramTemplateKeys.PaymentHostReceived] = new()
        {
            ["en"] = "A payment of {Price} from {Name} has arrived. See the details in FlowOS.",
            ["uk"] = "Надійшла оплата {Price}. Платник: {Name}. Деталі — у FlowOS.",
            ["uk-UA"] = "Надійшла оплата {Price}. Платник: {Name}. Деталі — у FlowOS.",
        },
        [TelegramTemplateKeys.PaymentHostRefundOwed] = new()
        {
            ["en"] = "A payment of {Price} from {Name} is owed back to them. See the details in FlowOS.",
            ["uk"] = "Потрібно повернути оплату {Price}. Платник: {Name}. Деталі — у FlowOS.",
            ["uk-UA"] = "Потрібно повернути оплату {Price}. Платник: {Name}. Деталі — у FlowOS.",
        },
        [TelegramTemplateKeys.BookingPaymentRequired] = new()
        {
            ["en"] = "Your booking is confirmed. This studio asks for payment in advance — pay online here: {PayUrl}",
            ["uk"] = "Ваш запис підтверджено. Студія просить оплатити заняття заздалегідь — оплатити онлайн: {PayUrl}",
            ["uk-UA"] = "Ваш запис підтверджено. Студія просить оплатити заняття заздалегідь — оплатити онлайн: {PayUrl}",
        },
        [TelegramTemplateKeys.BookingPaymentOffered] = new()
        {
            ["en"] = "Your booking is confirmed! Pay online now: {PayUrl} — or pay at the studio.",
            ["uk"] = "Ваш запис підтверджено! Оплатити онлайн зараз: {PayUrl} — або на місці, у студії.",
            ["uk-UA"] = "Ваш запис підтверджено! Оплатити онлайн зараз: {PayUrl} — або на місці, у студії.",
        },
        // #4514 — the parameterized companion of StartOnboardingPrompt above: this binding is Pending, and
        // this code is how the signed-in person names it from Notifications settings without a fresh deep
        // link. Valid for 15 minutes (TelegramLinkCode.Lifetime, reused by the adoption code).
        [TelegramTemplateKeys.StartOnboardingPrompt] = new()
        {
            ["en"] = "Welcome! Your account has been created. To receive notifications here, enter this code in FlowOS → Notifications settings: {Code} (valid 15 minutes). Or use /help to see available commands.",
            ["uk"] = "Ласкаво просимо! Ваш акаунт створено. Щоб отримувати тут сповіщення, введіть цей код у FlowOS → Налаштування сповіщень: {Code} (дійсний 15 хвилин). Або скористайтеся /help, щоб переглянути доступні команди.",
            ["uk-UA"] = "Ласкаво просимо! Ваш акаунт створено. Щоб отримувати тут сповіщення, введіть цей код у FlowOS → Налаштування сповіщень: {Code} (дійсний 15 хвилин). Або скористайтеся /help, щоб переглянути доступні команди.",
        },
    };

    // #3644 — a REQUESTED key is channel-agnostic; a TEMPLATE key here is not. `RequestNotificationCommand`
    // is raised once and may be delivered on whichever channel can reach the person, so its key is the
    // taxonomy's (`booking.confirmed`): `NotificationTaxonomy` classifies by it, `EmailTemplateResolver`
    // builds `Email.<key>.Subject` from it, and the inbox labels by it. This dictionary, written for the bot's
    // own replies, keys everything `telegram.*`. The booking confirmation was requested as `booking.confirmed`
    // and looked up here verbatim, so it resolved to null, was marked DeliveryFailed, retried three times and
    // died — a client booked a class and was told nothing, on every tenant.
    //
    // So a bare key also finds this channel's template. Deliberately one narrow step and not a general
    // fuzzy match: exactly one prefix, this channel's own name, tried only after the exact key misses. An
    // unknown key still returns null, which is what makes the sender's "no template registered" a real
    // signal rather than a shape nothing can produce.
    //
    // The reverse spelling stays valid because it is already in the data: `telegram.waitlist.promoted` is
    // registered in `NotificationTaxonomy` under that prefixed name (its own comment says renaming it is
    // delivery-affecting and out of scope), and `WaitlistPromotedNotificationHandler` requests it that way.
    // Both spellings therefore reach a template, and neither handler had to change to make the other work.
    public string? Resolve(string templateKey, string locale, IReadOnlyDictionary<string, string>? parameters = null)
    {
        var resolvedKey = Templates.ContainsKey(templateKey) ? templateKey : ChannelPrefixed(templateKey);
        if (!Templates.TryGetValue(resolvedKey, out var byLocale))
            return null;

        var text = ResolveLocaleText(byLocale, locale);
        if (text is null)
            return null;

        return ApplyParameters(resolvedKey, text, locale, parameters);
    }

    private static string? ResolveLocaleText(Dictionary<string, string> byLocale, string locale)
    {
        if (byLocale.TryGetValue(locale, out var exact))
            return exact;

        var lang = locale.Split('-')[0];
        if (byLocale.TryGetValue(lang, out var byLang))
            return byLang;

        return byLocale.TryGetValue("en", out var fallback) ? fallback : null;
    }

    private string ApplyParameters(string templateKey, string staticText, string locale, IReadOnlyDictionary<string, string>? parameters)
    {
        if (!RequiredParameters.TryGetValue(templateKey, out var required))
            return staticText;

        var missing = required.Where(key => parameters is null || !parameters.ContainsKey(key)).ToArray();
        if (missing.Length > 0)
        {
            _logger.LogWarning(
                "Telegram template {TemplateKey} requires parameters [{Required}] but is missing [{Missing}]; " +
                "sending the static text instead.",
                templateKey, string.Join(",", required), string.Join(",", missing));
            return staticText;
        }

        var text = ResolveLocaleText(ParameterizedTemplates[templateKey], locale) ?? staticText;
        foreach (var key in required)
            text = text.Replace("{" + key + "}", parameters![key], StringComparison.Ordinal);

        return text;
    }

    private static string ChannelPrefixed(string templateKey) =>
        templateKey.StartsWith(ChannelPrefix, StringComparison.Ordinal) ? templateKey : ChannelPrefix + templateKey;

    private const string ChannelPrefix = "telegram.";
}
