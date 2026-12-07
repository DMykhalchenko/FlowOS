// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Leasing;

// The words of one «Шукають зал» row (board HallsSeek): «вт, чт 19:00» and «1,5 год · інь-йога · до 12 · до 400 ₴/год · укриття».
internal static class SpaceHallSeekText
{
    private static readonly HallSeekDays[] WeekDays =
    [
        HallSeekDays.Monday, HallSeekDays.Tuesday, HallSeekDays.Wednesday, HallSeekDays.Thursday,
        HallSeekDays.Friday, HallSeekDays.Saturday, HallSeekDays.Sunday,
    ];

    public static string When(SpaceHallSeekRow row, IStringLocalizer localizer) => When(row.When, localizer);

    public static string When(HallSeekWhen when, IStringLocalizer localizer)
    {
        var days = Days(when, localizer);
        return when.Time is { } time ? $"{days} {time.ToString("HH:mm", CultureInfo.InvariantCulture)}" : days;
    }

    // «вт, чт».
    public static string Days(SpaceHallSeekRow row, IStringLocalizer localizer) => Days(row.When, localizer);

    public static string Days(HallSeekWhen when, IStringLocalizer localizer)
        => string.Join(", ", WeekDays.Where(d => when.Days.HasFlag(d)).Select(d => localizer[$"HallSeek.Day.{d}"].Value));

    // «1,5 год».
    public static string Hours(SpaceHallSeekRow row, IStringLocalizer localizer, CultureInfo culture) => Hours(row.Duration, localizer, culture);

    public static string Hours(HallSeekDuration duration, IStringLocalizer localizer, CultureInfo culture)
    {
        var minutes = (int)duration;
        return string.Format(culture, localizer["HallSeek.Hours"].Value, minutes % 60 == 0 ? minutes / 60 : (minutes / 60.0).ToString("0.#", culture));
    }

    public static string Meta(SpaceHallSeekRow row, IStringLocalizer localizer, ICatalogueReader catalogue, CultureInfo culture)
        => Meta(row.Duration, row.Discipline, row.People, row.MaxHourPriceKopecks, row.Needs, localizer, catalogue, culture);

    public static string Meta(
        HallSeekDuration duration, string? discipline, int people, long? maxHourPriceKopecks, IReadOnlyList<string> needs,
        IStringLocalizer localizer, ICatalogueReader catalogue, CultureInfo culture)
    {
        var parts = new List<string> { Hours(duration, localizer, culture) };

        if (discipline is { } key && catalogue.TryGet(CatalogueKind.Discipline, key, out var entry))
            parts.Add(culture.TwoLetterISOLanguageName == "uk" ? entry.NameUk : entry.NameEn);

        parts.Add(People(people, localizer, culture));
        if (Price(maxHourPriceKopecks, localizer, culture) is { } price)
            parts.Add(price);

        parts.AddRange(Needs(needs, localizer));
        return string.Join(" · ", parts);
    }

    // «до 12 людей», «до 400 ₴/год» (null without a ceiling) and what matters — the host's line puts the people first, the public card the price.
    public static string People(int people, IStringLocalizer localizer, CultureInfo culture) => string.Format(culture, localizer["HallSeek.Host.People"].Value, people);

    public static string? Price(long? maxHourPriceKopecks, IStringLocalizer localizer, CultureInfo culture)
        => maxHourPriceKopecks is { } ceiling
            ? string.Format(culture, localizer["HallSeek.Host.Price"].Value, FoundHallText.HourPrice(ceiling, localizer["FindHall.PerHour"].Value, culture))
            : null;

    public static IEnumerable<string> Needs(IReadOnlyList<string> needs, IStringLocalizer localizer) => needs.Select(need => localizer[$"HallSeek.Need.{need}"].Value);

    public static string Initial(string name) => name.Length == 0 ? string.Empty : char.ToUpper(name[0], CultureInfo.CurrentCulture).ToString();
}
