// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Leasing;

// #13165 (D52-P13) — the month as a file: the same rows as the screen, one per hall, and the total last. The file is opened in a spreadsheet of the reader's own language, so the decimal mark follows
// the interface culture and the separator is the one that spreadsheet expects with it («;» beside a decimal comma).
public static class RentMonthCsv
{
    public static string FileName(RentMonthDto month) => string.Create(CultureInfo.InvariantCulture, $"rent-{month.Year:0000}-{month.Month:00}.csv");

    public static string Build(RentMonthDto month, IStringLocalizer<AdminResource> texts)
    {
        var culture = CultureInfo.CurrentCulture;
        var separator = culture.NumberFormat.NumberDecimalSeparator == "," ? ";" : ",";
        var csv = new StringBuilder();

        void Line(params string[] cells) => csv.AppendJoin(separator, cells.Select(c => Cell(c, separator))).Append("\r\n");
        string Number(decimal value) => value.ToString("0.##", culture);
        string Uah(long kopecks) => Number(kopecks / 100m);

        Line(
            texts["Rent.Month.Csv.Hall"], texts["Rent.Month.Csv.Hours"], texts["Rent.Month.Csv.Sum"], texts["Rent.Month.Csv.Received"], texts["Rent.Month.Csv.Due"],
            texts["Rent.Month.Csv.Classes"], texts["Rent.Month.Csv.People", AggregateDisclosure.MinimumGroupSize], texts["Rent.Month.Csv.Small", AggregateDisclosure.MinimumGroupSize]);

        foreach (var hall in month.Halls)
        {
            Line(
                Text(hall.Name.Length == 0 ? texts["Rent.Month.OtherHall"].Value : hall.Name), Number((decimal)hall.Rented.TotalHours), Uah(hall.SumKopecks), Uah(hall.ReceivedKopecks), Uah(hall.DueKopecks),
                Number(hall.Classes), Number(hall.People), Number(hall.SmallClasses));
        }

        Line(
            texts["Rent.Month.Csv.Total"], Number((decimal)month.Rented.TotalHours), Uah(month.SumKopecks), Uah(month.ReceivedKopecks), Uah(month.DueKopecks),
            Number(month.Halls.Sum(h => h.Classes)), Number(month.Halls.Sum(h => h.People)), Number(month.Halls.Sum(h => h.SmallClasses)));

        return csv.ToString();
    }

    // A name that starts like a formula would be run by the spreadsheet that opens the file.
    private static string Text(string value) => value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;

    private static string Cell(string value, string separator) =>
        value.Contains(separator, StringComparison.Ordinal) || value.AsSpan().IndexOfAny('"', '\r', '\n') >= 0
            ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : value;
}
