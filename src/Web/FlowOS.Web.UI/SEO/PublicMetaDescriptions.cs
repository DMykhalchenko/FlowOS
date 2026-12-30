// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Catalogue;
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
    /// <summary>
    /// The sentence under the h1 of /s/{slug} (D52-V1, #10025): «{street}, {city}. {N занять} цього тижня, від {min} ₴. Перше заняття — {trial} ₴.» — the page does not repeat its
    /// own name, and the meta description is this same text behind «{Name} — » (<see cref="StudioHome"/>), so the two never drift. A clause with no data is dropped; null when none has any.
    /// When only the city would be left it repeats the eyebrow above the name, so what the space teaches stands there instead (board SpacePublicRent), or nothing (#13794).
    /// </summary>
    internal static string? StudioFacts(
        IStringLocalizer<PublicResource> l, CultureInfo culture, string? street, string? city,
        int classesThisWeek, long? minPriceKopecks, TrialClassPolicyResult? trial, IEnumerable<string>? disciplines = null)
    {
        var sentences = StudioSentences(l, culture, street, city, classesThisWeek, minPriceKopecks, trial);
        if (string.IsNullOrWhiteSpace(street) && sentences is [{ IsAddress: true }])
        {
            var taught = Declared(disciplines ?? [], 3);
            return taught.Length == 0 ? null : string.Join(" · ", taught);
        }

        return sentences.Count == 0 ? null : string.Join(' ', sentences.Select(x => x.Text));
    }

    /// <summary>/s/{slug}: «{Name} — {street}, {city}. {N занять} цього тижня, від {min} ₴. Перше заняття — {trial} ₴.»</summary>
    internal static string StudioHome(
        IStringLocalizer<PublicResource> l, CultureInfo culture, string name, string? street, string? city,
        int classesThisWeek, long? minPriceKopecks, TrialClassPolicyResult? trial, IEnumerable<string>? disciplines = null)
    {
        var sentences = StudioSentences(l, culture, street, city, classesThisWeek, minPriceKopecks, trial);
        // #12749 — what the space declares it teaches follows the address; with no address it leads, under the name. In the sentence
        // under the h1 (StudioFacts) they stand only when nothing but the city would (#13794).
        if (Top(disciplines ?? [], 3) is { } what)
        {
            var afterAddress = sentences.Count > 0 && sentences[0].IsAddress;
            sentences.Insert(afterAddress ? 1 : 0, (what + ".", !afterAddress));
        }
        if (sentences.Count == 0)
            return name + l["StudioHome.MetaDescriptionSuffix"].Value;

        return string.Join(' ', sentences.Select(x => x.IsAddress ? $"{name} — {x.Text}" : x.Text));
    }

    private static List<(string Text, bool IsAddress)> StudioSentences(
        IStringLocalizer<PublicResource> l, CultureInfo culture, string? street, string? city,
        int classesThisWeek, long? minPriceKopecks, TrialClassPolicyResult? trial)
    {
        var sentences = new List<(string, bool)>();
        if (Join(street, city) is { } address)
            sentences.Add((address + ".", true));

        if (classesThisWeek > 0)
        {
            var count = string.Format(culture, l[ClassMoneyText.Plural(classesThisWeek, "Meta.WeekClasses")].Value, classesThisWeek);
            sentences.Add((FromPrice(l, culture, count, minPriceKopecks) + ".", false));
        }

        if (TrialSentence(l, culture, trial) is { } trialSentence)
            sentences.Add((trialSentence, false));

        return sentences;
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

    /// <summary>
    /// The sentence under the h1 of /p/{slug} (D52-V1, #10025): «{disciplines}, {city}. Найближче заняття: {day}, {time}, {space}, {price} ₴.»; the meta description is this same text behind
    /// «{Name} — » (<see cref="Practitioner"/>). With no nearest class it ends at the city; null when nothing is known. The day and the time are written by the caller (the page says «сьогодні»,
    /// a description that a crawler keeps says the date), and every space inside them is a no-break one so a line never splits «19:00» from its day.
    /// </summary>
    internal static string? PractitionerFacts(
        IStringLocalizer<PublicResource> l, CultureInfo culture, IEnumerable<string> disciplines, string? city,
        string? nextWhen, string? nextSpace, long? nextPriceKopecks)
    {
        var sentences = PractitionerSentences(l, culture, disciplines, city, nextWhen, nextSpace, nextPriceKopecks);
        return sentences.Count == 0 ? null : string.Join(' ', sentences.Select(x => x.Text));
    }

    /// <summary>/p/{slug}: «{Name} — {disciplines}, {city}. Найближче заняття: {day}, {time}, {space}, {price} ₴.»</summary>
    internal static string Practitioner(
        IStringLocalizer<PublicResource> l, CultureInfo culture, string name, IEnumerable<string> disciplines, string? city,
        string? nextWhen, string? nextSpace, long? nextPriceKopecks)
    {
        var sentences = PractitionerSentences(l, culture, disciplines, city, nextWhen, nextSpace, nextPriceKopecks);
        if (sentences.Count == 0)
            return name + l["PractitionerPublic.MetaDescriptionSuffix"].Value;

        return string.Join(' ', sentences.Select(x => x.IsAbout ? $"{name} — {x.Text}" : x.Text));
    }

    private static List<(string Text, bool IsAbout)> PractitionerSentences(
        IStringLocalizer<PublicResource> l, CultureInfo culture, IEnumerable<string> disciplines, string? city,
        string? nextWhen, string? nextSpace, long? nextPriceKopecks)
    {
        var sentences = new List<(string, bool)>();
        if (Join(string.Join(", ", disciplines.Where(d => !string.IsNullOrWhiteSpace(d))), city) is { } about)
            sentences.Add((about + ".", true));

        if (nextWhen is not null)
        {
            var parts = new List<string> { nextWhen.Replace(' ', NoBreakSpace) };
            if (!string.IsNullOrWhiteSpace(nextSpace))
                parts.Add(nextSpace);
            if (nextPriceKopecks is > 0)
                parts.Add(Price(culture, nextPriceKopecks.Value));
            sentences.Add((string.Format(culture, l["Meta.NextClass"].Value, string.Join(", ", parts)) + ".", false));
        }

        return sentences;
    }

    /// <summary>«Поділ, Київ» — the city with the space's district before it (#10213); the city alone when there is no district, null when there is neither. The district is a neighbourhood people search by.</summary>
    internal static string? CityWithDistrict(string? city, District? district) =>
        Join(district?.NameUk, city);

    /// <summary>The title of /s/{slug}: «{Name} — простір на Подолі» with a district, the plain «{Name} — простір» without.</summary>
    internal static string StudioTitle(IStringLocalizer<PublicResource> l, string name, District? district) =>
        district is null
            ? name + l["StudioHome.PageTitleSuffix"].Value
            : name + string.Format(CultureInfo.InvariantCulture, l["StudioHome.PageTitleSuffixDistrict"].Value, district.LocativeUk);

    /// <summary>The product name every title of this family ends with, after the em dash (page-canon §1).</summary>
    private const string ProductSuffix = " — FlowOS";

    private const string TitleSeparator = " · ";

    /// <summary>
    /// The title of /s/{slug} (#10315, #12749): «{Name} · {up to three disciplines} · {district}, {city} — FlowOS». A part with no data is dropped; with neither disciplines nor a
    /// place the title is the earlier «{Name} — простір[ на Подолі]», so it is never emptier than it was.
    /// </summary>
    internal static string StudioTitle(IStringLocalizer<PublicResource> l, string name, District? district, string? city, IEnumerable<string> disciplines)
    {
        var what = Top(disciplines, 3);
        var where = Join(district?.NameUk, city);
        return what is null && where is null
            ? StudioTitle(l, name, district)
            : Titled(name, what, where);
    }

    /// <summary>The title of /s/{slug}/classes (#10315): «Розклад занять: {Name} · {district}, {city} — FlowOS»; without a place, «Розклад занять: {Name} — FlowOS».</summary>
    internal static string StudioClassesTitle(IStringLocalizer<PublicResource> l, string name, District? district, string? city) =>
        l["Title.Schedule"].Value + ": " + Titled(name, Join(district?.NameUk, city));

    /// <summary>The title of /p/{slug} (#10315): «{Name} · викладач · {up to two disciplines} · {city} — FlowOS»; with neither disciplines nor a city, «{Name} — FlowOS».</summary>
    internal static string PractitionerTitle(IStringLocalizer<PublicResource> l, string name, IEnumerable<string> disciplines, string? city)
    {
        var what = Top(disciplines, 2);
        return what is null && string.IsNullOrWhiteSpace(city)
            ? name + ProductSuffix
            : Titled(name, l["Title.Teacher"].Value, what, city);
    }

    private static string Titled(params string?[] parts) =>
        string.Join(TitleSeparator, parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim())) + ProductSuffix;

    private static string? Top(IEnumerable<string> disciplines, int count) =>
        Join(Declared(disciplines, count));

    private static string[] Declared(IEnumerable<string> disciplines, int count) =>
        [.. disciplines.Where(d => !string.IsNullOrWhiteSpace(d)).Distinct(StringComparer.OrdinalIgnoreCase).Take(count)];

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

    private static string Price(CultureInfo culture, long kopecks) => ClassMoneyText.Sum(kopecks, culture) + NoBreakSpace + "₴";

    private const char NoBreakSpace = '\u00A0';

    private static string? Join(params string?[] parts)
    {
        var present = parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()).ToArray();
        return present.Length == 0 ? null : string.Join(", ", present);
    }
}
