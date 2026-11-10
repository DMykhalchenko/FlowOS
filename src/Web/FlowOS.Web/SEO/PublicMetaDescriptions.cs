// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.SEO;

/// <summary>
/// The meta descriptions of the public pages, built from the page's own data (visibility baseline §6.3, #9979).
/// A clause with no data is DROPPED — never filled with an adjective — and a page with nothing to say about
/// itself falls back to the line it had before, so a description is never emptier than it was.
/// The «groups» and «city in the locative» of the baseline's template are not here on purpose: no public page
/// carries a studio's disciplines on its read model, and a Ukrainian locative cannot be derived from a city name.
/// </summary>
internal static class PublicMetaDescriptions
{
    /// <summary>/s/{slug}: «{Name} — {street}, {city}. {N занять} цього тижня, від {min} ₴. Перше заняття — {trial} ₴.»</summary>
    internal static string StudioHome(
        IStringLocalizer<PublicResource> l, CultureInfo culture, string name, string? street, string? city,
        int classesThisWeek, long? minPriceKopecks, TrialClassPolicyResult? trial)
    {
        var sentences = new List<string>();
        if (Join(street, city) is { } address)
            sentences.Add($"{name} — {address}.");

        if (classesThisWeek > 0)
        {
            var count = string.Format(culture, l[ClassMoneyText.Plural(classesThisWeek, "Meta.WeekClasses")].Value, classesThisWeek);
            sentences.Add(FromPrice(l, culture, count, minPriceKopecks) + ".");
        }

        if (TrialSentence(l, culture, trial) is { } trialSentence)
            sentences.Add(trialSentence);

        return sentences.Count == 0 ? name + l["StudioHome.MetaDescriptionSuffix"].Value : string.Join(' ', sentences);
    }

    /// <summary>/s/{slug}/classes: «Розклад {Name}: {N занять} на 14 днів. {street}, {city}. Запис онлайн.»</summary>
    internal static string StudioClasses(
        IStringLocalizer<PublicResource> l, CultureInfo culture, string name, string? street, string? city, int classesInTwoWeeks)
    {
        if (classesInTwoWeeks <= 0)
            return name + l["StudioClasses.MetaDescriptionSuffix"].Value;

        var count = string.Format(culture, l[ClassMoneyText.Plural(classesInTwoWeeks, "Meta.TwoWeekClasses")].Value, classesInTwoWeeks);
        var sentences = new List<string> { string.Format(culture, l["Meta.Schedule"].Value, name, count) };
        if (Join(street, city) is { } address)
            sentences.Add(address + ".");

        sentences.Add(l["Meta.BookOnline"].Value);
        return string.Join(' ', sentences);
    }

    /// <summary>/p/{slug}: «{Name} — {disciplines}, {city}. Найближче заняття: {day}, {time}, {space}, {price} ₴.»</summary>
    internal static string Practitioner(
        IStringLocalizer<PublicResource> l, CultureInfo culture, string name, IEnumerable<string> disciplines, string? city,
        string? nextWhen, string? nextSpace, long? nextPriceKopecks)
    {
        var sentences = new List<string>();
        var about = Join(string.Join(", ", disciplines.Where(d => !string.IsNullOrWhiteSpace(d))), city);
        if (about is not null)
            sentences.Add($"{name} — {about}.");

        if (nextWhen is not null)
        {
            var parts = new List<string> { nextWhen };
            if (!string.IsNullOrWhiteSpace(nextSpace))
                parts.Add(nextSpace);
            if (nextPriceKopecks is > 0)
                parts.Add(Price(culture, nextPriceKopecks.Value));
            sentences.Add(string.Format(culture, l["Meta.NextClass"].Value, string.Join(", ", parts)) + ".");
        }

        return sentences.Count == 0 ? name + l["PractitionerPublic.MetaDescriptionSuffix"].Value : string.Join(' ', sentences);
    }

    /// <summary>The page title of a content page: «{Page title} — {Space}, {city}»; a part with no data is dropped.</summary>
    internal static string ContentTitle(string pageTitle, string? space, string? city)
    {
        var place = Join(space, city);
        return place is null ? pageTitle : $"{pageTitle} — {place}";
    }

    private static string FromPrice(IStringLocalizer<PublicResource> l, CultureInfo culture, string count, long? minPriceKopecks) =>
        minPriceKopecks is > 0
            ? string.Format(culture, l["Meta.FromPrice"].Value, count, ClassMoneyText.Sum(minPriceKopecks.Value, culture))
            : count;

    private static string? TrialSentence(IStringLocalizer<PublicResource> l, CultureInfo culture, TrialClassPolicyResult? trial) => trial switch
    {
        { Enabled: false } or null => null,
        { DiscountedPriceKopecks: > 0 } t => string.Format(culture, l["Meta.TrialPrice"].Value, ClassMoneyText.Sum(t.DiscountedPriceKopecks.Value, culture)),
        _ => l["Meta.TrialFree"].Value,
    };

    private static string Price(CultureInfo culture, long kopecks) => ClassMoneyText.Sum(kopecks, culture) + " ₴";

    private static string? Join(params string?[] parts)
    {
        var present = parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()).ToArray();
        return present.Length == 0 ? null : string.Join(", ", present);
    }
}
