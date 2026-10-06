// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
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
            ["en"] = "📅 New series scheduled: {ClassName}, {CountPhrase} starting {When}.",
            ["uk"] = "📅 Заплановано серію занять: {ClassName}, {CountPhrase}, перше {When}.",
            ["uk-UA"] = "📅 Заплановано серію занять: {ClassName}, {CountPhrase}, перше {When}.",
        },
    };

    // #6978 / DEC-163 rule 4 — an announcement about an ONLINE class says so, and nothing else about the room:
    // the link never travels into a Telegram group. Carried as an `Online` parameter (the caller knows the
    // slot's format, this module does not reference Scheduling) and appended to the time, so every template
    // above stays one sentence and an in-person announcement is untouched.
    internal const string OnlineParameter = "Online";

    private static readonly Dictionary<string, string> OnlineWord = new()
    {
        ["en"] = "online",
        ["uk"] = "онлайн",
        ["uk-UA"] = "онлайн",
    };

    public string Resolve(
        TelegramAnnouncementTemplateKey templateKey,
        string locale,
        IReadOnlyDictionary<string, string>? parameters = null)
    {
        var text = ResolveLocaleText(Templates[templateKey], locale);

        if (parameters is not null && parameters.ContainsKey(OnlineParameter))
            text = text.Replace("{When}", "{When} · " + ResolveLocaleText(OnlineWord, locale), StringComparison.Ordinal);

        if (parameters is not null)
            foreach (var (key, value) in parameters)
            {
                if (key == "Count" && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
                {
                    text = text.Replace("{CountPhrase}", BuildCountPhrase(locale, count), StringComparison.Ordinal);
                    continue;
                }

                text = text.Replace("{" + key + "}", value, StringComparison.Ordinal);
            }

        return text;
    }

    // «1 заняття», «2 заняття», «5 занять» — the same Slavic 3-form rule FlowOS.Web.Profile's
    // ProfileMetaFormatter applies, kept as a local copy rather than a reference to the Web project
    // because this module cannot depend on the composition root (Architecture Rules → Layering).
    private static string BuildCountPhrase(string locale, int count)
    {
        var lang = locale.Split('-')[0];
        var n = count.ToString(CultureInfo.InvariantCulture);

        if (!lang.Equals("uk", StringComparison.OrdinalIgnoreCase))
            return count == 1 ? $"{n} class" : $"{n} classes";

        var mod10 = count % 10;
        var mod100 = count % 100;
        var noun = mod10 == 1 && mod100 != 11 ? "заняття"
            : mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14) ? "заняття"
            : "занять";
        return $"{n} {noun}";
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
