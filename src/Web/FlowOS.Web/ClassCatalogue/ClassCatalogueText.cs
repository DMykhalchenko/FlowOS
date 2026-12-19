// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>
/// The words of a catalogue page, built from its data and nothing else (visibility baseline §4.5): <c>&lt;title&gt;</c>, <c>&lt;h1&gt;</c> and the opening
/// sentence — which is also the meta description, so the page and the snippet say the same thing. A clause whose number is zero or unknown is dropped, never
/// filled with an adjective, and the count nouns go through the Ukrainian plural of the resource (One / Few / Many). Prices and times are set with a
/// no-break space. There is no free-text introduction to write or keep fresh.
/// </summary>
internal sealed class ClassCatalogueText(IStringLocalizer<PublicResource> l, CultureInfo culture, ICityReference cities, ICatalogueReader catalogue)
{
    // The place and discipline names are stored in Ukrainian with a written locative; any other page culture reads the English names (#12647) and
    // gets its preposition from the resource, so an English sentence never carries a Ukrainian word.
    private bool Ukrainian => culture.TwoLetterISOLanguageName == "uk";

    // D52-C16b — a queue of up to three is counted, a longer one is only named.
    private const int CountedQueue = 3;

    private const char NoBreakSpace = ' ';

    /// <summary>The h1: «Йога у Києві», «Онлайн-йога», «Заняття у Києві», «Заняття».</summary>
    public string Heading(ClassCatalogueTarget target) => (target.City, target.Group) switch
    {
        (null, _) => l["Catalogue.H1.Root"].Value,
        (ICityReference.OnlineSlug, { } group) => string.Format(culture, l["Catalogue.H1.Online"].Value, GroupName(group).ToLower(culture)),
        ({ } city, null) => string.Format(culture, l["Catalogue.H1.City"].Value, Locative(city)),
        ({ } city, { } group) => string.Format(culture, l["Catalogue.H1.Group"].Value, GroupName(group), PlaceLocative(target)),
    };

    /// <summary>«Йога у Києві: 23 заняття на два тижні — FlowOS».</summary>
    public string Title(ClassCatalogueTarget target, int classes) =>
        classes <= 0
            ? Heading(target) + l["Catalogue.TitleSuffix"].Value
            : string.Format(culture, l["Catalogue.Title"].Value, Heading(target), Count("Catalogue.Classes", classes));

    /// <summary>The opening sentence, and the meta description.</summary>
    public string Opening(ClassCataloguePageContent page, DateTimeOffset todayStartLocal, Func<DateTimeOffset, DateTimeOffset> toLocal)
    {
        var target = page.Target;
        var classes = page.Rows.Count;
        var online = target.City == ICityReference.OnlineSlug;

        var lead = new List<string> { Count(online ? "Catalogue.OnlineClasses" : "Catalogue.Classes", classes) };
        if (target.Group is { } group)
            lead.Add(ClassesOf(group));
        if (target.City is not null && !online)
            lead.Add(PlaceLocative(target));
        lead.Add(l["Catalogue.Window"].Value);

        var facts = new List<string>();
        if (page.Teachers > 0)
            facts.Add(Count("Catalogue.Teachers", page.Teachers));
        if (page.Spaces > 0 && !online)
            facts.Add(Count("Catalogue.Spaces", page.Spaces));
        if (page.MinPriceKopecks is > 0)
            facts.Add(string.Format(culture, l["Catalogue.FromPrice"].Value, ClassMoneyText.Sum(page.MinPriceKopecks.Value, culture)));

        var sentence = string.Join(' ', lead) + (facts.Count == 0 ? "." : ": " + string.Join(", ", facts) + ".");
        if (page.Rows.Count > 0 && Nearest(page.Rows[0], todayStartLocal, toLocal) is { } nearest)
            sentence += " " + nearest;

        return sentence;
    }

    /// <summary>The opening of <c>/classes</c>: «68 занять на найближчі 14 днів: у Києві й онлайн.» — the cities that have a page, then online when it has one.</summary>
    public string RootOpening(int classes, IReadOnlyList<string> citySlugs, bool hasOnline)
    {
        var places = citySlugs.Select(Locative).ToList();
        var where = hasOnline
            ? (places.Count == 0 ? l["Catalogue.Online"].Value : string.Join(", ", places) + " " + l["Catalogue.AndOnline"].Value)
            : string.Join(", ", places);

        return $"{Count("Catalogue.Classes", classes)} {l["Catalogue.Window"].Value}" + (where.Length == 0 ? "." : $": {where}.");
    }

    /// <summary>The snippet of <c>/classes</c> (#12646): the counted opening alone is 40 characters, too short to be a search snippet, so the sentence that says what the page is follows it.</summary>
    public string RootDescription(string opening) => $"{opening} {l["Catalogue.RootDescriptionTail"].Value}";

    /// <summary>What a class says about its seats; null when it declares no capacity. #7673 (D52-X10 Q3): a confidential class is listed with one bit, never a number of seats or of people waiting.</summary>
    public string? Seats(ClassCatalogueRow row) => row.FreeSeats switch
    {
        null => null,
        { } seats when row.Confidential => l[seats > 0 ? "Public.SeatsBitOpen" : "Public.SeatsBitFull"].Value,
        > 0 and { } seats => Count("Catalogue.Seats", seats),
        _ when row.QueueLength > CountedQueue => l["Catalogue.QueueLong"].Value,
        _ when row.QueueLength > 0 => string.Format(culture, l["Catalogue.Queue"].Value, row.QueueLength),
        _ => l["Catalogue.Full"].Value,
    };

    public string Count(string key, int count) =>
        string.Format(culture, l[ClassMoneyText.Plural(count, key)].Value, count);

    public string GroupName(string group) =>
        Find(group) is { } g
            ? (Ukrainian || string.IsNullOrWhiteSpace(g.NameEn) ? g.NameUk : g.NameEn)
            : group;

    public string Locative(string citySlug) =>
        cities.TryGetBySlug(citySlug, out var city)
            ? (Ukrainian ? city.LocativeUk : InPlace(city.NameEn ?? city.NameUk))
            : citySlug;

    private string InPlace(string name) => string.Format(culture, l["Catalogue.InPlace"].Value, name);

    /// <summary>Where a page is, in the locative: the district's («на Подолі», written in the city list, not derived) for a district page (#10317), else the city's.</summary>
    public string PlaceLocative(ClassCatalogueTarget target) =>
        target.City is { } c && District(c, target.District) is { } d ? (Ukrainian ? d.LocativeUk : InPlace(d.NameEn ?? d.NameUk)) : target.City is { } city ? Locative(city) : string.Empty;

    /// <summary>The district's name as people search it («Поділ»); the slug when the city list no longer has it.</summary>
    public string DistrictName(string citySlug, string districtSlug) => District(citySlug, districtSlug) is { } d ? (Ukrainian ? d.NameUk : d.NameEn ?? d.NameUk) : districtSlug;

    /// <summary>The last crumb of a district page: «Поділ (Подол)» — the district with its other name once, in brackets (DEC-412 item 6; never in the h1 or the title), from the one table of place names.</summary>
    public string DistrictCrumb(string citySlug, string districtSlug) =>
        Ukrainian ? District(citySlug, districtSlug)?.WithRussianInParentheses() ?? districtSlug : DistrictName(citySlug, districtSlug);

    private District? District(string citySlug, string? districtSlug) =>
        districtSlug is not null && cities.TryGetBySlug(citySlug, out var city) && city.TryGetDistrict(districtSlug, out var district) ? district : null;

    private ClassCatalogueGroup? Find(string key) =>
        ClassCatalogueGroups.All(catalogue).FirstOrDefault(g => g.Key == key) ?? ClassCatalogueGroups.Direction(catalogue, key);

    /// <summary>«з йоги», «з руху й тіла» — the form the data gives the group or the direction.</summary>
    public string ClassesOfUk(string key) => Find(key)?.ClassesOfUk ?? string.Empty;

    private string ClassesOf(string group) =>
        Ukrainian
            ? ClassesOfUk(group)
            : string.Format(culture, l["Catalogue.ClassesOf"].Value, GroupName(group).ToLower(culture));

    /// <summary>«Найближче — сьогодні, 19:00, Простір Дихання.» of one row, for the page that has nothing under its filters.</summary>
    public string? NearestLine(ClassCatalogueRow first, DateTimeOffset todayStartLocal, Func<DateTimeOffset, DateTimeOffset> toLocal) => Nearest(first, todayStartLocal, toLocal);

    // «Найближче — сьогодні, 19:00, Простір Дихання.» — the day in words, the time and the place, spaced so a line never splits «19:00» from its day.
    private string? Nearest(ClassCatalogueRow first, DateTimeOffset todayStartLocal, Func<DateTimeOffset, DateTimeOffset> toLocal)
    {
        var start = toLocal(first.StartUtc);
        var day = start.Date == todayStartLocal.Date ? l["Catalogue.Today"].Value
            : start.Date == todayStartLocal.Date.AddDays(1) ? l["Catalogue.Tomorrow"].Value
            : culture.DateTimeFormat.GetDayName(start.DayOfWeek);

        var when = $"{day.ToLower(culture)}, {start.ToString("HH:mm", CultureInfo.InvariantCulture)}".Replace(' ', NoBreakSpace);
        var parts = string.IsNullOrWhiteSpace(first.SpaceName) ? when : $"{when}, {first.SpaceName}";
        return string.Format(culture, l["Catalogue.Nearest"].Value, parts);
    }
}
