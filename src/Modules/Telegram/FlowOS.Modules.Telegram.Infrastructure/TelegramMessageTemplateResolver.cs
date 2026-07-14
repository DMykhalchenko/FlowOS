using FlowOS.Modules.Telegram.Application;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal sealed class TelegramMessageTemplateResolver : ITelegramMessageTemplateResolver
{
    private static readonly Dictionary<string, Dictionary<string, string>> Templates = new()
    {
        [TelegramTemplateKeys.StartOnboardingPrompt] = new()
        {
            ["en"] = "Welcome! Your account has been created. Use /help to see available commands.",
            ["uk"] = "Ласкаво просимо! Ваш обліковий запис створено. Використовуйте /help, щоб переглянути доступні команди.",
            ["uk-UA"] = "Ласкаво просимо! Ваш обліковий запис створено. Використовуйте /help, щоб переглянути доступні команди.",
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
            ["uk"] = "Доступ до вашого облікового запису скасовано. Зверніться до студії для допомоги.",
            ["uk-UA"] = "Доступ до вашого облікового запису скасовано. Зверніться до студії для допомоги.",
        },
        // #2570 — the link worked. Say so plainly: from now on this account actually receives things,
        // which until now no account ever did.
        [TelegramTemplateKeys.StartLinked] = new()
        {
            ["en"] = "Connected. You'll now get your booking and waitlist updates here.",
            ["uk"] = "Підключено. Тепер ви отримуватимете тут сповіщення про бронювання та чергу очікування.",
            ["uk-UA"] = "Підключено. Тепер ви отримуватимете тут сповіщення про бронювання та чергу очікування.",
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
            ["uk"] = "Ваше бронювання підтверджено!",
            ["uk-UA"] = "Ваше бронювання підтверджено!",
        },
        // The seat is NOT held for them (owner ruling 2026-07-12): whoever books first takes it. The
        // wording says so plainly rather than promising a reservation the domain does not make.
        [TelegramTemplateKeys.WaitlistPromoted] = new()
        {
            ["en"] = "A place has opened up and you are next in the queue — book it before someone else does.",
            ["uk"] = "Місце звільнилось, і ви наступні в черзі — забронюйте його, поки не зайняв хтось інший.",
            ["uk-UA"] = "Місце звільнилось, і ви наступні в черзі — забронюйте його, поки не зайняв хтось інший.",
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
            ["uk"] = "Ваше бронювання скасовано.",
            ["uk-UA"] = "Ваше бронювання скасовано.",
        },
        [TelegramTemplateKeys.BookingCancellationClosed] = new()
        {
            ["en"] = "The cancellation window for this session has closed.",
            ["uk"] = "Вікно скасування для цього заняття закрито.",
            ["uk-UA"] = "Вікно скасування для цього заняття закрито.",
        },
        [TelegramTemplateKeys.BookingUpcomingList] = new()
        {
            ["en"] = "Your upcoming bookings:",
            ["uk"] = "Ваші майбутні бронювання:",
            ["uk-UA"] = "Ваші майбутні бронювання:",
        },
        [TelegramTemplateKeys.BookingNoUpcoming] = new()
        {
            ["en"] = "You have no upcoming bookings.",
            ["uk"] = "У вас немає майбутніх бронювань.",
            ["uk-UA"] = "У вас немає майбутніх бронювань.",
        },
        [TelegramTemplateKeys.ErrorBindingRequired] = new()
        {
            ["en"] = "Please register first by sending /start.",
            ["uk"] = "Будь ласка, спочатку зареєструйтесь, надіславши /start.",
            ["uk-UA"] = "Будь ласка, спочатку зареєструйтесь, надіславши /start.",
        },
        [TelegramTemplateKeys.ErrorAccountNotLinked] = new()
        {
            ["en"] = "Your Telegram account is not linked to a studio account. Please contact your studio.",
            ["uk"] = "Ваш Telegram не прив'язаний до акаунта студії. Зверніться до студії.",
            ["uk-UA"] = "Ваш Telegram не прив'язаний до акаунта студії. Зверніться до студії.",
        },
    };

    public string? Resolve(string templateKey, string locale)
    {
        if (!Templates.TryGetValue(templateKey, out var byLocale))
            return null;

        if (byLocale.TryGetValue(locale, out var exact))
            return exact;

        var lang = locale.Split('-')[0];
        if (byLocale.TryGetValue(lang, out var byLang))
            return byLang;

        return byLocale.TryGetValue("en", out var fallback) ? fallback : null;
    }
}
