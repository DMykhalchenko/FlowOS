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
    };

    public string Resolve(string templateKey, string locale)
    {
        if (!Templates.TryGetValue(templateKey, out var byLocale))
            return templateKey;

        if (byLocale.TryGetValue(locale, out var exact))
            return exact;

        // Try language prefix (e.g., "uk-UA" → "uk")
        var lang = locale.Split('-')[0];
        if (byLocale.TryGetValue(lang, out var byLang))
            return byLang;

        return byLocale.TryGetValue("en", out var fallback) ? fallback : templateKey;
    }
}
