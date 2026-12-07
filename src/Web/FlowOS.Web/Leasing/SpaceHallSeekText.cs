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

    public static string When(SpaceHallSeekRow row, IStringLocalizer localizer)
    {
        var days = Days(row, localizer);
        return row.When.Time is { } time ? $"{days} {time.ToString("HH:mm", CultureInfo.InvariantCulture)}" : days;
    }

    // «вт, чт».
    public static string Days(SpaceHallSeekRow row, IStringLocalizer localizer)
        => string.Join(", ", WeekDays.Where(d => row.When.Days.HasFlag(d)).Select(d => localizer[$"HallSeek.Day.{d}"].Value));

    // «1,5 год».
    public static string Hours(SpaceHallSeekRow row, IStringLocalizer localizer, CultureInfo culture)
    {
        var minutes = (int)row.Duration;
        return string.Format(culture, localizer["HallSeek.Hours"].Value, minutes % 60 == 0 ? minutes / 60 : (minutes / 60.0).ToString("0.#", culture));
    }

    public static string Meta(SpaceHallSeekRow row, IStringLocalizer localizer, ICatalogueReader catalogue, CultureInfo culture)
    {
        var parts = new List<string> { Hours(row, localizer, culture) };

        if (row.Discipline is { } key && catalogue.TryGet(CatalogueKind.Discipline, key, out var discipline))
            parts.Add(culture.TwoLetterISOLanguageName == "uk" ? discipline.NameUk : discipline.NameEn);

        parts.Add(string.Format(culture, localizer["HallSeek.Host.People"].Value, row.People));
        if (row.MaxHourPriceKopecks is { } ceiling)
            parts.Add(string.Format(culture, localizer["HallSeek.Host.Price"].Value, FoundHallText.HourPrice(ceiling, localizer["FindHall.PerHour"].Value, culture)));

        parts.AddRange(row.Needs.Select(need => localizer[$"HallSeek.Need.{need}"].Value));
        return string.Join(" · ", parts);
    }

    public static string Initial(string name) => name.Length == 0 ? string.Empty : char.ToUpper(name[0], CultureInfo.CurrentCulture).ToString();
}
