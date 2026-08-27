// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Infrastructure;

// #4528 — sibling to TelegramMessageTemplateResolver (see ITelegramAnnouncementTemplateResolver for why
// it is not a reuse). Keyed by the closed TelegramAnnouncementTemplateKey enum, so there is no string key
// to typo and no path by which a person-notification key could resolve here or vice versa.
internal sealed class TelegramAnnouncementTemplateResolver : ITelegramAnnouncementTemplateResolver
{
    private static readonly Dictionary<TelegramAnnouncementTemplateKey, Dictionary<string, string>> Templates = new()
    {
        [TelegramAnnouncementTemplateKey.ClassScheduled] = new()
        {
            ["en"] = "📅 New class scheduled: {ClassName} on {When}.",
            ["uk"] = "📅 Заплановано нове заняття: {ClassName}, {When}.",
            ["uk-UA"] = "📅 Заплановано нове заняття: {ClassName}, {When}.",
        },
        [TelegramAnnouncementTemplateKey.ClassChanged] = new()
        {
            ["en"] = "✏️ Class changed: {ClassName} is now {When}.",
            ["uk"] = "✏️ Заняття змінено: {ClassName} тепер {When}.",
            ["uk-UA"] = "✏️ Заняття змінено: {ClassName} тепер {When}.",
        },
        [TelegramAnnouncementTemplateKey.ClassCancelled] = new()
        {
            ["en"] = "❌ Class cancelled: {ClassName} on {When}.",
            ["uk"] = "❌ Заняття скасовано: {ClassName}, {When}.",
            ["uk-UA"] = "❌ Заняття скасовано: {ClassName}, {When}.",
        },
        [TelegramAnnouncementTemplateKey.OpenPlaceAvailable] = new()
        {
            ["en"] = "🟢 A place opened up: {ClassName} on {When}.",
            ["uk"] = "🟢 Звільнилось місце: {ClassName}, {When}.",
            ["uk-UA"] = "🟢 Звільнилось місце: {ClassName}, {When}.",
        },
        [TelegramAnnouncementTemplateKey.SeriesScheduled] = new()
        {
            ["en"] = "📅 New series scheduled: {ClassName}, {Count} classes starting {When}.",
            ["uk"] = "📅 Заплановано серію занять: {ClassName}, {Count} занять, перше {When}.",
            ["uk-UA"] = "📅 Заплановано серію занять: {ClassName}, {Count} занять, перше {When}.",
        },
    };

    public string Resolve(
        TelegramAnnouncementTemplateKey templateKey,
        string locale,
        IReadOnlyDictionary<string, string>? parameters = null)
    {
        var text = ResolveLocaleText(Templates[templateKey], locale);

        if (parameters is not null)
            foreach (var (key, value) in parameters)
                text = text.Replace("{" + key + "}", value, StringComparison.Ordinal);

        return text;
    }

    private static string ResolveLocaleText(Dictionary<string, string> byLocale, string locale)
    {
        if (byLocale.TryGetValue(locale, out var exact))
            return exact;

        var lang = locale.Split('-')[0];
        if (byLocale.TryGetValue(lang, out var byLang))
            return byLang;

        return byLocale["en"];
    }
}
